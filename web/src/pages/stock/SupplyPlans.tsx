import { useMemo, useState, type FormEvent } from "react";
import { documentSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useItems } from "../../lib/queries";
import { can, type SupplyPlanDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, statusTone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

type Row = { itemId: string; qty: string; rate: string };
const blank = (): Row => ({ itemId: "", qty: "", rate: "" });
const qty = (n: number) => n.toLocaleString("en-US", { maximumFractionDigits: 3 });

/** Annual supply plans: what each department expects to need over the fiscal year, measured against its approved material requests. */
export function SupplyPlans() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const items = useItems();
  const [year, setYear] = useState("");
  // A new plan, a draft being edited (it keeps its number), or a cancelled one amended: the revised plan, under a new number that shows what it replaces.
  const [form, setForm] = useState<{ mode: "new" | "edit" | "amend"; source?: SupplyPlanDto } | null>(null);
  const creating = !!form;
  const setCreating = (open: boolean) => { if (!open) setForm(null); };
  const [rows, setRows] = useState<Row[]>([blank()]);
  const [openId, setOpenId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const list = useQuery({ queryKey: ["supply-plans", company?.id], enabled: !!company,
    queryFn: () => api<SupplyPlanDto[]>(`/api/stock/supply-plans?companyId=${company!.id}`) });
  const plan = list.data?.find((p) => p.id === openId);
  const years = useMemo(() => [...new Set((list.data ?? []).map((p) => p.fiscalYear))], [list.data]);
  const shown = useMemo(() => (list.data ?? []).filter((p) => !year || p.fiscalYear === year), [list.data, year]);
  const departments = useMemo(() => [...new Set((list.data ?? []).map((p) => p.department))].sort(), [list.data]);
  const done = (p: SupplyPlanDto, message: string) => { setNotice(message); setOpenId(p.id); void queryClient.invalidateQueries({ queryKey: ["supply-plans"] }); };
  const startForm = (mode: "new" | "edit" | "amend", source?: SupplyPlanDto) => {
    create.reset();
    setRows(source ? source.lines.map((l) => ({ itemId: l.itemId, qty: String(l.qty), rate: String(l.estimatedRate) })) : [blank()]);
    setOpenId(null);
    setForm({ mode, source });
  };
  const create = useMutation({ mutationFn: (body: object) => (form?.mode === "edit" && form.source ? put<SupplyPlanDto>(`/api/stock/supply-plans/${form.source.id}`, body)
    : post<SupplyPlanDto>("/api/stock/supply-plans", form?.mode === "amend" && form.source ? { ...body, amendedFromId: form.source.id } : body)),
    onSuccess: (p) => { setCreating(false); done(p, t("supplyPlan.created", { number: p.number, department: p.department, year: p.fiscalYear })); } });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<SupplyPlanDto>(`/api/stock/supply-plans/${openId}/${action}`),
    onSuccess: (p) => done(p, `${p.number}: ${t(`supplyPlan.status.${p.status}`)}`) });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const nextYear = new Date(Date.now() + 365 * 86_400_000).toISOString().slice(0, 10);
  const change = (i: number, patch: Partial<Row>) => setRows((rs) => rs.map((r, j) => (j === i ? { ...r, ...patch } : r)));

  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, date: f.get("date"), inYear: f.get("inYear"), department: f.get("department"), remark: f.get("remark") || null,
      lines: rows.filter((r) => r.itemId).map((r) => ({ itemId: r.itemId, qty: Number(r.qty), estimatedRate: Number(r.rate || 0) })),
    });
  };

  return (
    <>
      <ListReport
        title={t("nav.supplyPlans")}
        filters={<FilterBar><FilterField label={t("supplyPlan.year")}>
          <select value={year} onChange={(e) => setYear(e.target.value)}><option value="">{t("ui.all")}</option>
            {years.map((y) => <option key={y} value={y}>{y}</option>)}</select>
        </FilterField></FilterBar>}
        messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        tableTitle={t("nav.supplyPlans")}
        count={shown.length}
        toolbar={can(me, "stock.requests.create") && <button onClick={() => startForm("new")}>{t("supplyPlan.new")}</button>}
      >
        {shown.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("supplyPlan.year")}</th><th>{t("mr.department")}</th><th className="num">{t("nav.items")}</th>
              <th className="num">{t("supplyPlan.estimated")}</th><th>{t("supplyPlan.overPlan")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{shown.map((p) => {
              const over = p.lines.filter((l) => l.overPlan).length + p.unplanned.length;
              return (
                <tr key={p.id} className="navigable" tabIndex={0} onClick={() => setOpenId(p.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(p.id); }}>
                  <td data-label={t("fields.number")} className="mono">{p.number}</td>
                  <td data-label={t("supplyPlan.year")}>{p.fiscalYear}</td>
                  <td data-label={t("mr.department")}>{p.department}</td>
                  <td data-label={t("nav.items")} className="num">{p.lines.length}</td>
                  <td data-label={t("supplyPlan.estimated")} className="num nowrap">{formatMoney(p.estimatedTotal)}</td>
                  <td data-label={t("supplyPlan.overPlan")}>{over && p.status !== "Cancelled" ? <ObjectStatus tone="critical">{t("supplyPlan.overCount", { count: over })}</ObjectStatus> : "—"}</td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(p.status)}>{t(`supplyPlan.status.${p.status}`)}</ObjectStatus></td>
                </tr>
              );
            })}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("supplyPlan.none")}</div>}
      </ListReport>

      <Dialog open={creating} wide title={form?.source ? t(`lifecycle.${form.mode}Title`, { number: form.source.number ?? "" }) : t("supplyPlan.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="plan-new" disabled={create.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="plan-new" className="dialog-form" onSubmit={onCreate} key={form?.source ? `${form.mode}-${form.source.id}` : "new"}>
          {form?.source ? <FormModeNote mode={form.mode} number={form.source.number} status={form.source.status} /> : <p className="muted small">{t("supplyPlan.hint")}</p>}
          <label>{t("mr.department")}<span className="required" aria-hidden>*</span>
            <input name="department" required maxLength={140} list="plan-departments" placeholder={t("mr.departmentHint")} defaultValue={form?.source?.department ?? ""} /></label>
          <datalist id="plan-departments">{departments.map((d) => <option key={d} value={d} />)}</datalist>
          {form?.source ? <><input type="hidden" name="inYear" value={form.source.yearStart} />
            <label>{t("supplyPlan.year")}<input value={form.source.fiscalYear} readOnly /></label></>
            : <label>{t("supplyPlan.year")}<select name="inYear" defaultValue={nextYear}>
              <option value={todayIso()}>{t("supplyPlan.thisYear")}</option><option value={nextYear}>{t("supplyPlan.nextYear")}</option></select></label>}
          <label>{t("supplyPlan.preparedOn")}<DateField name="date" defaultValue={form?.source?.date ?? todayIso()} required /></label>
          <label>{t("acc.remark")}<input name="remark" maxLength={300} defaultValue={form?.source?.remark ?? ""} /></label>
          <table className="table edit-table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("supplyPlan.annualQty")}</th><th className="num">{t("supplyPlan.rate")}</th><th className="num">{t("supplyPlan.estimated")}</th><th /></tr></thead>
            <tbody>{rows.map((r, i) => (
              <tr key={i}>
                <td><SearchSelect aria-label={t("nav.items")} value={r.itemId} onChange={(e) => change(i, { itemId: e.target.value })}>
                  <option value="">—</option>{items.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}</SearchSelect></td>
                <td><input aria-label={t("supplyPlan.annualQty")} className="num" type="number" min="0.001" step="0.001" value={r.qty} required={!!r.itemId}
                  onChange={(e) => change(i, { qty: e.target.value })} /></td>
                <td><input aria-label={t("supplyPlan.rate")} className="num" type="number" min="0" step="0.01" value={r.rate} onChange={(e) => change(i, { rate: e.target.value })} /></td>
                <td className="num nowrap">{formatMoney(Number(r.qty || 0) * Number(r.rate || 0))}</td>
                <td>{rows.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => setRows((rs) => rs.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={3}>{t("common.total")}</td>
              <td className="num nowrap">{formatMoney(rows.reduce((a, r) => a + Number(r.qty || 0) * Number(r.rate || 0), 0))}</td><td /></tr></tfoot>
          </table>
          <div><button type="button" className="secondary" onClick={() => setRows((rs) => [...rs, blank()])}>{t("acc.addLine")}</button></div>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={plan ? documentSteps(t, plan.status) : undefined} open={!!plan} wide title={plan ? `${plan.number} · ${plan.department} · ${plan.fiscalYear}` : ""} onClose={() => setOpenId(null)}
        footer={plan && <>
          {plan.status === "Draft" && can(me, "stock.requests.approve") &&
            <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("supplyPlan.approve")}</button>}
          <LifecycleActions doc={plan} canWrite={can(me, "stock.requests.create")} open={(mode) => startForm(mode, plan)}
            deletePath={`/api/stock/supply-plans/${plan.id}`} onDeleted={() => { setOpenId(null); void queryClient.invalidateQueries({ queryKey: ["supply-plans"] }); }} />
          {plan.status === "Submitted" && can(me, "stock.requests.approve") &&
            <button data-confirm={t("supplyPlan.confirmCancel", { number: plan.number })} className="danger" disabled={act.isPending}
              onClick={() => act.mutate("cancel")}>{t("supplyPlan.cancel")}</button>}
          <button className="secondary" onClick={() => setOpenId(null)}>{t("common.close")}</button>
        </>}>
        {plan && <>
          <AmendmentNotes doc={plan} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <Fields items={[
            { label: t("fields.status"), value: <ObjectStatus tone={statusTone(plan.status)}>{t(`supplyPlan.status.${plan.status}`)}</ObjectStatus> },
            { label: t("supplyPlan.year"), value: `${plan.fiscalYear} (${date(plan.yearStart)} – ${date(plan.yearEnd)})` },
            { label: t("supplyPlan.preparedOn"), value: `${date(plan.date)}${plan.createdBy ? ` · ${plan.createdBy}` : ""}` },
            { label: t("supplyPlan.estimated"), value: formatMoney(plan.estimatedTotal) },
            { label: t("acc.remark"), value: plan.remark, hidden: !plan.remark },
          ]} />
          <p className="muted small">{t("supplyPlan.measured")}</p>
          <table className="table responsive">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("supplyPlan.annualQty")}</th><th className="num">{t("supplyPlan.estimated")}</th>
              <th className="num">{t("supplyPlan.requested")}</th><th className="num">{t("supplyPlan.remaining")}</th></tr></thead>
            <tbody>{plan.lines.map((l) => (
              <tr key={l.itemId}>
                <td data-label={t("nav.items")}><span className="mono">{l.itemCode}</span> · {l.itemName}</td>
                <td data-label={t("supplyPlan.annualQty")} className="num nowrap">{qty(l.qty)} {l.uom}</td>
                <td data-label={t("supplyPlan.estimated")} className="num nowrap">{formatMoney(l.estimatedAmount)}</td>
                <td data-label={t("supplyPlan.requested")} className="num nowrap">{qty(l.requestedQty)}
                  {l.overPlan && <> <ObjectStatus tone="critical">{t("supplyPlan.overBy", { qty: qty(l.requestedQty - l.qty) })}</ObjectStatus></>}</td>
                <td data-label={t("supplyPlan.remaining")} className="num nowrap">{qty(l.remainingQty)}</td>
              </tr>
            ))}</tbody>
          </table>
          {plan.unplanned.length > 0 && <>
            <h3 className="step-title">{t("supplyPlan.unplanned")}</h3>
            <table className="table responsive">
              <thead><tr><th>{t("nav.items")}</th><th className="num">{t("supplyPlan.requested")}</th><th>{t("nav.materialRequests")}</th></tr></thead>
              <tbody>{plan.unplanned.map((u) => (
                <tr key={u.itemId}>
                  <td data-label={t("nav.items")}><span className="mono">{u.itemCode}</span> · {u.itemName}</td>
                  <td data-label={t("supplyPlan.requested")} className="num nowrap">{qty(u.requestedQty)} {u.uom}</td>
                  <td data-label={t("nav.materialRequests")} className="mono">{u.requests.join(", ")}</td>
                </tr>
              ))}</tbody>
            </table>
          </>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>
    </>
  );
}
