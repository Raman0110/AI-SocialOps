import type {
  ConversationDetails,
  ConversationMessage,
  InboxConversation,
  MessageAnalysis,
  MessageDirection,
  MessageSenderType,
  ConversationPriority,
} from "../types/conversations";
import { request } from "./client";

export async function getInbox(organizationId: string, assignee?: string): Promise<InboxConversation[]> {
  return request<InboxConversation[]>({
    method: "GET",
    url: "/api/conversations",
    params: { organizationId, assignee },
  });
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
