import { getInbox, getInboxSummary } from "../../../api/conversations";
import {
  launchSandboxScenario,
  type InboundWebhookResult,
} from "../../../api/webhooks";
import { runtimeConfig } from "../../../shared/config/runtime";
import {
  getMockInboxSummary,
  launchMockSandboxScenario,
  queryMockInbox,
} from "../../inbox/mocks/socialopsMock";
import type { InboxConversation, InboxSummary } from "../../inbox/types/conversations";
import type { SandboxScenario } from "../types/sandboxScenarios";

const RECENT_COUNT = 3;

export interface DashboardDataSource {
  mode: "api" | "mock";
  getSummary: () => Promise<InboxSummary>;
  getRecent: (organizationId: string) => Promise<InboxConversation[]>;
  launchScenario: (scenario: SandboxScenario) => Promise<InboundWebhookResult>;
}

export const apiDashboardDataSource: DashboardDataSource = {
  mode: "api",
  getSummary: getInboxSummary,
  getRecent: async (organizationId) => (await getInbox(organizationId, { pageSize: RECENT_COUNT })).items,
  launchScenario: launchSandboxScenario,
};

export const mockDashboardDataSource: DashboardDataSource = {
  mode: "mock",
  getSummary: getMockInboxSummary,
  getRecent: async () => (await queryMockInbox({ pageSize: RECENT_COUNT })).items,
  launchScenario: launchMockSandboxScenario,
};

export const defaultDashboardDataSource = runtimeConfig.useMocks
  ? mockDashboardDataSource
  : apiDashboardDataSource;
