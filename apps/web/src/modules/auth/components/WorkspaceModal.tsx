import { CheckOutlined, PlusOutlined } from "../../../shared/icons";
import { Badge } from "../../../shared/ui";
import { Alert, Button, Divider, Input, Modal } from "antd";
import { useState } from "react";
import type { AuthOrganization } from "../types/auth";

interface WorkspaceModalProps {
  open: boolean;
  currentOrganizationId: string;
  memberships: AuthOrganization[];
  onClose: () => void;
  onSwitch: (organizationId: string) => Promise<void>;
  onCreate: (name: string) => Promise<void>;
}

export function WorkspaceModal({
  open,
  currentOrganizationId,
  memberships,
  onClose,
  onSwitch,
  onCreate,
}: WorkspaceModalProps) {
  const [switchingId, setSwitchingId] = useState<string | null>(null);
  const [name, setName] = useState("");
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSwitch = async (organizationId: string) => {
    setSwitchingId(organizationId);
    try {
      await onSwitch(organizationId);
      onClose();
    } finally {
      setSwitchingId(null);
    }
  };

  const handleCreate = async () => {
    const trimmedName = name.trim();
    if (!trimmedName) return;

    setCreating(true);
    setError(null);
    try {
      await onCreate(trimmedName);
      setName("");
      onClose();
    } catch {
      setError("The workspace could not be created. Check the name and try again.");
    } finally {
      setCreating(false);
    }
  };

  return (
    <Modal title="Switch workspace" open={open} onCancel={onClose} footer={null}>
      <ul className="m-0 list-none divide-y divide-line p-0">
        {memberships.map((membership) => (
          <li key={membership.id} className="flex items-center justify-between gap-3 py-2.5">
            <div className="min-w-0">
              <span className="block truncate text-[13px] font-medium text-fg">{membership.name}</span>
              <span className="block text-xs text-fg-muted">{membership.role}</span>
            </div>
            {membership.id === currentOrganizationId ? (
              <Badge tone="info" icon={<CheckOutlined />}>Current</Badge>
            ) : (
              <Button
                size="small"
                aria-label={`Switch to ${membership.name}`}
                loading={switchingId === membership.id}
                onClick={() => void handleSwitch(membership.id)}
              >
                Switch
              </Button>
            )}
          </li>
        ))}
      </ul>
      <Divider>Create a workspace</Divider>
      {error ? <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} /> : null}
      <div style={{ display: "flex", gap: 8 }}>
        <Input
          aria-label="Workspace name"
          placeholder="Workspace name"
          value={name}
          maxLength={200}
          onChange={(event) => setName(event.target.value)}
          onPressEnter={() => void handleCreate()}
        />
        <Button
          type="primary"
          icon={<PlusOutlined />}
          loading={creating}
          disabled={!name.trim()}
          onClick={() => void handleCreate()}
        >
          Create
        </Button>
      </div>
    </Modal>
  );
}
