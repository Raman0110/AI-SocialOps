export type TicketStatus = "Open" | "InProgress" | "Resolved" | "Closed";
export type TicketPriority = "Low" | "Normal" | "High" | "Urgent";
export type TicketAssigneeFilter = "me" | "unassigned";

export interface Ticket {
  id: string;
  conversationId: string;
  customerName: string;
  title: string;
  description: string;
  priority: TicketPriority;
  status: TicketStatus;
  assignedToUserId: string | null;
  assignedToName: string | null;
  createdAt: string;
}

export interface TicketPage {
  items: Ticket[];
  total: number;
  page: number;
  pageSize: number;
}

export interface TicketQuery {
  status?: TicketStatus;
  assignee?: TicketAssigneeFilter;
  page: number;
  pageSize: number;
}
