import { useCallback, useEffect, useState } from "react";
import { Alert, Button, Select, message } from "antd";
import type { ColumnsType } from "antd/es/table";
import { Badge, DataTable, EmptyState, type Tone } from "../../../shared/ui";
import { ProfileOutlined } from "../../../shared/icons";
import type { AssignableMember } from "../../inbox/types/conversations";
import { defaultTicketDataSource, type TicketDataSource } from "../services/ticketDataSource";
import type { Ticket, TicketAssigneeFilter, TicketPage, TicketPriority, TicketStatus } from "../types/tickets";

const PAGE_SIZE = 25;
const UNASSIGNED = "__unassigned__";

const statusOptions: { value: TicketStatus; label: string }[] = [
  { value: "Open", label: "Open" },
  { value: "InProgress", label: "In progress" },
  { value: "Resolved", label: "Resolved" },
  { value: "Closed", label: "Closed" },
];

const priorityTone: Record<TicketPriority, Tone> = {
  Low: "neutral",
  Normal: "info",
  High: "warning",
  Urgent: "danger",
};

interface TicketsPageProps {
  canEdit: boolean;
  onOpenConversation: (conversationId: string) => void;
  dataSource?: TicketDataSource;
}

export function TicketsPage({ canEdit, onOpenConversation, dataSource = defaultTicketDataSource }: TicketsPageProps) {
  const [result, setResult] = useState<TicketPage | null>(null);
  const [members, setMembers] = useState<AssignableMember[]>([]);
  const [status, setStatus] = useState<TicketStatus | "All">("All");
  const [assignee, setAssignee] = useState<TicketAssigneeFilter | "all">("all");
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [savingId, setSavingId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [messageApi, contextHolder] = message.useMessage();

  const load = useCallback(
    () =>
      dataSource.getTickets({
        status: status === "All" ? undefined : status,
        assignee: assignee === "all" ? undefined : assignee,
        page,
        pageSize: PAGE_SIZE,
      }),
    [dataSource, status, assignee, page],
  );

  useEffect(() => {
    // Ignore a slower response for filters the user has already changed.
    let current = true;
    load()
      .then((next) => {
        if (!current) return;
        setResult(next);
        setError(null);
      })
      .catch(() => current && setError("Unable to load tickets."))
      .finally(() => current && setLoading(false));
    return () => {
      current = false;
    };
  }, [load]);

  useEffect(() => {
    void dataSource.getMembers().then(setMembers).catch(() => messageApi.error("Unable to load workspace members."));
  }, [dataSource, messageApi]);

  function showPage(next: number) {
    setLoading(true);
    setPage(next);
  }

  async function save(ticketId: string, change: () => Promise<Ticket>) {
    setSavingId(ticketId);
    try {
      await change();
      // Reload, because the change can move the ticket out of the current filter.
      const next = await load();
      setResult(next);
      if (!next.items.length && page > 1) showPage(page - 1);
    } catch {
      messageApi.error("Unable to update the ticket.");
    } finally {
      setSavingId(null);
    }
  }

  const columns: ColumnsType<Ticket> = [
    {
      title: "Ticket",
      dataIndex: "title",
      render: (title: string, ticket) => (
        <div className="max-w-80">
          <span className="block truncate text-[13px] font-medium text-fg">{title}</span>
          <span className="block truncate text-xs text-fg-muted">{ticket.customerName}</span>
        </div>
      ),
    },
    {
      title: "Priority",
      dataIndex: "priority",
      width: 100,
      render: (priority: TicketPriority) => (
        <Badge tone={priorityTone[priority]} icon={<span className="size-1.5 rounded-full bg-current" />}>
          {priority}
        </Badge>
      ),
    },
    {
      title: "Status",
      dataIndex: "status",
      width: 160,
      render: (value: TicketStatus, ticket) => (
        <Select
          aria-label={`Status of ${ticket.title}`}
          className="w-36"
          value={value}
          options={statusOptions}
          disabled={!canEdit}
          loading={savingId === ticket.id}
          onChange={(next: TicketStatus) => void save(ticket.id, () => dataSource.updateStatus(ticket.id, next))}
        />
      ),
    },
    {
      title: "Assignee",
      dataIndex: "assignedToUserId",
      width: 200,
      render: (userId: string | null, ticket) => (
        <Select
          aria-label={`Assignee of ${ticket.title}`}
          className="w-44"
          value={userId ?? UNASSIGNED}
          options={[
            { value: UNASSIGNED, label: "Unassigned" },
            ...members.map((member) => ({ value: member.userId, label: member.name })),
          ]}
          disabled={!canEdit}
          loading={savingId === ticket.id}
          onChange={(next: string) =>
            void save(ticket.id, () => dataSource.assign(ticket.id, next === UNASSIGNED ? null : next))
          }
        />
      ),
    },
    {
      title: "Created",
      dataIndex: "createdAt",
      width: 130,
      render: (value: string) => (
        <span className="tnum whitespace-nowrap text-xs text-fg-muted">
          {new Intl.DateTimeFormat(undefined, { month: "short", day: "numeric", hour: "numeric", minute: "2-digit" }).format(new Date(value))}
        </span>
      ),
    },
    {
      title: "Conversation",
      key: "conversation",
      width: 130,
      render: (_value, ticket) => (
        <Button size="small" type="link" onClick={() => onOpenConversation(ticket.conversationId)}>
          Open chat
        </Button>
      ),
    },
  ];

  const total = result?.total ?? 0;

  return (
    <div className="flex flex-col gap-4">
      {contextHolder}
      {error && <Alert showIcon type="error" title={error} />}

      <section className="overflow-hidden rounded-lg border border-line bg-surface">
        <div className="flex flex-wrap items-center justify-between gap-2 border-b border-line px-4 py-3 sm:px-5">
          <span className="tnum text-xs text-fg-muted">{total} {total === 1 ? "ticket" : "tickets"}</span>
          <div className="flex flex-wrap gap-2">
            <Select
              aria-label="Filter by ticket status"
              className="w-40"
              value={status}
              options={[{ value: "All", label: "All statuses" }, ...statusOptions]}
              onChange={(value: TicketStatus | "All") => {
                setLoading(true);
                setStatus(value);
                setPage(1);
              }}
            />
            <Select
              aria-label="Filter by ticket assignee"
              className="w-44"
              value={assignee}
              options={[
                { value: "all", label: "All assignments" },
                { value: "me", label: "Assigned to me" },
                { value: "unassigned", label: "Unassigned" },
              ]}
              onChange={(value: TicketAssigneeFilter | "all") => {
                setLoading(true);
                setAssignee(value);
                setPage(1);
              }}
            />
          </div>
        </div>

        <DataTable<Ticket>
          rows={result?.items ?? []}
          rowId={(ticket) => ticket.id}
          columns={columns}
          loading={loading}
          expandable={{
            expandedRowRender: (ticket) => (
              <p className="m-0 whitespace-pre-wrap text-[13px] text-fg-secondary">{ticket.description}</p>
            ),
          }}
          pagination={
            total > PAGE_SIZE
              ? { current: page, pageSize: PAGE_SIZE, total, onChange: showPage, showSizeChanger: false }
              : false
          }
          empty={
            <EmptyState
              icon={<ProfileOutlined />}
              title="No tickets to show."
              description="Tickets appear here when a proposed ticket action is approved."
            />
          }
        />
      </section>
    </div>
  );
}
