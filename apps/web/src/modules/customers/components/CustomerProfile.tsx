import { Button, Timeline } from "antd";
import type { ColumnsType } from "antd/es/table";
import {
  ArrowLeftOutlined,
  CommentOutlined,
  EnvironmentOutlined,
  IdcardOutlined,
  MailOutlined,
  PhoneOutlined,
  ShieldAlertIcon,
  TeamOutlined,
} from "../../../shared/icons";
import {
  Badge,
  CopyableId,
  DataTable,
  EmptyState,
  Inset,
  KeyValue,
  Metric,
  Panel,
  PanelHeader,
  PanelSection,
  PlatformBadge,
  StatusBadge,
} from "../../../shared/ui";
import type { Customer, CustomerConversationSummary, CustomerSocialIdentity } from "../types/customers";

interface CustomerProfileProps {
  customer: Customer | null;
  onOpenInbox: () => void;
  /** Closes the slide-over on small screens. */
  onClose?: () => void;
}

/** Inspector: sticky header with state and actions, key metrics, then detail panels. */
export function CustomerProfile({ customer, onOpenInbox, onClose }: CustomerProfileProps) {
  if (!customer) {
    return (
      <div className="flex h-full flex-col items-center justify-center">
        <EmptyState
          icon={<TeamOutlined />}
          title="Select a customer to view their profile."
          action={
            onClose && (
              <Button size="small" onClick={onClose} className="lg:!hidden">
                Back to list
              </Button>
            )
          }
        />
      </div>
    );
  }

  return (
    <div className="flex h-full flex-col">
      <header className="shrink-0 border-b border-line bg-surface px-4 py-3 sm:px-5">
        {onClose && (
          <Button
            type="text"
            size="small"
            icon={<ArrowLeftOutlined />}
            onClick={onClose}
            className="-ml-2 mb-1 lg:!hidden"
          >
            Back to list
          </Button>
        )}
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 className="m-0 truncate text-base font-semibold leading-6 text-fg">{customer.name}</h2>
            <p className="m-0 flex flex-wrap gap-x-4 gap-y-1 text-xs text-fg-muted">
              <span className="inline-flex items-center gap-1">
                <MailOutlined /> {customer.email}
              </span>
              {customer.phone && (
                <span className="inline-flex items-center gap-1">
                  <PhoneOutlined /> {customer.phone}
                </span>
              )}
              <span className="inline-flex items-center gap-1">
                <EnvironmentOutlined /> {customer.location}
              </span>
            </p>
          </div>

          <Button type="primary" icon={<CommentOutlined />} onClick={onOpenInbox}>
            Open conversations
          </Button>
        </div>

        <div className="mt-2 flex flex-wrap items-center gap-2">
          <SegmentBadge segment={customer.segment} />
          <StatusBadge status={customer.status} />
        </div>
      </header>

      <div className="min-h-0 flex-1 space-y-4 overflow-y-auto bg-canvas p-4">
        <Panel className="grid grid-cols-1 gap-4 px-5 py-4 sm:grid-cols-3">
          <Metric label="Lifetime value" value={formatCurrency(customer.lifetimeValue)} />
          <Metric label="Conversations" value={customer.totalConversations} />
          <Metric label="Connected identities" value={customer.socialIdentities.length} />
        </Panel>

        <Panel>
          <PanelHeader title="Customer context" />
          <PanelSection>
            <KeyValue
              items={[
                { label: "Primary segment", value: customer.segment },
                { label: "Last seen", value: <span className="tnum">{formatDateTime(customer.lastSeenAt)}</span> },
                {
                  label: "Tags",
                  value:
                    customer.tags.length > 0 ? (
                      <div className="flex flex-wrap gap-1.5">
                        {customer.tags.map((tag) => (
                          <Badge key={tag}>{tag}</Badge>
                        ))}
                      </div>
                    ) : (
                      <Badge>None</Badge>
                    ),
                },
              ]}
            />
            {customer.notes && (
              <Inset className="mt-4">
                <p className="m-0 text-[13px] leading-5 text-fg-secondary">{customer.notes}</p>
              </Inset>
            )}
          </PanelSection>
        </Panel>

        <Panel className="overflow-hidden">
          <PanelHeader title="Recent conversations" />
          <div className="border-t border-line">
            <DataTable<CustomerConversationSummary>
              rows={customer.conversations}
              rowId={(conversation) => conversation.id}
              columns={conversationColumns}
              empty={<EmptyState icon={<CommentOutlined />} title="No conversations yet." />}
            />
          </div>
        </Panel>

        <Panel className="overflow-hidden">
          <PanelHeader title="Social identities" />
          <div className="border-t border-line">
            <DataTable<CustomerSocialIdentity>
              rows={customer.socialIdentities}
              rowId={(identity) => identity.id}
              columns={identityColumns}
              empty={<EmptyState icon={<IdcardOutlined />} title="No social identities linked." />}
            />
          </div>
        </Panel>

        <Panel>
          <PanelHeader title="Activity timeline" />
          <PanelSection>
            {customer.activity.length > 0 ? (
              <Timeline
                items={customer.activity.map((item) => ({
                  content: (
                    <div>
                      <span className="block text-[13px] font-medium text-fg">{item.title}</span>
                      <span className="tnum block text-xs text-fg-muted">{formatDateTime(item.createdAt)}</span>
                      <span className="block text-[13px] text-fg-secondary">{item.description}</span>
                    </div>
                  ),
                }))}
              />
            ) : (
              <EmptyState title="No activity recorded yet." />
            )}
          </PanelSection>
        </Panel>
      </div>
    </div>
  );
}

/** Segments are neutral; only "At risk" draws attention. */
function SegmentBadge({ segment }: { segment: Customer["segment"] }) {
  return segment === "At risk" ? (
    <Badge tone="danger" icon={<ShieldAlertIcon />}>
      {segment}
    </Badge>
  ) : (
    <Badge>{segment}</Badge>
  );
}

const identityColumns: ColumnsType<CustomerSocialIdentity> = [
  {
    title: "Platform",
    dataIndex: "platform",
    render: (platform: CustomerSocialIdentity["platform"]) => <PlatformBadge platform={platform} />,
  },
  {
    title: "Username",
    dataIndex: "username",
  },
  {
    title: "External account",
    dataIndex: "externalAccountId",
    render: (value: string) => <CopyableId value={value} visible={24} />,
  },
  {
    title: "Company account",
    dataIndex: "socialAccountName",
  },
  {
    title: "Type",
    dataIndex: "isPrimary",
    render: (isPrimary: boolean) => (
      <Badge tone={isPrimary ? "info" : "neutral"} icon={<IdcardOutlined />}>
        {isPrimary ? "Primary" : "Linked"}
      </Badge>
    ),
  },
];

const conversationColumns: ColumnsType<CustomerConversationSummary> = [
  {
    title: "Topic",
    dataIndex: "topic",
  },
  {
    title: "Platform",
    dataIndex: "platform",
    render: (platform: CustomerConversationSummary["platform"]) => <PlatformBadge platform={platform} />,
  },
  {
    title: "Status",
    dataIndex: "status",
    render: (status: CustomerConversationSummary["status"]) => <StatusBadge status={status} />,
  },
  {
    title: "Last message",
    dataIndex: "lastMessageAt",
    render: (value: string) => <span className="tnum text-fg-muted">{formatDateTime(value)}</span>,
  },
];

function formatDateTime(value: string) {
  return new Intl.DateTimeFormat(undefined, {
    month: "short",
    day: "numeric",
    hour: "numeric",
    minute: "2-digit",
  }).format(new Date(value));
}

function formatCurrency(value: number) {
  return new Intl.NumberFormat("en-US", {
    style: "currency",
    currency: "USD",
    maximumFractionDigits: 0,
  }).format(value);
}
