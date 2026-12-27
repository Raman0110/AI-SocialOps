import type { Ticket, TicketPage, TicketQuery, TicketStatus } from "../modules/tickets/types/tickets";
import { request } from "./client";

export function getTickets(query: TicketQuery): Promise<TicketPage> {
  return request({ method: "GET", url: "/api/tickets", params: query });
}

export function updateTicketStatus(ticketId: string, status: TicketStatus): Promise<Ticket> {
  return request({ method: "PATCH", url: `/api/tickets/${ticketId}/status`, data: { status } });
}

export function assignTicket(ticketId: string, userId: string | null): Promise<Ticket> {
  return request({ method: "PUT", url: `/api/tickets/${ticketId}/assignee`, data: { userId } });
}
