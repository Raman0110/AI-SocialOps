import { useEffect, useMemo, useState } from "react";
import { Alert, Button, Form, Input, Popconfirm, message } from "antd";
import { BookOutlined, DeleteOutlined, PlusOutlined } from "../../../shared/icons";
import { EmptyState, Panel, PanelHeader, PanelSection, SkeletonRows } from "../../../shared/ui";
import {
  defaultKnowledgeDataSource,
  type KnowledgeDataSource,
} from "../services/knowledgeDataSource";
import {
  KNOWLEDGE_CONTENT_MAX_LENGTH,
  KNOWLEDGE_TITLE_MAX_LENGTH,
  type CreateKnowledgeEntryInput,
  type KnowledgeEntry,
} from "../types/knowledge";

interface KnowledgePageProps {
  dataSource?: KnowledgeDataSource;
}

export function KnowledgePage({ dataSource = defaultKnowledgeDataSource }: KnowledgePageProps) {
  const [entries, setEntries] = useState<KnowledgeEntry[]>([]);
  const [searchTerm, setSearchTerm] = useState("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [form] = Form.useForm<CreateKnowledgeEntryInput>();
  const [messageApi, contextHolder] = message.useMessage();

  const filteredEntries = useMemo(() => {
    const term = searchTerm.trim().toLowerCase();

    if (!term) return entries;

    return entries.filter(
      (entry) =>
        entry.title.toLowerCase().includes(term) || entry.content.toLowerCase().includes(term),
    );
  }, [entries, searchTerm]);

  useEffect(() => {
    async function loadEntries() {
      try {
        setLoading(true);
        setEntries(await dataSource.getKnowledgeEntries());
      } catch {
        setError("Unable to load the knowledge base.");
      } finally {
        setLoading(false);
      }
    }

    loadEntries();
  }, [dataSource]);

  async function handleCreate(values: CreateKnowledgeEntryInput) {
    try {
      setSaving(true);
      const created = await dataSource.createKnowledgeEntry(values);
      setEntries((current) =>
        [...current, created].sort((a, b) => a.title.localeCompare(b.title)),
      );
      form.resetFields();
      messageApi.success("Knowledge entry added.");
    } catch {
      messageApi.error("Unable to add the entry. Admin access is required.");
    } finally {
      setSaving(false);
    }
  }

  async function handleDelete(id: string) {
    try {
      await dataSource.deleteKnowledgeEntry(id);
      setEntries((current) => current.filter((entry) => entry.id !== id));
      messageApi.success("Knowledge entry deleted.");
    } catch {
      messageApi.error("Unable to delete the entry. Admin access is required.");
    }
  }

  if (loading) {
    return (
      <Panel as="div" className="overflow-hidden" aria-busy="true">
        <span className="sr-only">Loading knowledge base...</span>
        <SkeletonRows rows={5} columns={3} />
      </Panel>
    );
  }

  if (error) {
    return (
      <div className="mx-auto max-w-xl pt-10">
        <Alert showIcon type="error" title={error} />
      </div>
    );
  }

  return (
    <div className="grid grid-cols-1 items-start gap-4 xl:grid-cols-[1.2fr_0.8fr]">
      {contextHolder}

      <Panel className="min-w-0">
        <PanelHeader
          title="Business knowledge"
          description={`${filteredEntries.length} of ${entries.length} entries the AI agent can answer from`}
        />
        <PanelSection>
          <Input.Search
            value={searchTerm}
            onChange={(event) => setSearchTerm(event.target.value)}
            placeholder="Search entries"
            allowClear
          />
        </PanelSection>

        {filteredEntries.length === 0 ? (
          <PanelSection>
            {entries.length === 0 ? (
              <EmptyState
                icon={<BookOutlined />}
                title="No knowledge entries yet"
                description="Add an FAQ or policy for the agent to answer from."
              />
            ) : (
              <EmptyState icon={<BookOutlined />} title="No entries match your search." />
            )}
          </PanelSection>
        ) : (
          filteredEntries.map((entry) => (
            <PanelSection key={entry.id}>
              <article>
                <div className="flex items-start justify-between gap-3">
                  <h3 className="m-0 min-w-0 break-words text-[13px] font-medium leading-6 text-fg">
                    {entry.title}
                  </h3>
                  <Popconfirm
                    title="Delete this entry?"
                    okText="Delete"
                    onConfirm={() => handleDelete(entry.id)}
                  >
                    <Button
                      type="text"
                      size="small"
                      danger
                      icon={<DeleteOutlined />}
                      aria-label={`Delete ${entry.title}`}
                    />
                  </Popconfirm>
                </div>
                <p className="m-0 whitespace-pre-wrap break-words text-[13px] leading-5 text-fg-secondary">
                  {entry.content}
                </p>
              </article>
            </PanelSection>
          ))
        )}
      </Panel>

      <Panel className="min-w-0">
        <PanelHeader title="Add entry" />
        <PanelSection>
          <Form form={form} layout="vertical" onFinish={handleCreate}>
            <Form.Item
              label="Title"
              name="title"
              rules={[{ required: true, whitespace: true, message: "Title is required" }]}
            >
              <Input maxLength={KNOWLEDGE_TITLE_MAX_LENGTH} placeholder="e.g. Refund policy" />
            </Form.Item>
            <Form.Item
              label="Content"
              name="content"
              rules={[{ required: true, whitespace: true, message: "Content is required" }]}
            >
              <Input.TextArea
                rows={6}
                maxLength={KNOWLEDGE_CONTENT_MAX_LENGTH}
                showCount
                placeholder="What should the agent tell customers?"
              />
            </Form.Item>
            <Button type="primary" htmlType="submit" icon={<PlusOutlined />} loading={saving}>
              Add entry
            </Button>
          </Form>
        </PanelSection>
      </Panel>
    </div>
  );
}
