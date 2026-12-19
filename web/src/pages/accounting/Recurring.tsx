import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { readSchedule, scheduleLabel, ScheduleFields } from "../../app/recurring";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { recordPath } from "../../app/recordPages";
import { rightsOn, type RecurringDocumentDto, type RecurringRunDto } from "../../lib/types";
import { Dialog, EditFooter, Fields, ListReport, MessageStrip, ObjectPage, ObjectStatus } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { DateField } from "../../app/DateField";

const kindKey = (kind: string) => `recurring.kind.${kind}`;

/** Recurring journals and invoices: what is due now (made as drafts in one click) and every template. */
export function RecurringList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const am = i18n.language === "am";
  const [asOf, setAsOf] = useState(todayIso());
  const [picked, setPicked] = useState<Set<string> | null>(null);
  const list = useQuery({
    queryKey: ["recurring", company?.id, asOf],
    queryFn: () => api<RecurringDocumentDto[]>(`/api/accounting/recurring?companyId=${company!.id}&asOf=${asOf}`),
    enabled: !!company,
  });
  const run = useMutation({
    mutationFn: (ids: string[]) => post<RecurringRunDto>("/api/accounting/recurring/generate", { companyId: company!.id, asOf, templateIds: ids }),
    onSuccess: () => {
      setPicked(null);
      for (const key of ["recurring", "invoices", "journals"]) void queryClient.invalidateQueries({ queryKey: [key] });
    },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const all = list.data ?? [];
  const due = all.filter((r) => r.dueDates.length > 0);
  const chosen = picked ?? new Set(due.map((r) => r.id)); // all due ones unless the user has chosen
  const toggle = (id: string) => setPicked(() => { const n = new Set(chosen); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  const may = rightsOn(me, "accounting.recurring");
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, am) : "—");

  return (
    <ListReport
      title={t("nav.recurring")}
      tableTitle={t("recurring.all")}
      count={all.length}
      filters={<label className="inline">{t("recurring.dueBy")} <DateField value={asOf} onChange={(e) => { setAsOf(e.target.value); setPicked(null); }} /></label>}
      messages={<>
        {run.isError && <MessageStrip tone="negative">{run.error.message}</MessageStrip>}
        {run.data && run.data.created.length > 0 && (
          <MessageStrip tone="positive" onClose={() => run.reset()}>
            {t("recurring.made", { count: run.data.created.length })}{" "}
            {run.data.created.map((c, i) => <span key={c.documentId}>{i > 0 && ", "}<Link to={recordPath(c.kind === "Journal" ? "JournalEntry" : "Invoice", c.documentId)!}>{c.number}</Link></span>)}
          </MessageStrip>
        )}
        {run.data?.failed.map((f) => <MessageStrip key={`${f.templateId}${f.date}`} tone="negative">{f.name} ({date(f.date)}): {f.message}</MessageStrip>)}
        {due.length > 0 && (
          <section className="table-card">
            <div className="table-toolbar">
              <h2>{t("recurring.dueNow")}</h2>
              {may.edit && <button onClick={() => run.mutate([...chosen])} disabled={run.isPending || chosen.size === 0}>{t("recurring.makeDrafts")}</button>}
            </div>
            <table className="table responsive">
              <thead><tr>{may.edit && <th />}<th>{t("fields.name")}</th><th>{t("fields.type")}</th><th>{t("recurring.dates")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
              <tbody>{due.map((r) => (
                <tr key={r.id}>
                  {may.edit && <td><input type="checkbox" aria-label={r.name} checked={chosen.has(r.id)} onChange={() => toggle(r.id)} /></td>}
                  <td data-label={t("fields.name")}><Link className="strong-link" to="/accounting/recurring/$id" params={{ id: r.id }}>{r.name}</Link>{r.partyName && <span className="muted"> · {r.partyName}</span>}</td>
                  <td data-label={t("fields.type")}>{t(kindKey(r.kind))}</td>
                  <td data-label={t("recurring.dates")}>{r.dueDates.map(date).join(", ")}</td>
                  <td data-label={t("cash.amount")} className="num">{formatMoney(r.amount)}</td>
                </tr>
              ))}</tbody>
            </table>
            <p className="muted small">{t("recurring.draftHint")}</p>
          </section>
        )}
      </>}
    >
      {all.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.name")}</th><th>{t("fields.type")}</th><th>{t("recurring.scheduleLabel")}</th><th>{t("recurring.next")}</th><th>{t("recurring.last")}</th><th className="num">{t("cash.amount")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{all.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/accounting/recurring/$id", params: { id: r.id } })}>
              <td data-label={t("fields.name")}><Link to="/accounting/recurring/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="strong-link">{r.name}</span>{r.partyName && <span className="muted"> · {r.partyName}</span>}</Link></td>
              <td data-label={t("fields.type")}>{t(kindKey(r.kind))}</td>
              <td data-label={t("recurring.scheduleLabel")}>{scheduleLabel(t, r)}</td>
              <td data-label={t("recurring.next")}>{date(r.nextDate)}</td>
              <td data-label={t("recurring.last")} className="mono">{r.lastNumber ?? "—"}</td>
              <td data-label={t("cash.amount")} className="num">{formatMoney(r.amount)}</td>
              <td data-label={t("fields.status")}><RecurringStatus r={r} /></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("recurring.none")}</div>}
    </ListReport>
  );
}

function RecurringStatus({ r }: { r: RecurringDocumentDto }) {
  const { t } = useTranslation();
  if (!r.nextDate) return <ObjectStatus tone="neutral">{t("recurring.ended")}</ObjectStatus>;
  return r.isActive ? <ObjectStatus tone="positive">{t("recurring.active")}</ObjectStatus> : <ObjectStatus tone="critical">{t("recurring.paused")}</ObjectStatus>;
}

/** One recurring template: its schedule (editable), what it makes, and pause, resume or delete. */
export function RecurringDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/accounting/recurring/$id" });
  const am = i18n.language === "am";
  const [editing, setEditing] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const template = useQuery({ queryKey: ["recurring-one", id], queryFn: () => api<RecurringDocumentDto>(`/api/accounting/recurring/${id}`) });
  const done = (r: RecurringDocumentDto) => { queryClient.setQueryData(["recurring-one", id], r); void queryClient.invalidateQueries({ queryKey: ["recurring"] }); };
  const act = useMutation({ mutationFn: (action: "pause" | "resume") => post<RecurringDocumentDto>(`/api/accounting/recurring/${id}/${action}`), onSuccess: done });
  const save = useMutation({
    mutationFn: (body: object) => put<RecurringDocumentDto>(`/api/accounting/recurring/${id}`, body),
    onSuccess: (r) => { done(r); setEditing(false); },
  });
  const remove = useMutation({
    mutationFn: () => api<RecurringDocumentDto>(`/api/accounting/recurring/${id}`, { method: "DELETE" }),
    onSuccess: () => { void queryClient.invalidateQueries({ queryKey: ["recurring"] }); void navigate({ to: "/accounting/recurring" }); },
  });
  if (template.isPending) return <p className="muted">{t("common.loading")}</p>;
  if (template.isError) return <MessageStrip tone="negative">{template.error.message}</MessageStrip>;
  const r = template.data;
  const may = rightsOn(me, "accounting.recurring");
  const date = (iso?: string | null) => (iso ? formatDate(iso, me.calendar, am) : "—");
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    save.mutate({ companyId: r.companyId, kind: r.kind, partyId: r.partyId, customerWithholds: r.customerWithholds, journalLines: r.journalLines, invoiceLines: r.invoiceLines,
      ...readSchedule(e.currentTarget) });
  };

  return (
    <>
    <Dialog open={confirmDelete} title={t("recurring.delete")} onClose={() => setConfirmDelete(false)}
      footer={<><button className="danger" onClick={() => remove.mutate()} disabled={remove.isPending}>{t("recurring.delete")}</button>
        <button className="secondary" onClick={() => setConfirmDelete(false)}>{t("common.cancel")}</button></>}>
      <p>{t("recurring.deleteHint")}</p>
      {remove.isError && <MessageStrip tone="negative">{remove.error.message}</MessageStrip>}
    </Dialog>
    <ObjectPage
      breadcrumb={<Link to="/accounting/recurring">{t("nav.recurring")}</Link>}
      title={r.name}
      subtitle={<>{t(kindKey(r.kind))}{r.partyName && <> · {r.partyName}</>}</>}
      status={<RecurringStatus r={r} />}
      kpis={[
        { label: t("cash.amount"), value: formatMoney(r.amount) },
        { label: t("recurring.next"), value: date(r.nextDate) },
        { label: t("recurring.made", { count: r.generatedCount }), value: String(r.generatedCount) },
      ]}
      actions={(may.edit || may.delete) && !editing && <>
        {may.edit && <button onClick={() => setEditing(true)}>{t("ui.edit")}</button>}
        {may.edit && r.nextDate && (r.isActive
          ? <button className="secondary" onClick={() => act.mutate("pause")} disabled={act.isPending}>{t("recurring.pause")}</button>
          : <button className="secondary" onClick={() => act.mutate("resume")} disabled={act.isPending}>{t("recurring.resume")}</button>)}
        {may.delete && <button className="secondary" onClick={() => setConfirmDelete(true)}>{t("recurring.delete")}</button>}
      </>}
      footer={editing && <EditFooter form="recurring-edit" saving={save.isPending} error={save.error?.message} onCancel={() => setEditing(false)}
        saveLabel={t("common.save")} cancelLabel={t("common.cancel")} />}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        {r.dueDates.length > 0 && <MessageStrip tone="critical">{t("recurring.dueHere", { dates: r.dueDates.map(date).join(", ") })}</MessageStrip>}
      </>}
      sections={[
        { id: "schedule", title: t("recurring.scheduleLabel"), content: editing ? (
          <form id="recurring-edit" className="form-columns" onSubmit={onSave}>
            <ScheduleFields kind={r.kind} value={{ ...r, endDate: r.endDate ?? null, remark: r.remark ?? null }} />
          </form>
        ) : (
          <Fields items={[
            { label: t("recurring.scheduleLabel"), value: scheduleLabel(t, r) },
            { label: t("recurring.start"), value: date(r.startDate) },
            { label: t("recurring.end"), value: date(r.endDate) },
            { label: t("recurring.dueDays"), value: String(r.dueDays), hidden: r.kind === "Journal" },
            { label: t("inv.customerWithholds"), value: t("ui.yes"), hidden: !r.customerWithholds },
            { label: t("acc.remark"), value: r.remark, hidden: r.kind !== "Journal" },
            { label: t("recurring.last"), value: r.lastNumber ? `${r.lastNumber} · ${date(r.lastDate)}` : "—" },
          ]} />
        ) },
        { id: "lines", title: t("ui.lines"), content: r.kind === "Journal" ? (
          <table className="table">
            <thead><tr><th>{t("acc.code")}</th><th>{t("cash.description")}</th><th className="num">{t("acc.debit")}</th><th className="num">{t("acc.credit")}</th></tr></thead>
            <tbody>{r.journalLines.map((l, i) => (
              <tr key={i}><td className="mono">{l.accountCode}</td><td>{l.description}</td><td className="num">{l.debit ? formatMoney(l.debit) : ""}</td><td className="num">{l.credit ? formatMoney(l.credit) : ""}</td></tr>
            ))}</tbody>
          </table>
        ) : (
          <table className="table">
            <thead><tr><th>{t("cash.description")}</th><th>{t("acc.code")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
            <tbody>{r.invoiceLines.map((l, i) => (
              <tr key={i}><td>{l.description}</td><td className="mono">{l.accountCode}</td><td className="num">{l.quantity}</td><td className="num">{formatMoney(l.rate)}</td><td className="num">{formatMoney(l.quantity * l.rate)}</td></tr>
            ))}</tbody>
          </table>
        ) },
        ...historySection(t, me, id, "RecurringDocument"),
      ]}
    />
    </>
  );
}
