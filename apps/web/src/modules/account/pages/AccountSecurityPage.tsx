import { useEffect, useState } from "react";
import { Alert, Button, Form, Input, Modal, QRCode, message } from "antd";
import {
  beginMfaSetup,
  changePassword,
  disableMfa,
  enableMfa,
  getAccountSecurity,
  revokeSession,
  type AccountSecurity,
  type MfaSetup,
} from "../../../api/security";
import { ApiError } from "../../../api/client";
import { ShieldAlertIcon, ShieldCheckIcon } from "../../../shared/icons";
import { Badge, Panel, PanelHeader } from "../../../shared/ui";

type MfaStep =
  | { name: "password" }
  | { name: "scan"; setup: MfaSetup }
  | { name: "codes"; recoveryCodes: string[] }
  | { name: "disable" };

export function AccountSecurityPage() {
  const [security, setSecurity] = useState<AccountSecurity | null>(null);
  const [loadError, setLoadError] = useState(false);
  const [step, setStep] = useState<MfaStep | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [passwordForm] = Form.useForm<{ current: string; next: string }>();
  const [messageApi, contextHolder] = message.useMessage();

  function load() {
    return getAccountSecurity()
      .then((result) => { setSecurity(result); setLoadError(false); })
      .catch(() => setLoadError(true));
  }

  useEffect(() => { void load(); }, []);

  async function run(action: () => Promise<void>) {
    setSaving(true);
    setError(null);
    try {
      await action();
    } catch (actionError) {
      setError(describeError(actionError));
    } finally {
      setSaving(false);
    }
  }

  function openStep(next: MfaStep) {
    setError(null);
    setStep(next);
  }

  function closeStep() {
    setStep(null);
    setError(null);
  }

  return (
    <div className="max-w-3xl space-y-4">
      {contextHolder}
      {loadError && <Alert type="error" showIcon title="Unable to load your security settings." />}

      <Panel>
        <PanelHeader
          title="Two-step verification"
          description="Asks for a code from your phone when you sign in, so a stolen password is not enough."
          actions={security && (security.mfaEnabled ? (
            <>
              <Badge tone="success" icon={<ShieldCheckIcon />}>On</Badge>
              <Button size="small" danger onClick={() => openStep({ name: "disable" })}>Turn off</Button>
            </>
          ) : (
            <>
              <Badge tone="warning" icon={<ShieldAlertIcon />}>Off</Badge>
              <Button size="small" type="primary" onClick={() => openStep({ name: "password" })}>Turn on</Button>
            </>
          ))}
        />
        {security?.mfaEnabled && (
          <p className="m-0 px-5 pb-4 text-xs text-fg-muted">{security.recoveryCodesLeft} recovery codes left.</p>
        )}
      </Panel>

      <Panel>
        <PanelHeader title="Password" description="Changing it signs you out everywhere else." />
        <Form
          form={passwordForm}
          layout="vertical"
          requiredMark={false}
          className="!px-5 !pb-5"
          onFinish={async ({ current, next }) => {
            setSaving(true);
            try {
              await changePassword(current, next);
              passwordForm.resetFields();
              messageApi.success("Password changed.");
              await load();
            } catch (changeError) {
              messageApi.error(describeError(changeError));
            } finally {
              setSaving(false);
            }
          }}
        >
          <Form.Item label="Current password" name="current" rules={[{ required: true }]}>
            <Input.Password autoComplete="current-password" />
          </Form.Item>
          <Form.Item
            label="New password"
            name="next"
            extra="At least 12 characters. A few unrelated words work well."
            rules={[{ required: true }, { min: 12 }]}
          >
            <Input.Password autoComplete="new-password" maxLength={128} />
          </Form.Item>
          <Button htmlType="submit" loading={saving && !step}>Change password</Button>
        </Form>
      </Panel>

      <Panel className="overflow-hidden">
        <PanelHeader title="Where you are signed in" description="End any session you do not recognize, then change your password." />
        <ul className="m-0 list-none border-t border-line p-0">
          {security?.sessions.map((session) => (
            <li key={session.id} className="flex items-center justify-between gap-3 border-b border-line px-5 py-3 last:border-b-0">
              <div className="min-w-0">
                <p className="m-0 truncate text-[13px] text-fg">{session.userAgent || "Unknown device"}</p>
                <p className="m-0 text-xs text-fg-muted">
                  {session.ipAddress ?? "Unknown address"} · last active {new Date(session.lastActiveAt).toLocaleString()}
                </p>
              </div>
              {session.isCurrent ? <Badge tone="info">This device</Badge> : (
                <Button
                  size="small"
                  danger
                  onClick={async () => {
                    try {
                      await revokeSession(session.id);
                      messageApi.success("Session ended.");
                      await load();
                    } catch {
                      messageApi.error("Unable to end this session.");
                    }
                  }}
                >
                  End session
                </Button>
              )}
            </li>
          ))}
        </ul>
      </Panel>

      <Modal
        title={step?.name === "disable" ? "Turn off two-step verification" : "Turn on two-step verification"}
        open={step !== null}
        onCancel={closeStep}
        footer={null}
        destroyOnHidden
        // The recovery codes are shown once, so closing them has to be deliberate.
        mask={{ closable: false }}
        closable={step?.name !== "codes"}
        keyboard={step?.name !== "codes"}
      >
        {error && <Alert type="error" showIcon title={error} className="!mb-4" />}

        {step?.name === "password" && (
          <Form<{ password: string }>
            layout="vertical"
            requiredMark={false}
            onFinish={({ password }) => void run(async () => setStep({ name: "scan", setup: await beginMfaSetup(password) }))}
          >
            <Form.Item label="Confirm your password" name="password" rules={[{ required: true }]}>
              <Input.Password autoFocus autoComplete="current-password" />
            </Form.Item>
            <Button type="primary" htmlType="submit" loading={saving}>Continue</Button>
          </Form>
        )}

        {step?.name === "scan" && (
          <Form<{ code: string }>
            layout="vertical"
            requiredMark={false}
            onFinish={({ code }) => void run(async () => {
              const { recoveryCodes } = await enableMfa(code);
              setStep({ name: "codes", recoveryCodes });
              await load();
            })}
          >
            <p className="mt-0 text-[13px] text-fg-secondary">Scan this with an authenticator app, or type in the key.</p>
            <QRCode type="svg" value={step.setup.uri} />
            <p className="tnum break-all text-xs text-fg-muted">Key: <code>{step.setup.secret}</code></p>
            <Form.Item label="Verification code" name="code" rules={[{ required: true }]}>
              <Input autoComplete="one-time-code" inputMode="numeric" maxLength={6} />
            </Form.Item>
            <Button type="primary" htmlType="submit" loading={saving}>Turn on</Button>
          </Form>
        )}

        {step?.name === "codes" && (
          <>
            <Alert
              type="warning"
              showIcon
              title="Save these recovery codes now. They are not shown again."
              description="Each one signs you in once if you lose your phone."
            />
            <ul aria-label="Recovery codes" className="tnum my-4 grid list-none grid-cols-1 gap-1 rounded-md bg-inset p-3 text-[13px] sm:grid-cols-2">
              {step.recoveryCodes.map((code) => <li key={code}><code>{code}</code></li>)}
            </ul>
            <Button type="primary" onClick={closeStep}>I saved them</Button>
          </>
        )}

        {step?.name === "disable" && (
          <Form<{ password: string; code: string }>
            layout="vertical"
            requiredMark={false}
            onFinish={({ password, code }) => void run(async () => {
              await disableMfa(password, code);
              closeStep();
              await load();
            })}
          >
            <Form.Item label="Password" name="password" rules={[{ required: true }]}>
              <Input.Password autoFocus autoComplete="current-password" />
            </Form.Item>
            <Form.Item label="Verification or recovery code" name="code" rules={[{ required: true }]}>
              <Input autoComplete="one-time-code" maxLength={19} />
            </Form.Item>
            <Button danger type="primary" htmlType="submit" loading={saving}>Turn off</Button>
          </Form>
        )}
      </Modal>
    </div>
  );
}

function describeError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 429) return "Too many attempts. Wait a minute and try again.";
    const details = error.details as { detail?: string } | undefined;
    if (details?.detail) return details.detail;
  }
  return "Something went wrong. Try again.";
}
