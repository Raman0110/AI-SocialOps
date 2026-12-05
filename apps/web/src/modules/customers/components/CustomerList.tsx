import { Avatar } from "antd";
import { TeamOutlined } from "../../../shared/icons";
import { Badge, EmptyState, StatusBadge } from "../../../shared/ui";
import type { Customer } from "../types/customers";

interface CustomerListProps {
  customers: Customer[];
  selectedCustomerId: string | null;
  onSelect: (customerId: string) => void;
}

export function CustomerList({ customers, selectedCustomerId, onSelect }: CustomerListProps) {
  if (customers.length === 0) {
    return (
      <EmptyState
        icon={<TeamOutlined />}
        title="No customers match your filters."
        description="Clear the search or pick another segment."
      />
    );
  }

  return (
    <ul className="m-0 list-none divide-y divide-line p-0">
      {customers.map((customer) => {
        const isSelected = customer.id === selectedCustomerId;

        return (
          <li key={customer.id}>
            <button
              type="button"
              aria-current={isSelected ? "true" : undefined}
              onClick={() => onSelect(customer.id)}
              className={`grid w-full grid-cols-[auto_minmax(0,1fr)_auto] items-start gap-3 px-4 py-3 text-left transition-colors duration-150 focus-visible:-outline-offset-2 ${
                isSelected ? "bg-selected shadow-[inset_2px_0_0_var(--accent)]" : "hover:bg-surface-hover"
              }`}
            >
              <Avatar className="!bg-inset !font-medium !text-fg-secondary">
                {customer.name.charAt(0)}
              </Avatar>

              <span className="min-w-0">
                <span className="block truncate text-[13px] font-medium text-fg">{customer.name}</span>
                <span className="block truncate text-xs text-fg-muted">{customer.email}</span>
                <span className="mt-1.5 flex flex-wrap gap-1">
                  {customer.tags.slice(0, 2).map((tag) => (
                    <Badge key={tag}>{tag}</Badge>
                  ))}
                </span>
              </span>

              <span className="flex flex-col items-end gap-1">
                <StatusBadge status={customer.status} />
                <span className="tnum whitespace-nowrap text-xs text-fg-muted">
                  {customer.totalConversations} conv.
                </span>
              </span>
            </button>
          </li>
        );
      })}
    </ul>
  );
}
