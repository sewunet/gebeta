import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { api, post } from "../lib/api";
import { can } from "../lib/types";
import type { Section } from "../ui/fiori";
import { useSession } from "./context";
import { isReference, words } from "./history";

type NoteDto = { id: string; entityId: string; text: string; at: string; by?: string };
type ChangeRecord = { entityId: string; entityType: string; at: string; by: string; action: "Created" | "Changed" | "Deleted"; field?: string; oldValue?: string; newValue?: string };
type Entry =
  | { kind: "note"; at: string; by?: string; text: string }
  | { kind: "change"; at: string; by: string; created: boolean; deleted: boolean; changes: ChangeRecord[] };

/**
 * The side panel beside a record's sheet (the Odoo chatter): a box to log a note, the record's files, and one feed, newest first, of the notes and of
 * every change made to the record (changes saved together show together). Whoever may read the record may log a note; it does not change the record.
 */
export function Chatter({ id, asides }: { id?: string; asides: Section[] }) {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [text, setText] = useState("");
  const mayHistory = can(me, "core.history.read");
  const notes = useQuery({ queryKey: ["notes", id], enabled: !!id && !!company, retry: false,
    queryFn: () => api<NoteDto[]>(`/api/notes?companyId=${company!.id}&entityId=${id}`) });
  const history = useQuery({ queryKey: ["history", id], enabled: !!id && mayHistory, queryFn: () => api<ChangeRecord[]>(`/api/history/${id}`) });
  const write = useMutation({
    mutationFn: (body: string) => post<NoteDto>("/api/notes", { companyId: company!.id, entityId: id, text: body }),
    onSuccess: () => { setText(""); void queryClient.invalidateQueries({ queryKey: ["notes", id] }); },
  });
  const onSubmit = (e: FormEvent) => { e.preventDefault(); if (text.trim()) write.mutate(text); };
  const when = (iso: string) => new Date(iso).toLocaleString(i18n.language === "am" ? "am-ET" : "en-GB", { dateStyle: "medium", timeStyle: "short" });

  // Changes saved in the same moment by the same person are one entry, as one save.
  const changes: Entry[] = [];
  for (const h of history.data ?? []) {
    const last = changes[changes.length - 1];
    if (last?.kind === "change" && last.by === h.by && Math.abs(new Date(last.at).getTime() - new Date(h.at).getTime()) < 2000) {
      last.changes.push(h); last.created ||= h.action === "Created"; last.deleted ||= h.action === "Deleted";
    } else changes.push({ kind: "change", at: h.at, by: h.by, created: h.action === "Created", deleted: h.action === "Deleted", changes: [h] });
  }
  const feed: Entry[] = [...(notes.data ?? []).map((n): Entry => ({ kind: "note", at: n.at, by: n.by, text: n.text })), ...changes]
    .sort((a, b) => b.at.localeCompare(a.at));
  const files = asides.filter((s) => s.id !== "history");
  const canNote = !!id && !notes.isError;

  return (
    <aside className="chatter" aria-label={t("chatter.title")}>
      {canNote && (
        <form className="chatter-note" onSubmit={onSubmit}>
          <label className="sr-only" htmlFor={`note-${id}`}>{t("chatter.note")}</label>
          <textarea id={`note-${id}`} rows={2} maxLength={4000} placeholder={t("chatter.placeholder")} value={text} onChange={(e) => setText(e.target.value)} />
          <div className="chatter-note-bar">
            {write.isError && <span className="error" role="alert">{write.error.message}</span>}
            <button type="submit" disabled={write.isPending || !text.trim()}>{t("chatter.log")}</button>
          </div>
        </form>
      )}
      {files.map((s) => <section key={s.id} className="chatter-part"><h2>{s.title}</h2>{s.content}</section>)}
      {(canNote || mayHistory) && (
        <section className="chatter-part">
          <h2>{t("chatter.activity")}</h2>
          {(notes.isPending && canNote) || (history.isPending && mayHistory) ? <p className="muted small">{t("common.loading")}</p>
            : feed.length === 0 ? <p className="muted small">{t("chatter.none")}</p> : (
              <ol className="chatter-feed">
                {feed.map((e, i) => (
                  <li key={i} className={e.kind}>
                    <span className="chatter-avatar" aria-hidden>{(e.by ?? "?").slice(0, 1).toUpperCase()}</span>
                    <div>
                      <p className="chatter-meta"><strong>{e.by ?? "—"}</strong> <time dateTime={e.at}>{when(e.at)}</time></p>
                      {e.kind === "note" ? <p className="chatter-text">{e.text}</p> : e.created ? <p className="chatter-text muted">{t("history.Created")}</p>
                        : e.deleted ? <p className="chatter-text muted">{t("history.Deleted")}</p> : (
                          <ul className="chatter-changes">
                            {e.changes.filter((c) => c.action === "Changed").map((c, j) => (
                              <li key={j}>{words(c.field ?? "")}: {isReference(c.field ?? "") && c.oldValue == null && c.newValue == null ? t("history.referenceChanged")
                                : <>{c.oldValue ?? "—"} <span aria-hidden>→</span><span className="sr-only">{t("chatter.to")}</span> {c.newValue ?? "—"}</>}</li>
                            ))}
                          </ul>
                        )}
                    </div>
                  </li>
                ))}
              </ol>
            )}
        </section>
      )}
    </aside>
  );
}
