import { useEffect, useState } from "react";
import { Button, Input, Select, message } from "antd";
import { addInternalNote, assignConversation, getAssignableMembers, getInternalNotes, unassignConversation } from "../../../api/conversationWork";
import type { AssignableMember, InternalNote } from "../types/conversations";

export function ConversationCollaboration({ conversationId, assignedToUserId, assignedToName, onChanged }: {
  conversationId: string; assignedToUserId?: string | null; assignedToName?: string | null; onChanged: () => void;
}) {
  const [members, setMembers] = useState<AssignableMember[]>([]);
  const [notes, setNotes] = useState<InternalNote[]>([]);
  const [draft, setDraft] = useState("");
  const [saving, setSaving] = useState(false);
  const [assigneeId, setAssigneeId] = useState(assignedToUserId ?? undefined);
  const [assigneeName, setAssigneeName] = useState(assignedToName ?? null);

  useEffect(() => {
    void Promise.all([getAssignableMembers(), getInternalNotes(conversationId)])
      .then(([people, existingNotes]) => { setMembers(people); setNotes(existingNotes); })
      .catch(() => message.error("Unable to load conversation collaboration details."));
  }, [conversationId]);

  const saveNote = async () => {
    if (!draft.trim()) return;
    setSaving(true);
    try {
      const note = await addInternalNote(conversationId, draft.trim());
      setNotes((current) => [...current, note]);
      setDraft("");
    } catch { message.error("Unable to save internal note."); }
    finally { setSaving(false); }
  };

  return <section className="grid gap-4 border-b border-line bg-surface px-4 py-3 lg:grid-cols-[220px_minmax(0,1fr)] sm:px-5">
    <div>
      <label className="mb-1 block text-xs font-medium text-fg-muted" htmlFor="conversation-assignee">Assigned to</label>
      <Select id="conversation-assignee" aria-label="Assign conversation" className="w-full" placeholder="Unassigned" allowClear
        value={assigneeId} options={members.map((member) => ({ value: member.userId, label: `${member.name} (${member.role})` }))}
        onChange={async (userId) => { try { if (userId) await assignConversation(conversationId, userId); else await unassignConversation(conversationId); const selected = members.find((member) => member.userId === userId); setAssigneeId(userId); setAssigneeName(selected?.name ?? null); onChanged(); } catch { message.error("Unable to update assignment."); } }} />
      <p className="m-0 mt-1 text-xs text-fg-muted">{assigneeName ? `Owned by ${assigneeName}` : "No owner assigned"}</p>
    </div>
    <div>
      <p className="m-0 mb-2 text-xs font-medium text-fg-muted">Internal notes · visible to your team only</p>
      <div className="mb-2 max-h-24 space-y-2 overflow-y-auto">
        {notes.map((note) => <article key={note.id} className="rounded-md bg-inset px-3 py-2"><p className="m-0 whitespace-pre-wrap text-[13px] text-fg">{note.content}</p><p className="m-0 mt-1 text-[11px] text-fg-muted">{note.authorName} · {new Date(note.createdAt).toLocaleString()}</p></article>)}
        {notes.length === 0 && <p className="m-0 text-xs text-fg-muted">No internal notes yet.</p>}
      </div>
      <div className="flex gap-2"><Input aria-label="Internal note" value={draft} maxLength={5000} onChange={(event) => setDraft(event.target.value)} onPressEnter={(event) => { if (!event.shiftKey) { event.preventDefault(); void saveNote(); } }} placeholder="Add a note for your team" /><Button type="primary" loading={saving} disabled={!draft.trim()} onClick={() => void saveNote()}>Add note</Button></div>
    </div>
  </section>;
}
