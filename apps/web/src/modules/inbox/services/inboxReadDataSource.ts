import { getConversation, getConversationTags, getInbox } from "../../../api/conversations";
import { runtimeConfig } from "../../../shared/config/runtime";
import { getMockConversation, getMockTags, queryMockInbox } from "../mocks/socialopsMock";
import type { ConversationDetails, InboxPageResult, InboxQuery } from "../types/conversations";

export interface InboxReadDataSource {
  mode: "api" | "mock";
  getInbox: (organizationId: string, query: InboxQuery) => Promise<InboxPageResult>;
  getTags: () => Promise<string[]>;
  getConversation: (conversationId: string) => Promise<ConversationDetails>;
}

export const apiInboxReadDataSource: InboxReadDataSource = {
  mode: "api",
  getInbox,
  getTags: getConversationTags,
  getConversation,
};

export const mockInboxReadDataSource: InboxReadDataSource = {
  mode: "mock",
  getInbox: (_organizationId, query) => queryMockInbox(query),
  getTags: getMockTags,
  getConversation: getMockConversation,
};

export const defaultInboxReadDataSource = runtimeConfig.useMocks
  ? mockInboxReadDataSource
  : apiInboxReadDataSource;
