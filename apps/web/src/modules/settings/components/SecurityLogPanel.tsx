import { useEffect, useState } from "react";
import { Alert, Button } from "antd";
import { getSecurityEvents, verifySecurityLog, type SecurityEvent } from "../../../api/security";
import { EmptyState, Panel, PanelHeader } from "../../../shared/ui";

export function SecurityLogPanel() {
  const [events, setEvents] = useState<SecurityEvent[]>([]);
  const [failed, setFailed] = useState(false);
  const [checking, setChecking] = useState(false);
  const [intact, setIntact] = useState<boolean | null>(null);

  useEffect(() => {
    void getSecurityEvents().then(setEvents).catch(() => setFailed(true));
  }, []);

  async function handleVerify() {
    setChecking(true);
    setFailed(false);
    try {
      setIntact((await verifySecurityLog()).valid);
    } catch {
      setIntact(null);
      setFailed(true);
    } finally {
      setChecking(false);
    }
  }

  return (
    <Panel className="overflow-hidden">
      <PanelHeader
        title="Security log"
        description="Sign-ins, lockouts, and account and AI safety events. Entries are cryptographically chained."
        actions={<Button size="small" loading={checking} onClick={() => void handleVerify()}>Check integrity</Button>}
      />
      {failed && <Alert banner type="error" title="The security log could not be read." />}
      {intact === true && <Alert banner type="success" title="The chain is intact: no entry on record was changed or reordered, and none is missing in between." />}
      {intact === false && <Alert banner type="error" title="The log was altered outside the application. Treat it as a security incident." />}
      <div className="max-h-96 overflow-y-auto border-t border-line">
        {events.map((event) => (
          <article key={event.sequence} className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1 border-b border-line px-5 py-3 last:border-b-0">
            <p className="m-0 min-w-0 text-[13px] text-fg">
              <span className="font-medium">{event.userName ?? "System"}</span> {event.summary}
            </p>
            <span className="tnum text-xs text-fg-muted">
              {event.ipAddress && `${event.ipAddress} · `}
              <time dateTime={event.occurredAt}>{new Date(event.occurredAt).toLocaleString()}</time>
            </span>
          </article>
        ))}
        {!events.length && !failed && <EmptyState title="No security events yet." />}
      </div>
    </Panel>
  );
}
