import { getAssignableMembers } from "../../../api/conversationWork";
import { assignTicket, getTickets, updateTicketStatus } from "../../../api/tickets";
import { runtimeConfig } from "../../../shared/config/runtime";
import type { AssignableMember } from "../../inbox/types/conversations";
import { assignMockTicket, getMockTicketMembers, getMockTickets, updateMockTicketStatus } from "../mocks/ticketsMock";
import type { Ticket, TicketPage, TicketQuery, TicketStatus } from "../types/tickets";

export interface TicketDataSource {
  getTickets: (query: TicketQuery) => Promise<TicketPage>;
  getMembers: () => Promise<AssignableMember[]>;
  updateStatus: (ticketId: string, status: TicketStatus) => Promise<Ticket>;
  assign: (ticketId: string, userId: string | null) => Promise<Ticket>;
}

export const apiTicketDataSource: TicketDataSource = {
  getTickets,
  getMembers: getAssignableMembers,
  updateStatus: updateTicketStatus,
  assign: assignTicket,
};

export const mockTicketDataSource: TicketDataSource = {
  getTickets: getMockTickets,
  getMembers: getMockTicketMembers,
  updateStatus: updateMockTicketStatus,
  assign: assignMockTicket,
};

export const defaultTicketDataSource = runtimeConfig.useMocks ? mockTicketDataSource : apiTicketDataSource;
