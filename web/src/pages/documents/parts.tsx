import { Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { ObjectStatus } from "../../ui/fiori";
import { addressee, CHANNELS, OUTGOING_TONE, PAGE, recipientName, STATUS_TONE, URGENCIES, type Choices, type Letter, type LetterRow, type Movement, type OutgoingRow } from "./model";
import { DateField } from "../../app/DateField";

/** Letters in a table: the register and "my letters". What a confidential letter says is missing for a reader who may not open it. */
export function LetterTable({ rows }: { rows: LetterRow[] }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  return (
    <table className="table responsive">
      <thead><tr><th>{t("fields.number")}</th><th>{t("letters.receivedOn")}</th><th>{t("letters.sender")}</th><th>{t("letters.subject")}</th><th>{t("letters.with")}</th>
        <th>{t("letters.replyBy")}</th><th>{t("fields.status")}</th></tr></thead>
      <tbody>{rows.map((l) => (
        <tr key={l.id}>
          <td data-label={t("fields.number")} className="mono">{l.hidden ? l.number : <Link to="/letters/incoming/$id" params={{ id: l.id }}>{l.number}</Link>}</td>
          <td data-label={t("letters.receivedOn")}>{date(l.receivedOn)}</td>
          <td data-label={t("letters.sender")}>{l.hidden ? "—" : l.senderName}{l.senderReference && <div className="muted small">{l.senderReference}</div>}</td>
          <td data-label={t("letters.subject")}>{l.hidden ? <span className="muted">{t("letters.hidden")}</span> : l.subject}
            {(l.confidential || l.urgency !== "Normal") && <div className="small">
              {l.confidential && <ObjectStatus tone="negative">{t("letters.confidential")}</ObjectStatus>} {l.urgency !== "Normal" && <ObjectStatus tone="critical">{t(`letters.urgencies.${l.urgency}`)}</ObjectStatus>}
            </div>}</td>
          <td data-label={t("letters.with")}>{l.hidden ? "—" : recipientName(l.holder) ?? t("letters.office")}</td>
          <td data-label={t("letters.replyBy")}>{l.replyBy ? date(l.replyBy) : "—"}{l.isOverdue && <div className="small"><ObjectStatus tone="negative">{t("letters.overdue")}</ObjectStatus></div>}</td>
          <td data-label={t("fields.status")}><ObjectStatus tone={STATUS_TONE[l.status]}>{t(`letters.statuses.${l.status}`)}</ObjectStatus></td>
        </tr>
      ))}</tbody>
    </table>
  );
}

/** Earlier and later pages of a long register. */
export function Pager({ page, total, onPage }: { page: number; total: number; onPage: (page: number) => void }) {
  const { t } = useTranslation();
  const pages = Math.max(1, Math.ceil(total / PAGE));
  if (pages === 1) return null;
  return (
    <div className="inline-form">
      <button type="button" className="secondary" disabled={page <= 1} onClick={() => onPage(page - 1)}>{t("letters.newer")}</button>
      <span className="muted">{t("letters.page", { page, pages })}</span>
      <button type="button" className="secondary" disabled={page >= pages} onClick={() => onPage(page + 1)}>{t("letters.older")}</button>
    </div>
  );
}

/** The fields of a letter, to register one or correct it. */
export function LetterFields({ letter }: { letter?: Letter }) {
  const { t } = useTranslation();
  const star = <span className="required" aria-hidden>*</span>;
  return (
    <>
      <label>{t("letters.sender")}{star}<input name="senderName" required maxLength={200} defaultValue={letter?.senderName} placeholder={t("letters.senderHint")} autoFocus /></label>
      <label>{t("letters.subject")}{star}<input name="subject" required maxLength={300} defaultValue={letter?.subject} /></label>
      <label>{t("letters.senderReference")}<input name="senderReference" maxLength={80} defaultValue={letter?.senderReference ?? ""} /></label>
      <label>{t("letters.letterDate")}<DateField name="letterDate" max={todayIso()} defaultValue={letter?.letterDate ?? ""} /></label>
      <label>{t("letters.receivedOn")}{star}<DateField name="receivedOn" required max={todayIso()} defaultValue={letter?.receivedOn ?? todayIso()} /></label>
      <label>{t("letters.channel")}<select name="channel" defaultValue={letter?.channel ?? "Hand"}>{CHANNELS.map((c) => <option key={c} value={c}>{t(`letters.channels.${c}`)}</option>)}</select></label>
      <label>{t("letters.urgency")}<select name="urgency" defaultValue={letter?.urgency ?? "Normal"}>{URGENCIES.map((u) => <option key={u} value={u}>{t(`letters.urgencies.${u}`)}</option>)}</select></label>
      <label>{t("letters.replyBy")}<DateField name="replyBy" defaultValue={letter?.replyBy ?? ""} /></label>
      <label>{t("letters.enclosures")}<input name="enclosures" type="number" min={0} max={999} defaultValue={letter?.enclosures ?? 0} /></label>
      <label>{t("letters.notes")}<textarea name="notes" rows={2} maxLength={2000} defaultValue={letter?.notes ?? ""} /></label>
      <label className="check"><input name="confidential" type="checkbox" defaultChecked={letter?.confidential} /> {t("letters.confidentialHint")}</label>
    </>
  );
}

export function useChoices(enabled: boolean) {
  const { company } = useSession();
  return useQuery({ queryKey: ["letter-recipients", company?.id], queryFn: () => api<Choices>(`/api/letters/recipients?companyId=${company!.id}`), enabled: enabled && !!company });
}

/** Departments, then people. A department without a manager who can open letters is listed but cannot be chosen. */
export function RecipientOptions({ choices }: { choices?: Choices }) {
  const { t, i18n } = useTranslation();
  return (
    <>
      <optgroup label={t("nav.departments")}>
        {choices?.departments.map((d) => <option key={d.id} value={`d:${d.id}`} disabled={!d.canReceive}>
          {(i18n.language === "am" && d.nameAmharic) || d.name} · {d.canReceive ? d.managerName ?? d.code : t("letters.noManager")}</option>)}
      </optgroup>
      <optgroup label={t("letters.people")}>{choices?.people.map((p) => <option key={p.id} value={`u:${p.id}`}>{p.name}</option>)}</optgroup>
    </>
  );
}

/** Chooses several, in order: a list to add from, and what was chosen with a way to take it out. `name` also puts the choices in the form. */
export function Picker({ value, onChange, name, label, children }: { value: string[]; onChange: (value: string[]) => void; name?: string; label: (choice: string) => string; children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <>
      <select value="" onChange={(e) => { if (e.target.value && !value.includes(e.target.value)) onChange([...value, e.target.value]); }}>
        <option value="">{t("letters.add")}</option>{children}
      </select>
      {value.length > 0 && <ul className="picked">{value.map((v) => (
        <li key={v}>{name && <input type="hidden" name={name} value={v} />}{label(v)}
          <button type="button" aria-label={`${t("ui.remove")}: ${label(v)}`} onClick={() => onChange(value.filter((x) => x !== v))}>×</button></li>))}</ul>}
    </>
  );
}

/** The name behind a choice of the "send to" list. */
export function useChoiceName(choices?: Choices) {
  const { i18n } = useTranslation();
  return (choice: string) => {
    const [kind, id] = [choice.slice(0, 2), choice.slice(2)];
    if (kind === "u:") return choices?.people.find((p) => p.id === id)?.name ?? "…";
    const d = choices?.departments.find((x) => x.id === id);
    return (i18n.language === "am" && d?.nameAmharic) || d?.name || "…";
  };
}

/** Where a letter has been, step by step. */
export function Movements({ movements }: { movements: Movement[] }) {
  const { t, i18n } = useTranslation();
  const when = (iso: string) => new Date(iso).toLocaleString(i18n.language === "am" ? "am-ET" : "en-GB", { dateStyle: "medium", timeStyle: "short" });
  return (
    <table className="table responsive">
      <thead><tr><th>{t("history.when")}</th><th>{t("letters.step")}</th><th>{t("history.who")}</th><th>{t("letters.to")}</th><th>{t("letters.note")}</th></tr></thead>
      <tbody>{movements.map((m, i) => (
        <tr key={i}>
          <td data-label={t("history.when")} className="small">{when(m.at)}</td>
          <td data-label={t("letters.step")}>{t(`letters.kinds.${m.kind}`)}</td>
          <td data-label={t("history.who")}>{m.by}</td>
          <td data-label={t("letters.to")}>{recipientName(m.to) ?? "—"}</td>
          <td data-label={t("letters.note")}>{m.note ?? "—"}</td>
        </tr>))}</tbody>
    </table>
  );
}

/** Letters and memos the company writes: the register and the user's own. */
export function OutgoingTable({ rows }: { rows: OutgoingRow[] }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  return (
    <table className="table responsive">
      <thead><tr><th>{t("fields.number")}</th><th>{t("letters.date")}</th><th>{t("letters.to")}</th><th>{t("letters.subject")}</th><th>{t("letters.writtenBy")}</th><th>{t("fields.status")}</th></tr></thead>
      <tbody>{rows.map((l) => (
        <tr key={l.id}>
          <td data-label={t("fields.number")} >{l.hidden ? <span className="mono">{l.number ?? "—"}</span> : <Link to="/letters/outgoing/$id" params={{ id: l.id }} className={l.number ? "mono" : ""}>{l.number ?? t("letters.noNumber")}</Link>}
            <div className="muted small">{t(`letters.outKinds.${l.kind}`)}</div></td>
          <td data-label={t("letters.date")}>{l.letterDate ? date(l.letterDate) : "—"}</td>
          <td data-label={t("letters.to")}>{l.hidden ? "—" : addressee(l)}</td>
          <td data-label={t("letters.subject")}>{l.hidden ? <span className="muted">{t("letters.hidden")}</span> : l.subject}
            {(l.confidential || l.urgency !== "Normal") && <div className="small">
              {l.confidential && <ObjectStatus tone="negative">{t("letters.confidential")}</ObjectStatus>} {l.urgency !== "Normal" && <ObjectStatus tone="critical">{t(`letters.urgencies.${l.urgency}`)}</ObjectStatus>}
            </div>}</td>
          <td data-label={t("letters.writtenBy")}>{l.hidden ? "—" : l.writtenByName}{l.fromDepartmentName && <div className="muted small">{l.fromDepartmentName}</div>}</td>
          <td data-label={t("fields.status")}><ObjectStatus tone={OUTGOING_TONE[l.status]}>{t(`letters.outStatuses.${l.status}`)}</ObjectStatus>
            {l.waitingFor && <div className="muted small">{l.waitingFor}</div>}
            {l.status === "Dispatched" && l.kind === "Letter" && <div className="muted small">{l.deliveredOn ? t("letters.deliveredOn", { date: date(l.deliveredOn) }) : t("letters.notDelivered")}</div>}</td>
        </tr>
      ))}</tbody>
    </table>
  );
}
