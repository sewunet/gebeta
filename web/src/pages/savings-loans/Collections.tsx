import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { DateField } from "../../app/DateField";
import { api, del, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type CollectionsDto, type EmployeeDto, type LoanFollowUpDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { CLASS_TONE, fieldsOf, invalidateMicrofinance, useBranches } from "./shared";

export const FOLLOW_UP_KINDS = ["Call", "Visit", "Sms", "Guarantor", "Employer", "DemandLetter", "Other"] as const;
export const FOLLOW_UP_OUTCOMES = ["Reached", "NotReached", "PromisedToPay", "Refused", "Disputed"] as const;
const REASON_TONE: Record<string, Tone> = {
  Broken: "negative", PromiseDue: "critical", NextDue: "critical", NoFollowUp: "negative", Promised: "information", Planned: "neutral", FollowedUp: "neutral",
};
export const PROMISE_TONE: Record<string, Tone> = { Pending: "information", Kept: "positive", Broken: "negative" };

/** The collections worklist: late loans and promises to pay, what to follow up today first. */
export function CollectionsWorklist() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [branchId, setBranchId] = useState("");
  const [officerId, setOfficerId] = useState("");
  const [dueOnly, setDueOnly] = useState(true);
  const [recording, setRecording] = useState<{ loanId: string; number: string } | null>(null);
  const branches = useBranches();
  const officers = useQuery({ queryKey: ["employees", company?.id], queryFn: () => api<EmployeeDto[]>(`/api/core/employees?companyId=${company!.id}`),
    enabled: !!company && can(me, "core.employees.read") });
  const list = useQuery({
    queryKey: ["mf-collections", company?.id, branchId, officerId],
    queryFn: () => api<CollectionsDto>(`/api/microfinance/collections?companyId=${company!.id}${branchId ? `&branchId=${branchId}` : ""}${officerId ? `&loanOfficerId=${officerId}` : ""}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, am) : "—");
  const c = list.data;
  const rows = (c?.rows ?? []).filter((r) => !dueOnly || r.due);
  const mayRecord = can(me, "microfinance.collections.record");

  return (
    <>
      <ListReport
        title={t("nav.collections")}
        filters={
          <FilterBar>
            <FilterField label={t("mf.branch")}>
              <select value={branchId} onChange={(e) => setBranchId(e.target.value)}>
                <option value="">{t("ui.all")}</option>{branches.data?.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
              </select>
            </FilterField>
            {officers.data && <FilterField label={t("mf.loanOfficer")}>
              <select value={officerId} onChange={(e) => setOfficerId(e.target.value)}>
                <option value="">{t("ui.all")}</option>{officers.data.map((e) => <option key={e.id} value={e.id}>{e.fullName}</option>)}
              </select>
            </FilterField>}
            <FilterField label={t("mf.show")}>
              <select value={dueOnly ? "due" : "all"} onChange={(e) => setDueOnly(e.target.value === "due")}>
                <option value="due">{t("mf.dueToday")}</option><option value="all">{t("mf.allFollowUps")}</option>
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={<>
          {list.isError && <MessageStrip tone="negative">{list.error.message}</MessageStrip>}
          {c && c.loans > 0 && <MessageStrip tone={c.due ? "critical" : "information"}>{t("mf.collectionsTotals", { loans: c.loans, due: c.due, overdue: formatMoney(c.overdue),
            broken: c.brokenPromises, promises: c.promisesDue, none: c.notFollowedUp, kept: c.promisesKept })}</MessageStrip>}
        </>}
        tableTitle={t("nav.collections")}
        count={rows.length}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("mf.followUpReason")}</th><th>{t("mf.member")}</th><th className="num">{t("mf.overdue")}</th><th>{t("mf.lastFollowUp")}</th>
              <th>{t("mf.promiseAndNext")}</th><th /></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.loanId} className="navigable" onClick={() => void navigate({ to: "/savings-loans/loans/$id", params: { id: r.loanId } })}>
                <td data-label={t("mf.followUpReason")}><ObjectStatus tone={REASON_TONE[r.reason] ?? "neutral"}>{t(`mf.reasons.${r.reason}`)}</ObjectStatus></td>
                <td data-label={t("mf.member")} className="strong" style={{ minWidth: 220 }}>{r.memberName}
                  <div className="muted small"><span className="mono">{r.number}</span> · {r.phone ? <a href={`tel:${r.phone}`} onClick={(e) => e.stopPropagation()}>{r.phone}</a> : "—"}</div>
                  <div className="muted small">{r.branchName}{r.loanOfficerName ? ` · ${r.loanOfficerName}` : ""}</div></td>
                <td data-label={t("mf.overdue")} className="num"><span className="strong">{formatMoney(r.status === "WrittenOff" ? r.outstanding : r.overdue)}</span>
                  <div className="muted small">{r.status === "WrittenOff" ? t("mf.loanStatus.WrittenOff") : t("mf.daysLate", { count: r.daysInArrears })}</div>
                  {r.classification && r.daysInArrears > 0 && <ObjectStatus tone={CLASS_TONE[r.classification as keyof typeof CLASS_TONE]}>{t(`mf.classes.${r.classification}`)}</ObjectStatus>}</td>
                <td data-label={t("mf.lastFollowUp")}>{r.lastFollowUpOn ? <>{date(r.lastFollowUpOn)}<div className="muted small">{t(`mf.followUpKinds.${r.lastKind}`)} ·{" "}
                  {t(`mf.followUpOutcomes.${r.lastOutcome}`)}</div></> : <span className="muted">{t("mf.never")}</span>}</td>
                <td data-label={t("mf.promiseAndNext")}>{r.promisedAmount != null && <div>{formatMoney(r.promisedAmount)} · {date(r.promisedOn)}{" "}
                  <ObjectStatus tone={PROMISE_TONE[r.promiseStatus ?? "Pending"]}>{t(`mf.promiseStatus.${r.promiseStatus}`)}</ObjectStatus></div>}
                  {r.nextActionOn && <div className="muted small">{t("mf.nextOn", { date: date(r.nextActionOn) })}</div>}
                  {r.promisedAmount == null && !r.nextActionOn && "—"}</td>
                <td>{mayRecord && <button className="secondary small" onClick={(e) => { e.stopPropagation(); setRecording({ loanId: r.loanId, number: r.number }); }}>
                  {t("mf.recordFollowUp")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t(dueOnly ? "mf.nothingToFollowUp" : "mf.noLateLoans")}</div>}
      </ListReport>
      {recording && <FollowUpDialog loanId={recording.loanId} title={`${t("mf.recordFollowUp")} · ${recording.number}`} onClose={() => setRecording(null)} />}
    </>
  );
}

/** Records a follow-up on a loan, or corrects one. */
export function FollowUpDialog({ loanId, followUp, title, onClose }: { loanId: string; followUp?: LoanFollowUpDto; title: string; onClose: () => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [outcome, setOutcome] = useState<string>(followUp?.outcome ?? "Reached");
  const save = useMutation({
    mutationFn: (body: object) => (followUp ? put<LoanFollowUpDto>(`/api/microfinance/follow-ups/${followUp.id}`, body)
      : post<LoanFollowUpDto>(`/api/microfinance/loans/${loanId}/follow-ups`, body)),
    onSuccess: () => { invalidateMicrofinance(queryClient); onClose(); },
  });
  const promised = outcome === "PromisedToPay";
  return (
    <Dialog open title={title} onClose={onClose} footer={<>
      {save.isError && <span className="error">{save.error.message}</span>}
      <button type="submit" form="follow-up-form" disabled={save.isPending}>{t("common.save")}</button>
      <button className="secondary" onClick={onClose}>{t("common.cancel")}</button>
    </>}>
      <form id="follow-up-form" className="form-columns" onSubmit={(e) => {
        e.preventDefault();
        const f = fieldsOf(e.currentTarget);
        save.mutate({ date: f.date, kind: f.kind, outcome: f.outcome, contact: f.contact ?? null, notes: f.notes ?? null,
          promisedAmount: promised && f.promisedAmount ? Number(f.promisedAmount) : null, promisedOn: promised ? f.promisedOn ?? null : null, nextActionOn: f.nextActionOn ?? null });
      }}>
        <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={followUp?.date ?? todayIso()} /></label>
        <label>{t("mf.followUpKind")}<select name="kind" defaultValue={followUp?.kind ?? "Call"} autoFocus>
          {FOLLOW_UP_KINDS.map((k) => <option key={k} value={k}>{t(`mf.followUpKinds.${k}`)}</option>)}</select></label>
        <label>{t("mf.followUpOutcome")}<select name="outcome" value={outcome} onChange={(e) => setOutcome(e.target.value)}>
          {FOLLOW_UP_OUTCOMES.map((k) => <option key={k} value={k}>{t(`mf.followUpOutcomes.${k}`)}</option>)}</select></label>
        <label>{t("mf.contact")}<input name="contact" maxLength={140} defaultValue={followUp?.contact ?? ""} placeholder={t("mf.contactHint")} /></label>
        {promised && <>
          <label>{t("mf.promisedAmount")}<span className="required" aria-hidden>*</span><input type="number" name="promisedAmount" step="0.01" min="0.01" required
            defaultValue={followUp?.promisedAmount ?? ""} /></label>
          <label>{t("mf.promisedOn")}<span className="required" aria-hidden>*</span><DateField name="promisedOn" required defaultValue={followUp?.promisedOn ?? ""} /></label>
        </>}
        <label>{t("mf.nextActionOn")}<DateField name="nextActionOn" defaultValue={followUp?.nextActionOn ?? ""} /></label>
        <label className="wide">{t("mf.followUpNotes")}{(outcome === "Refused" || outcome === "Disputed") && <span className="required" aria-hidden>*</span>}
          <textarea name="notes" rows={3} maxLength={1000} required={outcome === "Refused" || outcome === "Disputed"} defaultValue={followUp?.notes ?? ""}
            placeholder={t("mf.followUpNotesHint")} /></label>
      </form>
      <p className="muted small">{t("mf.followUpHint")}</p>
    </Dialog>
  );
}

/** A loan's follow-ups, newest first, with each promise as the repayments show it. */
export function FollowUpLog({ loanId, number }: { loanId: string; number: string }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<LoanFollowUpDto | null>(null);
  const log = useQuery({ queryKey: ["mf-follow-ups", loanId], queryFn: () => api<LoanFollowUpDto[]>(`/api/microfinance/loans/${loanId}/follow-ups`) });
  const remove = useMutation({ mutationFn: (id: string) => del(`/api/microfinance/follow-ups/${id}`), onSuccess: () => invalidateMicrofinance(queryClient) });
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, i18n.language === "am") : "—");
  const mayRecord = can(me, "microfinance.collections.record");
  if (log.isError) return <MessageStrip tone="negative">{log.error.message}</MessageStrip>;
  const rows = log.data ?? [];
  return (
    <>
      {remove.isError && <MessageStrip tone="negative">{remove.error.message}</MessageStrip>}
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.date")}</th><th>{t("mf.followUpKind")}</th><th>{t("mf.followUpOutcome")}</th><th>{t("mf.promise")}</th><th>{t("mf.nextActionOn")}</th>
            <th>{t("mf.followUpNotes")}</th></tr></thead>
          <tbody>{rows.map((f) => (
            <tr key={f.id}>
              <td data-label={t("fleet.date")}>{date(f.date)}<div className="muted small">{t("mf.daysLate", { count: f.daysLateThen })} · {formatMoney(f.overdueThen)}</div></td>
              <td data-label={t("mf.followUpKind")}>{t(`mf.followUpKinds.${f.kind}`)}{f.contact && <div className="muted small">{f.contact}</div>}</td>
              <td data-label={t("mf.followUpOutcome")}>{t(`mf.followUpOutcomes.${f.outcome}`)}</td>
              <td data-label={t("mf.promise")}>{f.promisedAmount != null ? <>{formatMoney(f.promisedAmount)} · {date(f.promisedOn)}
                <div><ObjectStatus tone={PROMISE_TONE[f.promiseStatus ?? "Pending"]}>{t(`mf.promiseStatus.${f.promiseStatus}`)}</ObjectStatus>
                  {f.promiseStatus !== "Kept" && f.paidTowardsPromise > 0 && <span className="muted small"> {t("mf.paidSoFar", { amount: formatMoney(f.paidTowardsPromise) })}</span>}</div></> : "—"}</td>
              <td data-label={t("mf.nextActionOn")}>{date(f.nextActionOn)}</td>
              <td data-label={t("mf.followUpNotes")} style={{ minWidth: 200 }}>{f.notes ?? "—"}<div className="muted small">{f.recordedBy}</div>
                {mayRecord && <div className="row-actions">
                  <button className="secondary small" onClick={() => setEditing(f)}>{t("ui.edit")}</button>{" "}
                  <button className="secondary small" data-confirm={t("mf.confirmDeleteFollowUp")} onClick={() => remove.mutate(f.id)} disabled={remove.isPending}>
                    {t("mf.deleteFollowUp")}</button>
                </div>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{log.isPending ? t("common.loading") : t("mf.noFollowUps")}</div>}
      {editing && <FollowUpDialog loanId={loanId} followUp={editing} title={`${t("ui.edit")} · ${number}`} onClose={() => setEditing(null)} />}
    </>
  );
}
