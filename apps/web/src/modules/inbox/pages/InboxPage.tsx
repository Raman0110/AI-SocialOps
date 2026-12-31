import { useEffect, useState } from "react";
import { Alert, Button, Input, Modal, Pagination, Select, message } from "antd";
import { Badge, SkeletonRows } from "../../../shared/ui";

import {
  addMockMessage,
  analyzeMockConversation,
  generateMockAgentReply,
  getMockPendingActions,
  resolveMockPendingAction,
  updateMockConversations,
} from "../mocks/socialopsMock";

import type {
  ConversationStatus,
  ConversationPriority,
  ConversationDetails,
  InboxConversation,
  InboxPageResult,
  MessageAnalysis,
  SocialPlatform,
  AssignableMember,
} from "../types/conversations";
import { MessageDeliveryStatus } from "../types/conversations";

import { ConversationList } from "../components/ConversationList";
import { ConversationDetails as ConversationDetailsView } from "../components/ConversationDetails";
import { generateAgentReply, type AgentReplyResult } from "../../../api/ai";
import {
  addMessage,
  analyzeConversation,
  bulkUpdateConversationPriority,
  bulkUpdateConversationStatus,
  bulkUpdateConversationTag,
  retryMessage,
} from "../../../api/conversations";
import { bulkAssignConversations, getAssignableMembers } from "../../../api/conversationWork";
import {
  approveAgentAction,
  getPendingAgentActions,
  rejectAgentAction,
} from "../../../api/agentActions";
import { ApiError } from "../../../api/client/utils/api-client.utils";
import type { PendingAgentAction } from "../types/agentActions";
import {
  defaultInboxReadDataSource,
  type InboxReadDataSource,
} from "../services/inboxReadDataSource";


interface InboxPageProps {
  organizationId: string;
  dataSource?: InboxReadDataSource;
  initialConversationId?: string | null;
}

type AssigneeFilter = "all" | "me" | "unassigned";
interface InboxFilters {
  search: string;
  platform: SocialPlatform | "All";
  status: ConversationStatus | "All";
  assignee: AssigneeFilter;
  priority: ConversationPriority | "All";
  tag: string | "All";
}
interface SavedInboxView { id: string; name: string; filters: InboxFilters }

const PAGE_SIZE = 25;
const SEARCH_DELAY_MS = 300;
const DELIVERY_REFRESH_MS = 10_000;
const defaultFilters: InboxFilters = { search: "", platform: "All", status: "All", assignee: "all", priority: "All", tag: "All" };

function readSavedViews(storageKey: string): SavedInboxView[] {
  try {
    const stored = JSON.parse(localStorage.getItem(storageKey) ?? "[]") as SavedInboxView[];
    return Array.isArray(stored) ? stored : [];
  } catch {
    return [];
  }
}

export type AnalysisState = {
  data: MessageAnalysis | null;
  isLoading: boolean;
  error: string | null;
};

export type SuggestedReplyState = {
  data: string | null;
  isLoading: boolean;
  error: string | null;
};

export type AgentActionsState = {
  data: PendingAgentAction[];
  isLoading: boolean;
  error: string | null;
};

export type AgentReplyState = {
  data: AgentReplyResult | null;
  isLoading: boolean;
  error: string | null;
};

export function InboxPage({
  organizationId,
  dataSource = defaultInboxReadDataSource,
  initialConversationId = null,
}: InboxPageProps) {
  const [result, setResult] = useState<InboxPageResult | null>(null);
  const [page, setPage] = useState(1);
  const [refreshKey, setRefreshKey] = useState(0);
  const [refreshing, setRefreshing] = useState(false);
  const [tags, setTags] = useState<string[]>([]);

  const [selectedConversationId, setSelectedConversationId] = useState<string | null>(null);
  const [selectedConversationIds, setSelectedConversationIds] = useState<string[]>([]);
  const [bulkUpdating, setBulkUpdating] = useState(false);
  const [assignableMembers, setAssignableMembers] = useState<AssignableMember[]>([]);
  const [bulkTagDraft, setBulkTagDraft] = useState("");

  const [selectedConversation, setSelectedConversation] = useState<ConversationDetails | null>(null);

  const [analysisState, setAnalysisState] = useState<AnalysisState>({
    data: null,
    isLoading: false,
    error: null,
  });

  const [agentActionsState, setAgentActionsState] = useState<AgentActionsState>({
    data: [],
    isLoading: false,
    error: null,
  });

  const [agentReplyState, setAgentReplyState] = useState<AgentReplyState>({
    data: null,
    isLoading: false,
    error: null,
  });

  const [error, setError] = useState<string | null>(null);

  const [filters, setFilters] = useState<InboxFilters>(defaultFilters);
  const [savedViews, setSavedViews] = useState<SavedInboxView[]>([]);
  const [loadedStorageKey, setLoadedStorageKey] = useState<string | null>(null);
  const [selectedViewId, setSelectedViewId] = useState<string | undefined>();
  const [saveViewOpen, setSaveViewOpen] = useState(false);
  const [viewName, setViewName] = useState("");
  const [messageApi, contextHolder] = message.useMessage();
  const searchTerm = filters.search;
  const assigneeFilter = filters.assignee;
  const conversations = result?.items ?? [];
  const total = result?.total ?? 0;
  // Bulk actions must only ever touch rows the user can see, so moving away drops the selection.
  function showResults(nextFilters: InboxFilters, nextPage = 1) {
    setFilters(nextFilters);
    setPage(nextPage);
    setSelectedConversationIds([]);
  }
  const updateFilter = <K extends keyof InboxFilters>(key: K, value: InboxFilters[K]) => showResults({ ...filters, [key]: value });
  const reload = () => setRefreshKey((key) => key + 1);
  const isMockMode = dataSource.mode === "mock";

  const storageKey = `socialops:inbox-views:${organizationId}`;
  // Switching workspace swaps the views before anything is rendered or saved under the new key.
  if (loadedStorageKey !== storageKey) {
    setLoadedStorageKey(storageKey);
    setSavedViews(readSavedViews(storageKey));
    setSelectedViewId(undefined);
  }

  useEffect(() => {
    localStorage.setItem(storageKey, JSON.stringify(savedViews));
  }, [savedViews, storageKey]);

  useEffect(() => {
    if (isMockMode) return;
    void getAssignableMembers().then(setAssignableMembers).catch(() => messageApi.error("Unable to load workspace members."));
  }, [isMockMode, messageApi]);

  // Wait for a pause in typing before asking the server.
  const [debouncedSearch, setDebouncedSearch] = useState(searchTerm);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedSearch(searchTerm), SEARCH_DELAY_MS);
    return () => window.clearTimeout(timer);
  }, [searchTerm]);

  const { platform, status, priority, tag } = filters;

  useEffect(() => {
    // Ignore a slower response for filters the user has already changed.
    let current = true;

    async function loadInbox() {
      setRefreshing(true);
      try {
        const next = await dataSource.getInbox(organizationId, {
          search: debouncedSearch.trim() || undefined,
          platform: platform === "All" ? undefined : platform,
          status: status === "All" ? undefined : status,
          priority: priority === "All" ? undefined : priority,
          tag: tag === "All" ? undefined : tag,
          assignee: assigneeFilter === "all" ? undefined : assigneeFilter,
          page,
          pageSize: PAGE_SIZE,
        });
        if (!current) return;

        // The last row of this page may have just left the filter.
        if (!next.items.length && next.total && page > 1) {
          setPage(Math.ceil(next.total / PAGE_SIZE));
          return;
        }

        setResult(next);
        setError(null);
      } catch (loadError) {
        if (current) setError(getInboxErrorMessage(loadError));
      } finally {
        if (current) setRefreshing(false);
      }
    }

    void loadInbox();

    return () => {
      current = false;
    };
  }, [dataSource, organizationId, debouncedSearch, platform, status, priority, tag, assigneeFilter, page, refreshKey]);

  useEffect(() => {
    // Only feeds the tag filter's options, so the inbox stays usable without them.
    void dataSource.getTags().then(setTags).catch(() => setTags([]));
  }, [dataSource, organizationId, refreshKey]);

  useEffect(() => {
    if (initialConversationId) void handleSelectConversation(initialConversationId);
    // Runs only when the linked conversation changes, not on every new handler instance.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [initialConversationId]);

  // The server resends replies on its own, so keep an open conversation current until it is done.
  const pendingConversationId = !isMockMode && selectedConversation?.messages.some(
    (item) => item.deliveryStatus === MessageDeliveryStatus.Pending,
  ) ? selectedConversation.id : null;

  useEffect(() => {
    if (!pendingConversationId) return;

    const timer = window.setInterval(() => {
      dataSource.getConversation(pendingConversationId)
        // Only the messages: anything else may be mid-edit.
        .then(({ messages }) => setSelectedConversation((current) =>
          current?.id === pendingConversationId ? { ...current, messages } : current))
        .catch(() => { /* The next tick tries again. */ });
    }, DELIVERY_REFRESH_MS);

    return () => window.clearInterval(timer);
  }, [pendingConversationId, dataSource]);

  async function handleSelectConversation(conversationId: string) {
    try {
      setSelectedConversationId(conversationId);

      setAnalysisState({
        data: null,
        isLoading: false,
        error: null,
      });

      const result = await dataSource.getConversation(conversationId);

      setSelectedConversation(result);

      await loadPendingActions(conversationId);
    } catch (loadError) {
      setSelectedConversationId(null);
      setError(getConversationErrorMessage(loadError));
    }
  }

  function handleBackToInbox() {
    setSelectedConversationId(null);
    setSelectedConversation(null);
    setAnalysisState({ data: null, isLoading: false, error: null });
    setAgentReplyState({ data: null, isLoading: false, error: null });
    setAgentActionsState({ data: [], isLoading: false, error: null });
    // Edits made in the conversation can move it in or out of the current filters.
    reload();
  }

  function handleConversationUpdated(updates: Partial<Pick<InboxConversation, "status" | "priority" | "tags" | "assignedToUserId" | "assignedToName">>) {
    if (!selectedConversationId) return;
    if (isMockMode) updateMockConversations([selectedConversationId], () => updates);
    setSelectedConversation((current) => current?.id === selectedConversationId ? { ...current, ...updates } : current);
  }

  function toggleConversationSelection(id: string) {
    setSelectedConversationIds((current) => current.includes(id) ? current.filter((item) => item !== id) : [...current, id]);
  }

  async function handleBulkStatus(status: ConversationStatus) {
    if (!selectedConversationIds.length) return;
    setBulkUpdating(true);
    try {
      if (isMockMode) updateMockConversations(selectedConversationIds, () => ({ status }));
      else await bulkUpdateConversationStatus(selectedConversationIds, status);
      messageApi.success(`Updated ${selectedConversationIds.length} conversations.`);
      setSelectedConversationIds([]);
      reload();
    } catch { messageApi.error("Unable to update selected conversations."); }
    finally { setBulkUpdating(false); }
  }

  async function handleBulkPriority(priority: ConversationPriority) {
    if (!selectedConversationIds.length) return;
    setBulkUpdating(true);
    try {
      if (isMockMode) updateMockConversations(selectedConversationIds, () => ({ priority }));
      else await bulkUpdateConversationPriority(selectedConversationIds, priority);
      messageApi.success(`Updated ${selectedConversationIds.length} conversations.`);
      setSelectedConversationIds([]);
      reload();
    } catch { messageApi.error("Unable to update selected conversations."); }
    finally { setBulkUpdating(false); }
  }

  async function handleBulkAssign(value: string) {
    if (!selectedConversationIds.length) return;
    setBulkUpdating(true);
    try {
      await bulkAssignConversations(selectedConversationIds, value === "__unassign__" ? null : value);
      messageApi.success(value === "__unassign__" ? `Unassigned ${selectedConversationIds.length} conversations.` : `Assigned ${selectedConversationIds.length} conversations.`);
      setSelectedConversationIds([]);
      reload();
    } catch { messageApi.error("Unable to update selected assignments."); }
    finally { setBulkUpdating(false); }
  }

  async function handleBulkTag(operation: "Add" | "Remove") {
    const tag = bulkTagDraft.trim();
    if (!tag || !selectedConversationIds.length) return;
    if (tag.length > 30) { messageApi.error("Tags can be up to 30 characters."); return; }
    setBulkUpdating(true);
    try {
      if (isMockMode) {
        if (operation === "Add" && conversations.some((item) => selectedConversationIds.includes(item.id)
          && !(item.tags ?? []).some((value) => value.toLowerCase() === tag.toLowerCase())
          && (item.tags?.length ?? 0) >= 10)) throw new Error("Tag limit reached.");
        updateMockConversations(selectedConversationIds, (item) => {
          const current = item.tags ?? [];
          const next = operation === "Add"
            ? current.some((value) => value.toLowerCase() === tag.toLowerCase()) ? current : [...current, tag]
            : current.filter((value) => value.toLowerCase() !== tag.toLowerCase());
          return { tags: next };
        });
      } else {
        await bulkUpdateConversationTag(selectedConversationIds, tag, operation);
      }
      reload();
      messageApi.success(`${operation === "Add" ? "Added" : "Removed"} tag ${tag} on selected conversations.`);
      setSelectedConversationIds([]);
      setBulkTagDraft("");
    } catch { messageApi.error("Unable to update selected tags. Each conversation can have up to 10 tags."); }
    finally { setBulkUpdating(false); }
  }

  async function handleSendMessage(content: string) {
    if (!selectedConversationId) {
      return;
    }

    if (isMockMode) {
      const updatedConversation = await addMockMessage(selectedConversationId, content);
      setSelectedConversation(updatedConversation);
      reload();
      return;
    }

    await addMessage(selectedConversationId, {
      direction: "Outbound",
      senderType: "HumanAgent",
      content,
      externalMessageId: null,
    });

    await refreshConversation(selectedConversationId);
  }

  async function handleRetryMessage(messageId: string) {
    if (!selectedConversationId || isMockMode) {
      return;
    }

    await retryMessage(selectedConversationId, messageId);

    await refreshConversation(selectedConversationId);
  }

  async function refreshConversation(conversationId: string) {
    setSelectedConversation(await dataSource.getConversation(conversationId));
    reload();
  }

  async function handleAnalyzeMessage() {
    if (!selectedConversationId) return;

    try {
      setAnalysisState((current) => ({
        ...current,
        isLoading: true,
        error: null,
      }));

      const result = isMockMode
        ? await analyzeMockConversation(selectedConversationId)
        : await analyzeConversation(selectedConversationId);

      setAnalysisState({
        data: result,
        isLoading: false,
        error: null,
      });
    } catch {
      setAnalysisState({
        data: null,
        isLoading: false,
        error: "Unable to analyze this conversation.",
      });
    }
  }

  async function handleGenerateAgentReply() {
    if (!selectedConversationId) {
      return;
    }

    try {
      setAgentReplyState({
        data: null,
        isLoading: true,
        error: null,
      });

      const result = isMockMode
        ? await generateMockAgentReply(selectedConversationId)
        : await generateAgentReply(selectedConversationId);

      setAgentReplyState({
        data: result,
        isLoading: false,
        error: null,
      });

      await loadPendingActions(selectedConversationId);
    } catch {
      setAgentReplyState({
        data: null,
        isLoading: false,
        error: "Unable to generate agent reply.",
      });
    }
  }

  async function loadPendingActions(conversationId: string) {
    try {
      setAgentActionsState({
        data: [],
        isLoading: true,
        error: null,
      });

      const actions = isMockMode
        ? await getMockPendingActions(conversationId)
        : await getPendingAgentActions(conversationId);

      setAgentActionsState({
        data: actions,
        isLoading: false,
        error: null,
      });
    } catch {
      setAgentActionsState({
        data: [],
        isLoading: false,
        error: "Unable to load pending actions.",
      });
    }
  }

  async function handleApproveAction(actionId: string) {
    if (!selectedConversationId) return;

    try {
      if (isMockMode) {
        await resolveMockPendingAction(actionId);
      } else {
        await approveAgentAction(actionId);
      }

      await loadPendingActions(selectedConversationId);
    } catch {
      setAgentActionsState((current) => ({
        ...current,
        error: "Unable to approve action.",
      }));
    }
  }

  async function handleRejectAction(actionId: string) {
    if (!selectedConversationId) return;

    try {
      if (isMockMode) {
        await resolveMockPendingAction(actionId);
      } else {
        await rejectAgentAction(actionId);
      }

      await loadPendingActions(selectedConversationId);
    } catch {
      setAgentActionsState((current) => ({
        ...current,
        error: "Unable to reject action.",
      }));
    }
  }

  if (!result && !error) {
    return (
      <main className="overflow-hidden rounded-lg border border-line bg-surface" aria-busy="true">
        <span className="sr-only">Loading inbox...</span>
        <SkeletonRows rows={6} columns={4} />
      </main>
    );
  }

  if (error && !result && !selectedConversationId) {
    return (
      <div className="mx-auto max-w-xl pt-10">
        <Alert showIcon type="error" title={error} />
      </div>
    );
  }

  if (selectedConversationId) {
    return (
      <main className="h-[calc(100vh-88px)] min-w-0 overflow-hidden rounded-lg border border-line bg-surface sm:h-[calc(100vh-104px)]">
        <ConversationDetailsView
          conversation={selectedConversation}
          onConversationUpdated={handleConversationUpdated}
          onBack={handleBackToInbox}
          onSendMessage={handleSendMessage}
          onRetryMessage={handleRetryMessage}
          analysisState={analysisState}
          onAnalyze={handleAnalyzeMessage}
          onSuggestReply={handleGenerateAgentReply}
          agentReplyState={agentReplyState}
          onApproveAction={handleApproveAction}
          onRejectAction={handleRejectAction}
          agentActionsState={agentActionsState}
          collaborationEnabled={!isMockMode}
        />
      </main>
    );
  }

  return (
    <main className="overflow-hidden rounded-lg border border-line bg-surface">
      {contextHolder}
      {error && <Alert banner type="error" title={error} />}
      <div className="flex flex-col gap-2 border-b border-line px-4 py-3 sm:flex-row sm:items-center sm:px-5">
        <Input.Search
          value={searchTerm}
          onChange={(event) => updateFilter("search", event.target.value)}
          placeholder="Search conversations"
          className="max-w-md flex-1"
          allowClear
        />

        <div className="grid grid-cols-2 gap-2 sm:flex">
          <Select
            className="min-w-36"
            aria-label="Filter by assignee"
            value={assigneeFilter}
            onChange={(value) => updateFilter("assignee", value)}
            options={[
              { value: "all", label: "All assignments" },
              { value: "me", label: "Assigned to me" },
              { value: "unassigned", label: "Unassigned" },
            ]}
          />
          <Select
            className="min-w-36"
            aria-label="Filter by platform"
            value={filters.platform}
            onChange={(value) => updateFilter("platform", value)}
            options={[
              { value: "All", label: "All platforms" },
              { value: "Instagram", label: "Instagram" },
              { value: "Facebook", label: "Facebook" },
              { value: "WhatsApp", label: "WhatsApp" },
              { value: "TikTok", label: "TikTok" },
              { value: "X", label: "X" },
            ]}
          />

          <Select
            className="min-w-32"
            aria-label="Filter by status"
            value={filters.status}
            onChange={(value) => updateFilter("status", value)}
            options={[
              { value: "All", label: "All statuses" },
              { value: "Open", label: "Open" },
              { value: "Pending", label: "Pending" },
              { value: "Escalated", label: "Escalated" },
              { value: "Resolved", label: "Resolved" },
            ]}
          />
          <Select className="min-w-32" aria-label="Filter by priority" value={filters.priority}
            onChange={(value) => updateFilter("priority", value)} options={["All", "Low", "Normal", "High", "Urgent"].map((value) => ({ value, label: value === "All" ? "All priorities" : value }))} />
          <Select className="min-w-32" aria-label="Filter by tag" value={filters.tag}
            onChange={(value) => updateFilter("tag", value)} options={[{ value: "All", label: "All tags" }, ...Array.from(new Set([...tags, ...(filters.tag === "All" ? [] : [filters.tag])])).map((tag) => ({ value: tag, label: tag }))]} />
        </div>
      </div>

      <div className="flex flex-wrap items-center gap-2 border-b border-line px-4 py-2 sm:px-5">
        <Select className="min-w-48" aria-label="Saved inbox views" placeholder="Saved views" allowClear value={selectedViewId}
          options={savedViews.map((view) => ({ value: view.id, label: view.name }))}
          onChange={(id: string | undefined) => { setSelectedViewId(id); const view = savedViews.find((item) => item.id === id); if (view) showResults(view.filters); }} />
        <Button size="small" onClick={() => { setViewName(""); setSaveViewOpen(true); }}>Save current view</Button>
        <Button size="small" disabled={!savedViews.length} onClick={() => {
          if (selectedViewId) { setSavedViews((views) => views.filter((view) => view.id !== selectedViewId)); setSelectedViewId(undefined); messageApi.success("Saved view removed."); }
        }}>Remove selected</Button>
      </div>

      <Modal title="Save inbox view" open={saveViewOpen} okText="Save view" onCancel={() => setSaveViewOpen(false)}
        onOk={() => {
          const name = viewName.trim();
          if (!name) { messageApi.error("Enter a name for this view."); return; }
          const id = crypto.randomUUID();
          setSavedViews((views) => [...views.filter((view) => view.name.toLowerCase() !== name.toLowerCase()), { id, name, filters }]);
          setSelectedViewId(id);
          setSaveViewOpen(false); messageApi.success("Inbox view saved.");
        }}>
        <Input autoFocus maxLength={40} value={viewName} onChange={(event) => setViewName(event.target.value)} placeholder="For example: Urgent Instagram" />
      </Modal>

      <div className="flex items-center justify-between border-b border-line bg-inset px-4 py-1.5 sm:px-5">
        <span className="tnum text-xs text-fg-muted" aria-live="polite">
          {conversations.length} of {total} conversations{refreshing && " · Updating..."}
        </span>
        <Badge tone={isMockMode ? "neutral" : "success"} icon={<span className={`size-1.5 rounded-full ${isMockMode ? "bg-fg-muted" : "bg-success"}`} />}>
          {isMockMode ? "Mock mode" : "Live API"}
        </Badge>
      </div>

      {selectedConversationIds.length > 0 && (
        <div className="flex flex-wrap items-center gap-2 border-b border-line bg-surface-hover px-4 py-2 sm:px-5">
          <span className="mr-1 text-xs font-medium text-fg-secondary">{selectedConversationIds.length} selected</span>
          <Select aria-label="Set selected status" placeholder="Set status" className="w-36" loading={bulkUpdating}
            options={["Open", "Pending", "Escalated", "Resolved"].map((value) => ({ value, label: value }))}
            onChange={(value: ConversationStatus) => void handleBulkStatus(value)} />
          <Select aria-label="Set selected priority" placeholder="Set priority" className="w-36" loading={bulkUpdating}
            options={["Low", "Normal", "High", "Urgent"].map((value) => ({ value, label: value }))}
            onChange={(value: ConversationPriority) => void handleBulkPriority(value)} />
          {!isMockMode && <Select aria-label="Assign selected conversations" placeholder="Set assignee" className="w-48" loading={bulkUpdating}
            options={[{ value: "__unassign__", label: "Unassign" }, ...assignableMembers.map((member) => ({ value: member.userId, label: `${member.name} (${member.role})` }))]}
            onChange={(value: string) => void handleBulkAssign(value)} />}
          <Input aria-label="Bulk tag name" className="w-36" maxLength={31} placeholder="Tag name" value={bulkTagDraft}
            onChange={(event) => setBulkTagDraft(event.target.value)} />
          <Button size="small" disabled={!bulkTagDraft.trim()} loading={bulkUpdating} onClick={() => void handleBulkTag("Add")}>Add tag</Button>
          <Button size="small" disabled={!bulkTagDraft.trim()} loading={bulkUpdating} onClick={() => void handleBulkTag("Remove")}>Remove tag</Button>
          <Button size="small" type="text" onClick={() => setSelectedConversationIds([])}>Clear selection</Button>
        </div>
      )}

      <ConversationList
        conversations={conversations}
        onSelect={handleSelectConversation}
        selectedIds={selectedConversationIds}
        onToggleSelected={toggleConversationSelection}
      />

      {total > PAGE_SIZE && (
        <div className="flex justify-end border-t border-line px-4 py-2 sm:px-5">
          <Pagination size="small" current={page} pageSize={PAGE_SIZE} total={total} showSizeChanger={false}
            onChange={(next) => showResults(filters, next)} />
        </div>
      )}
    </main>
  );
}

function getInboxErrorMessage(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 401) return "Your session has expired. Sign in again.";
    if (error.status === 403) return "You do not have access to this organization inbox.";
    if (error.status && error.status >= 500) return "The inbox service is temporarily unavailable.";
    return error.message;
  }

  return "Unable to load inbox.";
}

function getConversationErrorMessage(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 404) return "The selected conversation no longer exists.";
    if (error.status === 403) return "You do not have access to this conversation.";
    if (error.status && error.status >= 500) return "The conversation service is temporarily unavailable.";
    return error.message;
  }

  return "Unable to load conversation.";
}
