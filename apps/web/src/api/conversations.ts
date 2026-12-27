import type {
  ConversationDetails,
  ConversationMessage,
  InboxConversation,
  InboxPageResult,
  InboxQuery,
  InboxSummary,
  MessageAnalysis,
  MessageDirection,
  MessageSenderType,
  ConversationPriority,
} from "../types/conversations";
import { request } from "./client";

export function getInbox(organizationId: string, query: InboxQuery = {}): Promise<InboxPageResult> {
  return request<InboxPageResult>({
    method: "GET",
    url: "/api/conversations",
    params: { organizationId, ...query },
  });
}

// For views that need every conversation. The inbox itself should page with getInbox.
export async function getAllConversations(organizationId: string): Promise<InboxConversation[]> {
  const conversations: InboxConversation[] = [];

  for (let page = 1; ; page++) {
    const result = await getInbox(organizationId, { page, pageSize: 100 });
    conversations.push(...result.items);
    if (!result.items.length || conversations.length >= result.total) return conversations;
  }
}

export function getInboxSummary(): Promise<InboxSummary> {
  return request<InboxSummary>({ method: "GET", url: "/api/conversations/summary" });
}

export function getConversationTags(): Promise<string[]> {
  return request<string[]>({ method: "GET", url: "/api/conversations/tags" });
}

export async function getConversation(conversationId: string): Promise<ConversationDetails> {
  return request<ConversationDetails>({
    method: "GET",
    url: `/api/conversations/${conversationId}`,
  });
}

export async function updateConversationStatus(conversationId: string, status: ConversationDetails["status"]): Promise<void> {
  await request<void>({ method: "PATCH", url: `/api/conversations/${conversationId}/status`, data: { status } });
}

export async function updateConversationPriority(conversationId: string, priority: ConversationPriority): Promise<void> {
  await request<void>({ method: "PATCH", url: `/api/conversations/${conversationId}/priority`, data: { priority } });
}

export async function updateConversationTags(conversationId: string, tags: string[]): Promise<string[]> {
  return request<string[]>({ method: "PATCH", url: `/api/conversations/${conversationId}/tags`, data: { tags } });
}

export async function bulkUpdateConversationStatus(conversationIds: string[], status: ConversationDetails["status"]): Promise<void> {
  await request({ method: "PATCH", url: "/api/conversations/bulk/status", data: { conversationIds, status } });
}

export async function bulkUpdateConversationPriority(conversationIds: string[], priority: ConversationPriority): Promise<void> {
  await request({ method: "PATCH", url: "/api/conversations/bulk/priority", data: { conversationIds, priority } });
}

export async function bulkUpdateConversationTag(conversationIds: string[], tag: string, operation: "Add" | "Remove"): Promise<void> {
  await request({ method: "PATCH", url: "/api/conversations/bulk/tags", data: { conversationIds, tag, operation } });
}

interface AddMessageRequest {
  direction: MessageDirection;
  senderType: MessageSenderType;
  content: string;
  externalMessageId: string | null;
}

export async function addMessage(conversationId: string, message: AddMessageRequest): Promise<ConversationMessage> {
  return request<ConversationMessage>({
    method: "POST",
    url: `/api/conversations/${conversationId}/messages`,
    data: message,
  });
}

export async function retryMessage(conversationId: string, messageId: string): Promise<ConversationMessage> {
  return request<ConversationMessage>({
    method: "POST",
    url: `/api/conversations/${conversationId}/messages/${messageId}/retry`,
  });
}

export async function analyzeConversation(conversationId: string): Promise<MessageAnalysis> {
  return request<MessageAnalysis>({
    method: "POST",
    url: `/api/conversations/${conversationId}/analyze`,
  });
}
