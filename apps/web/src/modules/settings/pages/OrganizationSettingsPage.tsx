import { DeleteOutlined, LockOutlined, PlusOutlined, TeamOutlined } from "../../../shared/icons";
import { Badge, DataTable, EmptyState, Panel, PanelHeader } from "../../../shared/ui";
import { Alert, Button, Form, Input, Modal, Popconfirm, Select, message } from "antd";
import { useEffect, useState } from "react";
import {
  createMembership,
  deleteMembership,
  getMemberships,
  getOrganizationAudit,
  updateMembershipRole,
  type CreateMembershipInput,
  type Membership,
  type OrganizationAuditEvent,
} from "../../../api/memberships";
import type { OrganizationRole } from "../../auth/types/auth";
import { SecurityLogPanel } from "../components/SecurityLogPanel";

const roles: OrganizationRole[] = ["Owner", "Admin", "Agent", "Viewer"];

interface OrganizationSettingsPageProps {
  currentUserId: string;
  currentRole: OrganizationRole;
  organizationName: string;
}

export function OrganizationSettingsPage({
  currentUserId,
  currentRole,
  organizationName,
}: OrganizationSettingsPageProps) {
  const canManage = currentRole === "Owner" || currentRole === "Admin";
  const [members, setMembers] = useState<Membership[]>([]);
  const [auditEvents, setAuditEvents] = useState<OrganizationAuditEvent[]>([]);
  const [loading, setLoading] = useState(canManage);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [form] = Form.useForm<CreateMembershipInput>();
  const [messageApi, contextHolder] = message.useMessage();

  useEffect(() => {
    if (!canManage) {
      return;
    }

    async function load() {
      try {
        const [currentMembers, events] = await Promise.all([getMemberships(), getOrganizationAudit()]);
        setMembers(currentMembers);
        setAuditEvents(events);
      } catch {
        setError("Unable to load organization members.");
      } finally {
        setLoading(false);
      }
    }

    void load();
  }, [canManage]);

  if (!canManage) {
    return (
      <Panel>
        <EmptyState
          icon={<LockOutlined />}
          title="Administrator access required"
          description="Only organization owners and administrators can manage memberships."
        />
      </Panel>
    );
  }

  const handleCreate = async (values: CreateMembershipInput) => {
    setSaving(true);
    try {
      const created = await createMembership(values);
      setMembers((current) => [...current, created].sort((a, b) => a.name.localeCompare(b.name)));
      setAuditEvents(await getOrganizationAudit());
      form.resetFields();
      setModalOpen(false);
      messageApi.success("Member added to the organization.");
    } catch {
      messageApi.error("Unable to add the member. Check the email, password, and role.");
    } finally {
      setSaving(false);
    }
  };

  const handleRoleChange = async (membership: Membership, role: OrganizationRole) => {
    try {
      const updated = await updateMembershipRole(membership.id, role);
      setMembers((current) => current.map((item) => item.id === updated.id ? updated : item));
      setAuditEvents(await getOrganizationAudit());
      messageApi.success("Member role updated.");
    } catch {
      messageApi.error("Unable to change this role.");
    }
  };

  const handleDelete = async (membership: Membership) => {
    try {
      await deleteMembership(membership.id);
      setMembers((current) => current.filter((item) => item.id !== membership.id));
      setAuditEvents(await getOrganizationAudit());
      messageApi.success("Member removed.");
    } catch {
      messageApi.error("Unable to remove this membership.");
    }
  };

  return (
    <div className="space-y-4">
      {contextHolder}

      {error && <Alert type="error" showIcon title={error} />}

      <Panel className="overflow-hidden">
        <PanelHeader
          title="Organization members"
          description={`Manage access to ${organizationName}. Authorization is enforced by the API.`}
          actions={
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setModalOpen(true)}>
              Add member
            </Button>
          }
        />
        <div className="border-t border-line">
          <DataTable<Membership>
            rows={members}
            rowId={(member) => member.id}
            loading={loading}
            empty={<EmptyState icon={<TeamOutlined />} title="No members to show." />}
            columns={[
              {
                title: "Member",
                render: (_, member) => (
                  <div>
                    <span className="block text-[13px] font-medium text-fg">{member.name}</span>
                    <span className="block text-xs text-fg-muted">{member.email}</span>
                  </div>
                ),
              },
              {
                title: "Role",
                render: (_, member) => member.userId === currentUserId ? (
                  <Badge>{member.role} · You</Badge>
                ) : (
                  <Select
                    aria-label={`Role for ${member.name}`}
                    value={member.role}
                    className="w-32"
                    onChange={(role: OrganizationRole) => void handleRoleChange(member, role)}
                    options={roles
                      .filter((role) => currentRole === "Owner" || role !== "Owner")
                      .map((role) => ({ value: role, label: role }))}
                  />
                ),
              },
              {
                title: "Joined",
                dataIndex: "createdAt",
                render: (value: string) => <span className="tnum">{new Date(value).toLocaleDateString()}</span>,
              },
              {
                title: "",
                align: "right",
                render: (_, member) => member.userId !== currentUserId && (
                  <Popconfirm
                    title="Remove this member?"
                    description="They will lose access to this organization."
                    onConfirm={() => void handleDelete(member)}
                  >
                    <Button danger type="text" icon={<DeleteOutlined />} aria-label={`Remove ${member.name}`} />
                  </Popconfirm>
                ),
              },
            ]}
          />
        </div>
      </Panel>

      <Panel className="overflow-hidden">
        <PanelHeader title="Access activity" description="Recent membership and role changes in this workspace." />
        <div className="border-t border-line">
          {auditEvents.length ? auditEvents.map((event) => (
            <article key={event.id} className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1 border-b border-line px-5 py-3 last:border-b-0">
              <p className="m-0 text-[13px] text-fg"><span className="font-medium">{event.actorName}</span> {event.summary}</p>
              <time className="tnum text-xs text-fg-muted" dateTime={event.createdAt}>{new Date(event.createdAt).toLocaleString()}</time>
            </article>
          )) : <EmptyState title="No access changes recorded yet." />}
        </div>
      </Panel>

      <SecurityLogPanel />

      <Modal
        title="Add organization member"
        open={modalOpen}
        onCancel={() => setModalOpen(false)}
        onOk={() => form.submit()}
        confirmLoading={saving}
        okText="Add member"
      >
        <Form<CreateMembershipInput>
          form={form}
          layout="vertical"
          initialValues={{ role: "Agent" }}
          onFinish={(values) => void handleCreate(values)}
        >
          <Form.Item label="Name" name="name" rules={[{ required: true }]}>
            <Input autoComplete="name" />
          </Form.Item>
          <Form.Item label="Email" name="email" rules={[{ required: true }, { type: "email" }]}>
            <Input autoComplete="email" />
          </Form.Item>
          <Form.Item
            label="Temporary password"
            name="temporaryPassword"
            extra="Required for a new user; ignored when adding an existing user to another workspace."
            rules={[{ min: 12 }]}
          >
            <Input.Password autoComplete="new-password" />
          </Form.Item>
          <Form.Item label="Role" name="role" rules={[{ required: true }]}>
            <Select
              options={roles
                .filter((role) => currentRole === "Owner" || role !== "Owner")
                .map((role) => ({ value: role, label: role }))}
            />
          </Form.Item>
        </Form>
      </Modal>
    </div>
  );
}
