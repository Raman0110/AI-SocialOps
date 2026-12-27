import type { AssignableMember } from "../../inbox/types/conversations";
import type { Ticket, TicketPage, TicketQuery, TicketStatus } from "../types/tickets";

const members: AssignableMember[] = [{ userId: "mock-user", name: "Demo Agent", role: "Agent" }];

let tickets: Ticket[] = [
  {
    id: "ticket-maya",
    conversationId: "conv-maya",
    customerName: "Maya Sharma",
    title: "Express delivery follow-up",
    description: "Customer needs confirmation that the order can arrive by Friday.",
    priority: "High",
    status: "Open",
    assignedToUserId: null,
    assignedToName: null,
    createdAt: "2026-10-08T09:30:00Z",
  },
];

export async function getMockTicketMembers() {
  return members;
}

export async function getMockTickets({ status, assignee, page, pageSize }: TicketQuery): Promise<TicketPage> {
  const matches = tickets.filter(
    (ticket) =>
      (!status || ticket.status === status) &&
      (!assignee || (assignee === "unassigned" ? !ticket.assignedToUserId : Boolean(ticket.assignedToUserId))),
  );

  return { items: matches.slice((page - 1) * pageSize, page * pageSize), total: matches.length, page, pageSize };
}

function update(ticketId: string, changes: Partial<Ticket>): Ticket {
  tickets = tickets.map((ticket) => (ticket.id === ticketId ? { ...ticket, ...changes } : ticket));
  return tickets.find((ticket) => ticket.id === ticketId)!;
}

export async function updateMockTicketStatus(ticketId: string, status: TicketStatus) {
  return update(ticketId, { status });
}

export async function assignMockTicket(ticketId: string, userId: string | null) {
  const name = members.find((member) => member.userId === userId)?.name ?? null;
  return update(ticketId, { assignedToUserId: userId, assignedToName: name });
}
