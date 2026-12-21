import { MessageOutlined } from "../../../shared/icons";
import { EmptyState, PlatformBadge, StatusBadge } from "../../../shared/ui";
import type { InboxConversation } from "../types/conversations";

interface ConversationListProps {
  conversations: InboxConversation[];
  onSelect: (conversationId: string) => void;
  selectedIds?: string[];
  onToggleSelected?: (conversationId: string) => void;
}

export function ConversationList({
  conversations,
  onSelect,
  selectedIds = [],
  onToggleSelected = () => undefined,
}: ConversationListProps) {
  if (conversations.length === 0) {
    return (
      <EmptyState
        icon={<MessageOutlined />}
        title="No conversations yet."
        description="New messages from connected accounts will appear here."
      />
    );
  }

  return (
    <ul className="m-0 list-none p-0">
      {conversations.map((conversation) => (
        <li key={conversation.id} className="border-b border-line last:border-b-0">
          <div className="flex items-center gap-3 px-4 sm:px-5">
            <input type="checkbox" aria-label={`Select ${conversation.customerName} conversation`}
              checked={selectedIds.includes(conversation.id)} onChange={() => onToggleSelected(conversation.id)}
              className="size-4 shrink-0 accent-[var(--accent)]" />
            <button
            className="group grid min-h-14 min-w-0 flex-1 cursor-pointer grid-cols-[auto_minmax(0,1fr)_auto] items-center gap-x-3 gap-y-0.5 bg-surface py-2.5 text-left transition-colors duration-150 hover:bg-surface-hover focus-visible:z-10 sm:grid-cols-[auto_180px_minmax(0,1fr)_112px_auto]"
            onClick={() => onSelect(conversation.id)} type="button">
            <span
              aria-hidden="true"
              className="grid size-7 place-items-center rounded-full bg-inset text-xs font-medium text-fg-secondary"
            >
              {conversation.customerName.slice(0, 1).toUpperCase()}
            </span>

            <div className="min-w-0">
              <span className="block truncate text-[13px] font-medium text-fg">
                {conversation.customerName}
              </span>
              <span className="block truncate text-xs text-fg-muted sm:hidden">
                {conversation.username}
              </span>
            </div>

            <div className="col-span-2 min-w-0 sm:col-span-1">
              <span className="block truncate text-[13px] text-fg-muted">
                <span className="font-medium text-fg-secondary">{conversation.username}</span>
                <span className="mx-2 text-line-strong">—</span>
                {conversation.lastMessage ?? "No messages"}
              </span>
              {conversation.tags?.length ? (
                <span className="mt-1 flex flex-wrap gap-1">
                  {conversation.tags.slice(0, 3).map((tag) => (
                    <span key={tag} className="rounded border border-line bg-inset px-1.5 py-0.5 text-[10px] leading-none text-fg-secondary">{tag}</span>
                  ))}
                  {conversation.tags.length > 3 ? <span className="text-[10px] text-fg-muted">+{conversation.tags.length - 3}</span> : null}
                </span>
              ) : null}
            </div>

            <div className="hidden sm:block">
              <PlatformBadge platform={conversation.platform} />
            </div>

            <div className="flex min-w-20 flex-col items-end gap-1">
              <span className="tnum whitespace-nowrap text-xs text-fg-muted">
                {formatConversationDate(conversation.lastMessageAt)}
              </span>
              <StatusBadge status={conversation.status} />
            </div>
            </button>
          </div>
        </li>
      ))}
    </ul>
  );
}

function formatConversationDate(value: string | null) {
  if (!value) return "—";

  const date = new Date(value);
  const today = new Date();
  const isToday = date.toDateString() === today.toDateString();

  return new Intl.DateTimeFormat(
    undefined,
    isToday
      ? { hour: "numeric", minute: "2-digit" }
      : { month: "short", day: "numeric" },
  ).format(date);
}
