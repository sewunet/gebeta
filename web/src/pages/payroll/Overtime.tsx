import { useEffect, useRef, useState } from "react";
import { documentSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, type OvertimeKind, type OvertimeLineDto, type OvertimeSheetDto } from "../../lib/types";
import { DynamicPage, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, statusTone, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

const KINDS: OvertimeKind[] = ["Day", "Night", "RestDay", "Holiday"];
const MULTIPLIER: Record<OvertimeKind, number> = { Day: 1.5, Night: 1.75, RestDay: 2, Holiday: 2.5 };
type Row = { employeeId: string; date: string; kind: OvertimeKind; hours: string; source: string };

/** Overtime sheets by payroll month. */
export function OvertimeList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [from, setFrom] = useState(`${todayIso().slice(0, 4)}-01-01`);
  const [to, setTo] = useState(`${todayIso().slice(0, 4)}-12-31`);
  const list = useQuery({ queryKey: ["overtime", company?.id, from, to], queryFn: () => api<OvertimeSheetDto[]>(`/api/payroll/overtime?companyId=${company!.id}&from=${from}&to=${to}`), enabled: !!company });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  return (
    <ListReport title={t("nav.overtime")} tableTitle={t("nav.overtime")} count={list.data?.length}
      filters={<FilterBar>
        <FilterField label={t("wo.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("wo.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>}
      toolbar={can(me, "payroll.overtime.create") && <button onClick={() => void navigate({ to: "/payroll/overtime/new" })}>{t("ot.new")}</button>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("ot.payrollMonth")}</th><th className="num">{t("ot.employees")}</th><th className="num">{t("ot.hours")}</th><th className="num">{t("cash.amount")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.data.map((s) => (
            <tr key={s.id} className="navigable" onClick={() => void navigate({ to: "/payroll/overtime/$id", params: { id: s.id } })}>
              <td data-label={t("fields.number")} className="mono strong-link"><Link to="/payroll/overtime/$id" params={{ id: s.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{s.number}</Link><AmendmentTag doc={s} /></td>
              <td data-label={t("ot.payrollMonth")}>{formatDate(s.payrollDate, me.calendar, am)}</td>
              <td data-label={t("ot.employees")} className="num">{new Set(s.lines.map((l) => l.employeeId)).size}</td>
              <td data-label={t("ot.hours")} className="num">{s.totalHours}</td>
              <td data-label={t("cash.amount")} className="num">{formatMoney(s.total)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(s.status)}>{t(`status.${s.status}`)}</ObjectStatus>
                {s.warnings.length > 0 && s.status === "Draft" && <> <ObjectStatus tone="critical">{t("ot.overLimits")}</ObjectStatus></>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("ot.none")}</div>}
    </ListReport>
  );
}

type Source = "JobCards" | "Attendance";
type Fill = { from?: string; to?: string; source?: Source };

/** The sheet editor: hours by employee, day and kind; filled from job cards or the time clock, or entered by hand. */
function OvertimeEditor({ amend, sheet, fill, onSaved, onCancel }: { amend?: boolean; sheet?: OvertimeSheetDto; fill?: Fill; onSaved: (s: OvertimeSheetDto) => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const { company, modules } = useSession();
  const employees = useEmployees();
  const [payrollDate, setPayrollDate] = useState(sheet?.payrollDate ?? todayIso());
  const [remark, setRemark] = useState(sheet?.remark ?? "");
  const [rows, setRows] = useState<Row[]>(sheet?.lines.map((l) => ({ employeeId: l.employeeId, date: l.date, kind: l.kind, hours: String(l.hours), source: l.source ?? "" })) ?? []);
  const [from, setFrom] = useState(fill?.from ?? `${todayIso().slice(0, 8)}01`);
  const [to, setTo] = useState(fill?.to ?? todayIso());
  const sources: Source[] = [...(modules.some((m) => m.id === "hr") ? ["Attendance" as const] : []), ...(modules.some((m) => m.id === "manufacturing") ? ["JobCards" as const] : [])];
  const [source, setSource] = useState<Source | undefined>(fill?.source && sources.includes(fill.source) ? fill.source : sources[0]);
  const suggest = useMutation({
    mutationFn: () => api<OvertimeLineDto[]>(`/api/payroll/overtime/suggest?companyId=${company!.id}&from=${from}&to=${to}&source=${source}${sheet ? `&exceptSheetId=${sheet.id}` : ""}`),
    onSuccess: (lines) => setRows((rs) => [
      ...rs.filter((r) => !lines.some((l) => l.employeeId === r.employeeId && l.date === r.date && l.kind === r.kind)),
      ...lines.map((l) => ({ employeeId: l.employeeId, date: l.date, kind: l.kind, hours: String(l.hours), source: l.source ?? "" })),
    ]),
  });
  const save = useMutation({
    mutationFn: () => {
      const body = { companyId: company!.id, payrollDate, remark: remark || null,
        lines: rows.filter((r) => r.employeeId && Number(r.hours) > 0).map((r) => ({ employeeId: r.employeeId, date: r.date, kind: r.kind, hours: Number(r.hours), source: r.source || null })) };
      // Editing changes the draft; amending makes a new sheet with the next number that shows which cancelled one it replaces.
      return sheet && !amend ? put<OvertimeSheetDto>(`/api/payroll/overtime/${sheet.id}`, body)
        : post<OvertimeSheetDto>("/api/payroll/overtime", sheet ? { ...body, amendedFromId: sheet.id } : body);
    },
    onSuccess: onSaved,
  });
  const setRow = (i: number, patch: Partial<Row>) => setRows((rs) => rs.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  // Opened from the time clock with a period: fill once, straight away.
  const filled = useRef(false);
  useEffect(() => {
    if (!filled.current && fill?.from && fill.to && source && company) {
      filled.current = true;
      suggest.mutate();
    }
  }, [fill, source, company, suggest]);

  return (
    <>
      <section className="object-section">
        <h2>{t("ui.general")}</h2>
        <div className="form-columns">
          <label>{t("ot.payrollMonth")}<DateField value={payrollDate} onChange={(e) => setPayrollDate(e.target.value)} required /></label>
          <label>{t("acc.remark")}<input value={remark} onChange={(e) => setRemark(e.target.value)} maxLength={500} /></label>
        </div>
        <p className="muted small">{t("ot.payrollHint")}</p>
      </section>
      {source && (
        <section className="object-section">
          <h2>{t("ot.fromRecorded")}</h2>
          <div className="inline-form">
            {sources.length > 1 && (
              <label>{t("ot.source")} <select value={source} onChange={(e) => { setSource(e.target.value as Source); suggest.reset(); }}>
                {sources.map((s) => <option key={s} value={s}>{t(`ot.sources.${s}`)}</option>)}</select></label>
            )}
            <label>{t("wo.from")} <DateField value={from} onChange={(e) => setFrom(e.target.value)} /></label>
            <label>{t("wo.to")} <DateField value={to} onChange={(e) => setTo(e.target.value)} /></label>
            <button type="button" className="secondary" onClick={() => suggest.mutate()} disabled={suggest.isPending}>{t(`ot.suggestFrom.${source}`)}</button>
          </div>
          <p className="muted small">{t(source === "Attendance" ? "ot.suggestHintClock" : "ot.suggestHint")} {t("ot.notTwice")}</p>
          {suggest.isError && <MessageStrip tone="negative">{suggest.error.message}</MessageStrip>}
          {suggest.data && suggest.data.length === 0 && <MessageStrip tone="information">{t(source === "Attendance" ? "ot.nothingFoundClock" : "ot.nothingFound")}</MessageStrip>}
          {suggest.data && suggest.data.length > 0 && <MessageStrip tone="positive">{t("ot.filled", { count: suggest.data.length })}</MessageStrip>}
        </section>
      )}
      <section className="object-section">
        <h2>{t("ui.lines")}</h2>
        <table className="table edit-table">
          <thead><tr><th>{t("nav.employees")}</th><th>{t("attendance.date")}</th><th>{t("fields.type")}</th><th className="num">{t("ot.hours")}</th><th>{t("ot.source")}</th><th /></tr></thead>
          <tbody>{rows.map((r, i) => (
            <tr key={i}>
              <td><SearchSelect value={r.employeeId} onChange={(e) => setRow(i, { employeeId: e.target.value })} aria-label={t("nav.employees")}>
                <option value="">—</option>{employees.data?.map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect></td>
              <td><DateField value={r.date} onChange={(e) => setRow(i, { date: e.target.value })} aria-label={t("attendance.date")} /></td>
              <td><select value={r.kind} onChange={(e) => setRow(i, { kind: e.target.value as OvertimeKind })} aria-label={t("fields.type")}>
                {KINDS.map((k) => <option key={k} value={k}>{t(`ot.kind.${k}`)} × {MULTIPLIER[k]}</option>)}</select></td>
              <td><input className="num" type="number" min={0.25} max={24} step={0.25} value={r.hours} onChange={(e) => setRow(i, { hours: e.target.value })} aria-label={t("ot.hours")} /></td>
              <td className="muted small">{r.source}</td>
              <td><button type="button" className="secondary" onClick={() => setRows((rs) => rs.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
            </tr>
          ))}</tbody>
          <tfoot><tr><td colSpan={6}><button type="button" className="secondary"
            onClick={() => setRows((rs) => [...rs, { employeeId: "", date: todayIso(), kind: "Day", hours: "", source: "" }])}>{t("ui.add")}</button></td></tr></tfoot>
        </table>
        <p className="muted small">{t("ot.ratesHint")}</p>
      </section>
      <div className="form-actions">
        {save.isError && <span className="error">{save.error.message}</span>}
        <button type="button" onClick={() => save.mutate()} disabled={save.isPending || rows.length === 0}>{t("inv.saveDraft")}</button>
        <button type="button" className="secondary" onClick={onCancel}>{t("common.cancel")}</button>
      </div>
    </>
  );
}

export function OvertimeCreate() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const fill = useSearch({ from: "/payroll/overtime/new" });
  return (
    <DynamicPage title={t("ot.new")} breadcrumb={<Link to="/payroll/overtime">{t("nav.overtime")}</Link>}>
      <OvertimeEditor fill={fill} onCancel={() => void navigate({ to: "/payroll/overtime" })}
        onSaved={(s) => { void queryClient.invalidateQueries({ queryKey: ["overtime"] }); void navigate({ to: "/payroll/overtime/$id", params: { id: s.id } }); }} />
    </DynamicPage>
  );
}

/** One sheet: hours and amounts per employee, the legal-limit warnings, and submit (paid with the month's slips) or cancel. */
export function OvertimeDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/payroll/overtime/$id" });
  const [editing, setEditing] = useState<"edit" | "amend" | null>(null);
  const navigate = useNavigate();
  const sheet = useQuery({ queryKey: ["overtime-one", id], queryFn: () => api<OvertimeSheetDto>(`/api/payroll/overtime/${id}`) });
  const done = (s: OvertimeSheetDto) => { queryClient.setQueryData(["overtime-one", id], s); void queryClient.invalidateQueries({ queryKey: ["overtime"] }); setEditing(null); };
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<OvertimeSheetDto>(`/api/payroll/overtime/${id}/${action}`), onSuccess: done });
  if (sheet.isPending) return <PageLoading />;
  if (sheet.isError) return <MessageStrip tone="negative">{sheet.error.message}</MessageStrip>;
  const s = sheet.data;
  const am = i18n.language === "am";
  const date = (d: string) => formatDate(d, me.calendar, am);
  if (editing) {
    return (
      <DynamicPage title={t(`lifecycle.${editing}Title`, { number: s.number ?? "" })} breadcrumb={<Link to="/payroll/overtime">{t("nav.overtime")}</Link>}>
        <FormModeNote mode={editing} number={s.number} status={s.status} />
        <OvertimeEditor sheet={s} amend={editing === "amend"} onCancel={() => setEditing(null)}
          onSaved={editing === "amend" ? (made) => { void queryClient.invalidateQueries({ queryKey: ["overtime"] }); setEditing(null); void navigate({ to: "/payroll/overtime/$id", params: { id: made.id } }); } : done} />
      </DynamicPage>
    );
  }

  const perEmployee = Object.values(s.lines.reduce<Record<string, { name: string; number: string; hours: number; amount: number }>>((acc, l) => {
    const e = acc[l.employeeId] ?? (acc[l.employeeId] = { name: l.employeeName, number: l.employeeNumber, hours: 0, amount: 0 });
    e.hours += l.hours; e.amount += l.amount;
    return acc;
  }, {}));

  return (
    <ObjectPage
      steps={documentSteps(t, s.status)}
      breadcrumb={<Link to="/payroll/overtime">{t("nav.overtime")}</Link>}
      title={s.number ?? t("status.Draft")}
      subtitle={<>{t("ot.payrollMonth")}: {date(s.payrollDate)}{s.remark && <> · {s.remark}</>}</>}
      status={<ObjectStatus tone={statusTone(s.status)}>{t(`status.${s.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("cash.amount"), value: formatMoney(s.total) },
        { label: t("ot.hours"), value: String(s.totalHours) },
        { label: t("ot.employees"), value: String(perEmployee.length) },
      ]}
      actions={<>
        <LifecycleActions doc={s} canWrite={can(me, "payroll.overtime.create") || can(me, "payroll.overtime.edit")} open={setEditing} deletePath={`/api/payroll/overtime/${s.id}`}
          onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["overtime"] }); void navigate({ to: "/payroll/overtime" }); }} />
        {s.status === "Draft" && can(me, "payroll.overtime.submit") && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
        <More>{s.status === "Submitted" && can(me, "payroll.overtime.cancel") && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.sheet")}</button>}</More>
      </>}
      messages={<>
        <AmendmentNotes doc={s} link={(to, number) => <Link to="/payroll/overtime/$id" params={{ id: to }}>{number}</Link>} />
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        {s.warnings.length > 0 && (
          <MessageStrip tone="critical">
            {t("ot.limitsIntro")}{" "}
            {s.warnings.map((w) => t(w.weekly ? "ot.weekOver" : "ot.dayOver", { name: w.employeeName, date: date(w.date), hours: w.hours })).join("; ")}.
          </MessageStrip>
        )}
        {s.additionalSalaryId && <MessageStrip tone="information">{t("ot.paidBy")} <Link to="/payroll/additional-salary/$id" params={{ id: s.additionalSalaryId }}>{s.additionalSalaryNumber}</Link></MessageStrip>}
      </>}
      sections={[
        { id: "employees", title: t("ot.perEmployee"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("nav.employees")}</th><th className="num">{t("ot.hours")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
            <tbody>{perEmployee.map((e) => (
              <tr key={e.number}><td>{e.name} <span className="muted mono">{e.number}</span></td><td className="num">{e.hours}</td><td className="num">{formatMoney(e.amount)}</td></tr>
            ))}</tbody>
          </table>
        ) },
        { id: "lines", title: t("ui.lines"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("nav.employees")}</th><th>{t("attendance.date")}</th><th>{t("fields.type")}</th><th className="num">{t("ot.hours")}</th><th className="num">{t("ot.rate")}</th>
              <th className="num">{t("cash.amount")}</th><th>{t("ot.source")}</th></tr></thead>
            <tbody>{s.lines.map((l, i) => (
              <tr key={i}>
                <td data-label={t("nav.employees")}>{l.employeeName}</td>
                <td data-label={t("attendance.date")}>{date(l.date)}</td>
                <td data-label={t("fields.type")}>{t(`ot.kind.${l.kind}`)} × {l.multiplier}</td>
                <td data-label={t("ot.hours")} className="num">{l.hours}</td>
                <td data-label={t("ot.rate")} className="num">{formatMoney(l.hourlyRate)}</td>
                <td data-label={t("cash.amount")} className="num">{formatMoney(l.amount)}</td>
                <td data-label={t("ot.source")} className="muted small">{l.source}</td>
              </tr>
            ))}</tbody>
          </table>
        ) },
        ...historySection(t, me, id, "OvertimeSheet"),
      ]}
    />
  );
}
