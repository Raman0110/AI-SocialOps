import type { AssignableMember, InternalNote } from "../modules/inbox/types/conversations";
import { request } from "./client";

export function getAssignableMembers(): Promise<AssignableMember[]> {
  return request({ method: "GET", url: "/api/conversations/assignees" });
}

export function assignConversation(conversationId: string, userId: string): Promise<void> {
  return request({ method: "PUT", url: `/api/conversations/${conversationId}/assignee`, data: { userId } });
}

export function unassignConversation(conversationId: string): Promise<void> {
  return request({ method: "DELETE", url: `/api/conversations/${conversationId}/assignee` });
}

export function bulkAssignConversations(conversationIds: string[], userId: string | null): Promise<void> {
  return request({ method: "PATCH", url: "/api/conversations/bulk/assignee", data: { conversationIds, userId } });
}

export function getInternalNotes(conversationId: string): Promise<InternalNote[]> {
  return request({ method: "GET", url: `/api/conversations/${conversationId}/notes` });
}

export function addInternalNote(conversationId: string, content: string): Promise<InternalNote> {
  return request({ method: "POST", url: `/api/conversations/${conversationId}/notes`, data: { content } });
}

export interface ConversationAuditEvent {
  id: string;
  eventType: string;
  summary: string;
  actorUserId: string;
  actorName: string;
  createdAt: string;
}

export function getConversationActivity(conversationId: string): Promise<ConversationAuditEvent[]> {
  return request({ method: "GET", url: `/api/conversations/${conversationId}/activity` });
}
