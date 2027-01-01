import { useState, type FormEvent } from "react";
import { documentSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type PieceRateDto, type PieceworkSheetDto, type PieceworkSuggestionDto } from "../../lib/types";
import { Dialog, DynamicPage, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, statusTone, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

type Row = { employeeId: string; date: string; operation: string; quantity: string; source: string };

const usePieceRates = (companyId?: string) =>
  useQuery({ queryKey: ["piece-rates", companyId], queryFn: () => api<PieceRateDto[]>(`/api/payroll/piece-rates?companyId=${companyId}`), enabled: !!companyId });

/** Piece rates: birr per unit of an operation, matched by the operation's name on job cards. */
export function PieceRates() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<PieceRateDto | "new" | null>(null);
  const rates = usePieceRates(company?.id);
  const current = editing && editing !== "new" ? editing : null;
  const save = useMutation({
    mutationFn: (body: object) => (current ? put<PieceRateDto>(`/api/payroll/piece-rates/${current.id}`, body) : post<PieceRateDto>("/api/payroll/piece-rates", body)),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["piece-rates"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const may = rightsOn(me, "payroll.piecework");
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ companyId: company.id, operation: f.get("operation"), uom: f.get("uom"), rate: Number(f.get("rate")), isActive: current ? f.get("isActive") === "on" : true });
  };
  return (
    <ListReport title={t("nav.pieceRates")} tableTitle={t("nav.pieceRates")} count={rates.data?.length}
      toolbar={may.create && <button onClick={() => setEditing("new")}>{t("pw.newRate")}</button>}>
      {rates.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("pw.operation")}</th><th>{t("pw.uom")}</th><th className="num">{t("pw.rate")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rates.data.map((r) => (
            <tr key={r.id} className={may.edit ? "navigable" : undefined} onClick={() => may.edit && setEditing(r)}>
              <td data-label={t("pw.operation")} className="strong-link">{r.operation}</td>
              <td data-label={t("pw.uom")}>{r.uom}</td>
              <td data-label={t("pw.rate")} className="num">{formatMoney(r.rate)}</td>
              <td data-label={t("fields.status")}>{r.isActive ? <ObjectStatus tone="positive">{t("recurring.active")}</ObjectStatus> : <ObjectStatus tone="neutral">{t("recurring.paused")}</ObjectStatus>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{rates.isPending ? t("common.loading") : t("pw.noRates")}</div>}
      <Dialog open={!!editing} title={current?.operation ?? t("pw.newRate")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="rate-form" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        <form id="rate-form" className="dialog-form" onSubmit={onSave} key={current?.id ?? "new"}>
          <label>{t("pw.operation")}<span className="required" aria-hidden>*</span><input name="operation" required maxLength={140} defaultValue={current?.operation ?? ""} placeholder={t("pw.operationHint")} /></label>
          <label>{t("pw.uom")}<span className="required" aria-hidden>*</span><input name="uom" required maxLength={20} defaultValue={current?.uom ?? "pcs"} /></label>
          <label>{t("pw.rate")}<span className="required" aria-hidden>*</span><input name="rate" type="number" min={0.0001} step="any" required defaultValue={current?.rate ?? ""} /></label>
          {current && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current.isActive} /> {t("recurring.active")}</label>}
          <p className="muted small" style={{ gridColumn: "1 / -1" }}>{t("pw.rateHint")}</p>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}

/** Piece-work sheets by payroll month. */
export function PieceworkList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [from, setFrom] = useState(`${todayIso().slice(0, 4)}-01-01`);
  const [to, setTo] = useState(`${todayIso().slice(0, 4)}-12-31`);
  const list = useQuery({ queryKey: ["piecework", company?.id, from, to], queryFn: () => api<PieceworkSheetDto[]>(`/api/payroll/piecework?companyId=${company!.id}&from=${from}&to=${to}`), enabled: !!company });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  return (
    <ListReport title={t("nav.piecework")} tableTitle={t("nav.piecework")} count={list.data?.length}
      filters={<FilterBar>
        <FilterField label={t("wo.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("wo.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>}
      toolbar={<>
        <Link to="/payroll/piece-rates" className="button secondary">{t("nav.pieceRates")}</Link>
        {can(me, "payroll.piecework.create") && <button onClick={() => void navigate({ to: "/payroll/piecework/new" })}>{t("pw.new")}</button>}
      </>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("ot.payrollMonth")}</th><th className="num">{t("ot.employees")}</th><th className="num">{t("cash.amount")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.data.map((s) => (
            <tr key={s.id} className="navigable" onClick={() => void navigate({ to: "/payroll/piecework/$id", params: { id: s.id } })}>
              <td data-label={t("fields.number")} className="mono strong-link"><Link to="/payroll/piecework/$id" params={{ id: s.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{s.number}</Link><AmendmentTag doc={s} /></td>
              <td data-label={t("ot.payrollMonth")}>{formatDate(s.payrollDate, me.calendar, am)}</td>
              <td data-label={t("ot.employees")} className="num">{new Set(s.lines.map((l) => l.employeeId)).size}</td>
              <td data-label={t("cash.amount")} className="num">{formatMoney(s.total)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(s.status)}>{t(`status.${s.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("pw.none")}</div>}
    </ListReport>
  );
}

/** The sheet editor: units by employee, day and operation; filled from job cards or entered by hand. */
function PieceworkEditor({ amend, sheet, onSaved, onCancel }: { amend?: boolean; sheet?: PieceworkSheetDto; onSaved: (s: PieceworkSheetDto) => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const { company, modules } = useSession();
  const employees = useEmployees();
  const rates = usePieceRates(company?.id);
  const [payrollDate, setPayrollDate] = useState(sheet?.payrollDate ?? todayIso());
  const [remark, setRemark] = useState(sheet?.remark ?? "");
  const [rows, setRows] = useState<Row[]>(sheet?.lines.map((l) => ({ employeeId: l.employeeId, date: l.date, operation: l.operation, quantity: String(l.quantity), source: l.source ?? "" })) ?? []);
  const [from, setFrom] = useState(`${todayIso().slice(0, 8)}01`);
  const [to, setTo] = useState(todayIso());
  const same = (a: { employeeId: string; date: string; operation: string }, b: typeof a) =>
    a.employeeId === b.employeeId && a.date === b.date && a.operation.toLowerCase() === b.operation.toLowerCase();
  const suggest = useMutation({
    mutationFn: () => api<PieceworkSuggestionDto>(`/api/payroll/piecework/suggest?companyId=${company!.id}&from=${from}&to=${to}`),
    onSuccess: (s) => setRows((rs) => [
      ...rs.filter((r) => !s.lines.some((l) => same(l, r))),
      ...s.lines.map((l) => ({ employeeId: l.employeeId, date: l.date, operation: l.operation, quantity: String(l.quantity), source: l.source ?? "" })),
    ]),
  });
  const save = useMutation({
    mutationFn: () => {
      const body = { companyId: company!.id, payrollDate, remark: remark || null,
        lines: rows.filter((r) => r.employeeId && r.operation && Number(r.quantity) > 0)
          .map((r) => ({ employeeId: r.employeeId, date: r.date, operation: r.operation, quantity: Number(r.quantity), source: r.source || null })) };
      // Editing changes the draft; amending makes a new sheet with the next number that shows which cancelled one it replaces.
      return sheet && !amend ? put<PieceworkSheetDto>(`/api/payroll/piecework/${sheet.id}`, body)
        : post<PieceworkSheetDto>("/api/payroll/piecework", sheet ? { ...body, amendedFromId: sheet.id } : body);
    },
    onSuccess: onSaved,
  });
  const setRow = (i: number, patch: Partial<Row>) => setRows((rs) => rs.map((r, j) => (j === i ? { ...r, ...patch } : r)));
  const active = (rates.data ?? []).filter((r) => r.isActive);
  const rateOf = (operation: string) => active.find((r) => r.operation.toLowerCase() === operation.toLowerCase());
  const total = rows.reduce((sum, r) => sum + (rateOf(r.operation)?.rate ?? 0) * (Number(r.quantity) || 0), 0);

  return (
    <>
      <section className="object-section">
        <h2>{t("ui.general")}</h2>
        <div className="form-columns">
          <label>{t("ot.payrollMonth")}<DateField value={payrollDate} onChange={(e) => setPayrollDate(e.target.value)} required /></label>
          <label>{t("acc.remark")}<input value={remark} onChange={(e) => setRemark(e.target.value)} maxLength={500} /></label>
        </div>
        <p className="muted small">{t("pw.payrollHint")}</p>
      </section>
      {modules.some((m) => m.id === "manufacturing") && (
        <section className="object-section">
          <h2>{t("pw.fromJobCards")}</h2>
          <div className="inline-form">
            <label>{t("wo.from")} <DateField value={from} onChange={(e) => setFrom(e.target.value)} /></label>
            <label>{t("wo.to")} <DateField value={to} onChange={(e) => setTo(e.target.value)} /></label>
            <button type="button" className="secondary" onClick={() => suggest.mutate()} disabled={suggest.isPending}>{t("ot.suggest")}</button>
          </div>
          <p className="muted small">{t("pw.suggestHint")}</p>
          {suggest.isError && <MessageStrip tone="negative">{suggest.error.message}</MessageStrip>}
          {suggest.data && suggest.data.lines.length === 0 && suggest.data.alreadyPaid === 0 && <MessageStrip tone="information">{t("pw.nothingFound")}</MessageStrip>}
          {suggest.data && suggest.data.alreadyPaid > 0 && <MessageStrip tone="information">{t("pw.alreadyPaid", { count: suggest.data.alreadyPaid })}</MessageStrip>}
          {suggest.data && suggest.data.unrated.length > 0 && (
            <MessageStrip tone="critical">{t("pw.unrated")} {suggest.data.unrated.map((u) => `${u.operation} (${u.quantity})`).join(", ")}.{" "}
              <Link to="/payroll/piece-rates">{t("nav.pieceRates")}</Link></MessageStrip>
          )}
        </section>
      )}
      <section className="object-section">
        <h2>{t("ui.lines")}</h2>
        <table className="table edit-table">
          <thead><tr><th>{t("nav.employees")}</th><th>{t("attendance.date")}</th><th>{t("pw.operation")}</th><th className="num">{t("pw.quantity")}</th><th className="num">{t("cash.amount")}</th><th>{t("ot.source")}</th><th /></tr></thead>
          <tbody>{rows.map((r, i) => {
            const rate = rateOf(r.operation);
            return (
              <tr key={i}>
                <td><SearchSelect value={r.employeeId} onChange={(e) => setRow(i, { employeeId: e.target.value })} aria-label={t("nav.employees")}>
                  <option value="">—</option>{employees.data?.map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect></td>
                <td><DateField value={r.date} onChange={(e) => setRow(i, { date: e.target.value })} aria-label={t("attendance.date")} /></td>
                <td><select value={rate?.operation ?? r.operation} onChange={(e) => setRow(i, { operation: e.target.value })} aria-label={t("pw.operation")}>
                  <option value="">—</option>
                  {!rate && r.operation && <option value={r.operation}>{r.operation} ({t("pw.noRate")})</option>}
                  {active.map((o) => <option key={o.id} value={o.operation}>{o.operation} · {formatMoney(o.rate)}/{o.uom}</option>)}</select></td>
                <td><input className="num" type="number" min={0} step="any" value={r.quantity} onChange={(e) => setRow(i, { quantity: e.target.value })} aria-label={t("pw.quantity")} /></td>
                <td className="num">{rate ? formatMoney(rate.rate * (Number(r.quantity) || 0)) : "—"}</td>
                <td className="muted small">{r.source}</td>
                <td><button type="button" className="secondary" onClick={() => setRows((rs) => rs.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
              </tr>
            );
          })}</tbody>
          <tfoot><tr>
            <td colSpan={4}><button type="button" className="secondary"
              onClick={() => setRows((rs) => [...rs, { employeeId: "", date: todayIso(), operation: active[0]?.operation ?? "", quantity: "", source: "" }])}>{t("ui.add")}</button></td>
            <td className="num">{formatMoney(total)}</td><td colSpan={2} />
          </tr></tfoot>
        </table>
      </section>
      <div className="form-actions">
        {save.isError && <span className="error">{save.error.message}</span>}
        <button type="button" onClick={() => save.mutate()} disabled={save.isPending || rows.length === 0}>{t("inv.saveDraft")}</button>
        <button type="button" className="secondary" onClick={onCancel}>{t("common.cancel")}</button>
      </div>
    </>
  );
}

export function PieceworkCreate() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  return (
    <DynamicPage title={t("pw.new")} breadcrumb={<Link to="/payroll/piecework">{t("nav.piecework")}</Link>}>
      <PieceworkEditor onCancel={() => void navigate({ to: "/payroll/piecework" })}
        onSaved={(s) => { void queryClient.invalidateQueries({ queryKey: ["piecework"] }); void navigate({ to: "/payroll/piecework/$id", params: { id: s.id } }); }} />
    </DynamicPage>
  );
}

/** One sheet: units and amounts per employee, and submit (paid with the month's slips) or cancel. */
export function PieceworkDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/payroll/piecework/$id" });
  const [editing, setEditing] = useState<"edit" | "amend" | null>(null);
  const navigate = useNavigate();
  const sheet = useQuery({ queryKey: ["piecework-one", id], queryFn: () => api<PieceworkSheetDto>(`/api/payroll/piecework/${id}`) });
  const done = (s: PieceworkSheetDto) => { queryClient.setQueryData(["piecework-one", id], s); void queryClient.invalidateQueries({ queryKey: ["piecework"] }); setEditing(null); };
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<PieceworkSheetDto>(`/api/payroll/piecework/${id}/${action}`), onSuccess: done });
  if (sheet.isPending) return <PageLoading />;
  if (sheet.isError) return <MessageStrip tone="negative">{sheet.error.message}</MessageStrip>;
  const s = sheet.data;
  const am = i18n.language === "am";
  const date = (d: string) => formatDate(d, me.calendar, am);
  if (editing) {
    return (
      <DynamicPage title={t(`lifecycle.${editing}Title`, { number: s.number ?? "" })} breadcrumb={<Link to="/payroll/piecework">{t("nav.piecework")}</Link>}>
        <FormModeNote mode={editing} number={s.number} status={s.status} />
        <PieceworkEditor sheet={s} amend={editing === "amend"} onCancel={() => setEditing(null)}
          onSaved={editing === "amend" ? (made) => { void queryClient.invalidateQueries({ queryKey: ["piecework"] }); setEditing(null); void navigate({ to: "/payroll/piecework/$id", params: { id: made.id } }); } : done} />
      </DynamicPage>
    );
  }

  const perEmployee = Object.values(s.lines.reduce<Record<string, { name: string; number: string; units: Record<string, number>; amount: number }>>((acc, l) => {
    const e = acc[l.employeeId] ?? (acc[l.employeeId] = { name: l.employeeName, number: l.employeeNumber, units: {}, amount: 0 });
    const key = `${l.uom} ${l.operation}`;
    e.units[key] = (e.units[key] ?? 0) + l.quantity;
    e.amount += l.amount;
    return acc;
  }, {}));

  return (
    <ObjectPage
      steps={documentSteps(t, s.status)}
      breadcrumb={<Link to="/payroll/piecework">{t("nav.piecework")}</Link>}
      title={s.number ?? t("status.Draft")}
      subtitle={<>{t("ot.payrollMonth")}: {date(s.payrollDate)}{s.remark && <> · {s.remark}</>}</>}
      status={<ObjectStatus tone={statusTone(s.status)}>{t(`status.${s.status}`)}</ObjectStatus>}
      kpis={[{ label: t("cash.amount"), value: formatMoney(s.total) }, { label: t("ot.employees"), value: String(perEmployee.length) }]}
      actions={<>
        <LifecycleActions doc={s} canWrite={can(me, "payroll.piecework.create") || can(me, "payroll.piecework.edit")} open={setEditing} deletePath={`/api/payroll/piecework/${s.id}`}
          onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["piecework"] }); void navigate({ to: "/payroll/piecework" }); }} />
        {s.status === "Draft" && can(me, "payroll.piecework.submit") && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
        <More>{s.status === "Submitted" && can(me, "payroll.piecework.cancel") && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.sheet")}</button>}</More>
      </>}
      messages={<>
        <AmendmentNotes doc={s} link={(to, number) => <Link to="/payroll/piecework/$id" params={{ id: to }}>{number}</Link>} />
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        {s.additionalSalaryId && <MessageStrip tone="information">{t("ot.paidBy")} <Link to="/payroll/additional-salary/$id" params={{ id: s.additionalSalaryId }}>{s.additionalSalaryNumber}</Link></MessageStrip>}
      </>}
      sections={[
        { id: "employees", title: t("ot.perEmployee"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("nav.employees")}</th><th>{t("pw.units")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
            <tbody>{perEmployee.map((e) => (
              <tr key={e.number}><td>{e.name} <span className="muted mono">{e.number}</span></td>
                <td>{Object.entries(e.units).map(([k, q]) => `${q} ${k}`).join(", ")}</td><td className="num">{formatMoney(e.amount)}</td></tr>
            ))}</tbody>
          </table>
        ) },
        { id: "lines", title: t("ui.lines"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("nav.employees")}</th><th>{t("attendance.date")}</th><th>{t("pw.operation")}</th><th className="num">{t("pw.quantity")}</th><th className="num">{t("pw.rate")}</th>
              <th className="num">{t("cash.amount")}</th><th>{t("ot.source")}</th></tr></thead>
            <tbody>{s.lines.map((l, i) => (
              <tr key={i}>
                <td data-label={t("nav.employees")}>{l.employeeName}</td>
                <td data-label={t("attendance.date")}>{date(l.date)}</td>
                <td data-label={t("pw.operation")}>{l.operation}</td>
                <td data-label={t("pw.quantity")} className="num">{l.quantity} {l.uom}</td>
                <td data-label={t("pw.rate")} className="num">{formatMoney(l.rate)}</td>
                <td data-label={t("cash.amount")} className="num">{formatMoney(l.amount)}</td>
                <td data-label={t("ot.source")} className="muted small">{l.source}</td>
              </tr>
            ))}</tbody>
          </table>
        ) },
        ...historySection(t, me, id, "PieceworkSheet"),
      ]}
    />
  );
}
