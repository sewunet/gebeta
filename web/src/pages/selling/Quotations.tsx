import { useMemo, useState, type FormEvent } from "react";
import { stateSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Qty, UnitChoice } from "../../app/Units";
import { rateFor, rest, sizeOf, tidy, written } from "../../lib/units";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useItems, useParties, useWarehouses } from "../../lib/queries";
import { can, rightsOn, type AvailabilityDto, type MarginPolicyDto, type SalesGuaranteeDto, type SalesQuotationDto } from "../../lib/types";
import { usePriceLookup } from "../../lib/prices";
import { currentMonth, monthRange } from "../payroll/month";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";

const TONE: Record<string, Tone> = { Draft: "critical", Sent: "information", Expired: "negative", Accepted: "positive", Lost: "negative", Cancelled: "neutral" };
const APPROVAL_TONE: Record<string, Tone> = { Pending: "critical", Approved: "positive", Rejected: "negative" };
type Line = { itemId: string; unit: string; qty: string; rate: string; discount: string; warehouseId: string; auto?: string };
const emptyLine = (): Line => ({ itemId: "", unit: "", qty: "", rate: "", discount: "", warehouseId: "" });
const addDays = (iso: string, days: number) => new Date(Date.parse(iso) + days * 86_400_000).toISOString().slice(0, 10);
const pct = (n: number | null | undefined) => (n == null ? "—" : `${n.toFixed(2)}%`);

/** Margin on the net selling price, as the server works it out; null without a cost or a price. */
const marginOf = (l: Line, cost: number | null | undefined) => {
  const net = Number(l.rate || 0) * (1 - Number(l.discount || 0) / 100);
  return cost == null || net <= 0 ? null : ((net - cost) / net) * 100;
};

/**
 * Quotations and tender bids: priced against live stock with cost and margin from Stock (read-only), blocked under the product line's minimum
 * margin until a manager approves, a tender bid submitted only before closing and with its bid bond; accepted into sales orders, or lost.
 */
export function Quotations({ initialId = null }: { initialId?: string | null } = {}) {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const parties = useParties();
  const items = useItems();
  const warehouses = useWarehouses();
  const month = monthRange(currentMonth());
  const [from, setFrom] = useState(month.start);
  const [to, setTo] = useState(month.end);
  const [state, setState] = useState("");
  // new; edit (a draft revised, the same number); amend (a cancelled one quoted again under a new number, which shows what it replaces).
  const [form, setForm] = useState<"new" | "edit" | "amend" | null>(null);
  const [prospect, setProspect] = useState(false);
  const [tender, setTender] = useState(false);
  const [lines, setLines] = useState<Line[]>([emptyLine()]);
  const [customerId, setCustomerId] = useState("");
  const lookup = usePriceLookup(customerId);
  const [openId, setOpenId] = useState<string | null>(initialId);
  const [dialog, setDialog] = useState<"accept" | "lost" | "approve" | "reject" | "bond" | null>(null);
  const may = rightsOn(me, "selling.quotations");
  const approver = can(me, "selling.margins.approve");
  const customers = (parties.data ?? []).filter((p) => p.type !== "Supplier");
  const list = useQuery({ queryKey: ["quotations", company?.id, from, to], queryFn: () => api<SalesQuotationDto[]>(`/api/selling/quotations?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && from <= to });
  const detail = useQuery({ queryKey: ["quotation", openId], queryFn: () => api<SalesQuotationDto>(`/api/selling/quotations/${openId}`), enabled: !!openId });
  const policy = useQuery({ queryKey: ["margin-policy", company?.id], queryFn: () => api<MarginPolicyDto>(`/api/selling/margin-policy?companyId=${company!.id}`), enabled: !!company });
  const itemIds = [...new Set(lines.map((l) => l.itemId).filter(Boolean))].sort().join(",");
  const stock = useQuery({ queryKey: ["availability", company?.id, itemIds], queryFn: () => api<AvailabilityDto[]>(`/api/selling/availability?companyId=${company!.id}&itemIds=${itemIds}`),
    enabled: !!company && !!form && itemIds.length > 0 });
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ["quotations"] }); void queryClient.invalidateQueries({ queryKey: ["quotation"] }); };
  const save = useMutation({
    mutationFn: (body: object) => (form === "edit" ? put<SalesQuotationDto>(`/api/selling/quotations/${openId}`, body) : post<SalesQuotationDto>("/api/selling/quotations", body)),
    // An amendment opens on its own number once saved; the cancelled one keeps showing who replaced it.
    onSuccess: (q) => { setForm(null); setOpenId(q.id); refresh(); },
  });
  const act = useMutation({ mutationFn: ({ path, body }: { path: string; body?: object }) => post<SalesQuotationDto>(`/api/selling/quotations/${openId}/${path}`, body),
    onSuccess: () => { setDialog(null); refresh(); } });
  const bond = useMutation({ mutationFn: (body: object) => post<SalesGuaranteeDto>("/api/selling/guarantees", body), onSuccess: () => { setDialog(null); refresh(); } });
  const rows = useMemo(() => (list.data ?? []).filter((q) => !state || q.state === state), [list.data, state]);
  const q = openId ? detail.data ?? list.data?.find((x) => x.id === openId) ?? null : null;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const itemOf = (id: string) => items.data?.find((x) => x.id === id);
  const size = (l: Line) => sizeOf(itemOf(l.itemId), l.unit);
  /** What one of the line's unit stands at in stock. */
  const costOf = (l: Line) => { const c = itemRow(l.itemId)?.unitCost; return c == null ? c : c * size(l); };
  const itemRow = (id: string) => stock.data?.find((a) => a.itemId === id && !a.warehouseId);
  const storeRow = (l: Line) => (l.warehouseId ? stock.data?.find((a) => a.itemId === l.itemId && a.warehouseId === l.warehouseId) : itemRow(l.itemId));
  const net = lines.reduce((a, l) => a + Number(l.qty || 0) * Number(l.rate || 0) * (1 - Number(l.discount || 0) / 100), 0);
  const costed = lines.filter((l) => l.itemId && itemRow(l.itemId)?.unitCost != null);
  const costTotal = costed.reduce((a, l) => a + Number(l.qty || 0) * costOf(l)!, 0);
  const costedNet = costed.reduce((a, l) => a + Number(l.qty || 0) * Number(l.rate || 0) * (1 - Number(l.discount || 0) / 100), 0);
  const below = lines.filter((l) => {
    const min = l.itemId ? itemRow(l.itemId)?.minMarginPercent : null;
    if (min == null) return false;
    const m = marginOf(l, costOf(l));
    return m == null || m < min;
  });
  const set = (i: number, patch: Partial<Line>) => setLines((ls) => ls.map((x, j) => (j === i ? { ...x, ...patch } : x)));
  /** Fills the rate from the price list (the customer's, or the default for a prospect) unless typed by hand. */
  const price = (i: number, patch: Partial<Line>) => {
    const next = { ...lines[i]!, ...patch };
    set(i, patch);
    if (next.itemId && (!next.rate || next.auto)) void lookup(next.itemId, Number(next.qty || 1) * size(next)).then((p) => { if (p?.rate != null) set(i, { rate: String(tidy(p.rate * size(next))), auto: p.priceList ?? "" }); });
  };
  const openNew = () => { save.reset(); setLines([emptyLine()]); setCustomerId(""); setProspect(false); setTender(false); setForm("new"); };
  const openEdit = (x: SalesQuotationDto) => {
    save.reset();
    setLines(x.lines.map((l) => ({ itemId: l.itemId, ...rest(l, l.qty, itemOf(l.itemId)), discount: l.discountPercent ? String(l.discountPercent) : "", warehouseId: l.warehouseId ?? "" })));
    setCustomerId(x.customerId ?? "");
    setTender(!!x.tenderReference);
    setProspect(!x.customerId);
    setForm(x.status === "Cancelled" ? "amend" : "edit");
  };
  /** The quotation the form starts from: the draft being revised, or the cancelled one being amended. */
  const editing = form === "edit" || form === "amend" ? q : null;

  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const body = {
      validUntil: f.get("validUntil") || null, deliveryTerms: f.get("deliveryTerms") || null, paymentTerms: f.get("paymentTerms") || null, remark: f.get("remark") || null,
      productLine: f.get("productLine") || null,
      tenderReference: tender ? f.get("tenderReference") : null, tenderClosingDate: tender ? f.get("tenderClosingDate") || null : null,
      bidBondRequired: tender && f.get("bidBondRequired") ? Number(f.get("bidBondRequired")) : null,
      lines: lines.filter((l) => l.itemId && Number(l.qty) > 0).map((l) => ({ itemId: l.itemId, unit: l.unit || null, qty: Number(l.qty), rate: Number(l.rate || 0), discountPercent: Number(l.discount || 0), warehouseId: l.warehouseId || null })),
    };
    save.mutate(form === "edit" ? body : {
      ...body, companyId: company.id, customerId: prospect ? null : f.get("customerId"), prospectName: prospect ? f.get("prospectName") : null,
      prospectTin: prospect ? f.get("prospectTin") || null : null,
      ...(form === "amend" && editing ? { amendedFromId: editing.id, date: editing.date } : {}),
    });
  };

  const sendLabel = q?.tenderReference ? t("qtn.submitBid") : t("qtn.send");
  const canAskApproval = !!q && may.edit && q.state === "Draft" && q.needsApproval && (q.approval === "NotRequired" || q.approval === "Rejected");
  const canSend = !!q && may.edit && q.state === "Draft" && (!q.needsApproval || q.approval === "Approved");

  return (
    <>
      <ListReport title={t("nav.quotations")}
        filters={<FilterBar>
          <FilterField label={t("fields.status")}><select value={state} onChange={(e) => setState(e.target.value)}><option value="">{t("ui.all")}</option>
            {Object.keys(TONE).map((s) => <option key={s} value={s}>{t(`qtn.states.${s}`)}</option>)}</select></FilterField>
          <FilterField label={t("periods.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("periods.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>}
        messages={list.data && list.data.length > 0 && <div className="kpis kpis-gap">
          <div className="kpi"><div className="kpi-label">{t("qtn.open")}</div><div className="kpi-value">{formatMoney(list.data.filter((x) => x.state === "Sent").reduce((a, x) => a + x.netTotal, 0))}</div></div>
          <div className="kpi"><div className="kpi-label">{t("qtn.winRate")}</div><div className="kpi-value">{(() => { const won = list.data.filter((x) => x.state === "Accepted").length; const decided = won + list.data.filter((x) => x.state === "Lost" || x.state === "Expired").length; return decided ? `${Math.round((won / decided) * 100)}%` : "—"; })()}</div></div>
          <div className="kpi"><div className="kpi-label">{t("qtn.awaitingApproval")}</div><div className="kpi-value">{list.data.filter((x) => x.approval === "Pending").length}</div></div>
        </div>}
        tableTitle={t("nav.quotations")} count={rows.length}
        toolbar={<>{may.create && <button onClick={openNew}>{t("qtn.new")}</button>}
          {can(me, "selling.guarantees.read") && <Link to="/selling/guarantees" className="button secondary">{t("nav.salesGuarantees")}</Link>}
          <Link to="/selling/margins" className="button secondary">{t("nav.margins")}</Link></>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("inv.customer")}</th><th>{t("qtn.tender")}</th><th>{t("qtn.validUntil")}</th>
              <th className="num">{t("inv.net")}</th><th className="num">{t("qtn.margin")}</th><th>{t("qtn.order")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => setOpenId(x.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}{x.revision > 0 && <span className="muted small"> r{x.revision}</span>}</td>
                <td data-label={t("attendance.date")}>{date(x.date)}</td>
                <td data-label={t("inv.customer")}>{x.customerName ?? x.prospectName}{!x.customerId && <span className="muted small"> · {t("qtn.prospect")}</span>}</td>
                <td data-label={t("qtn.tender")}>{x.tenderReference ? <><span className="mono small">{x.tenderReference}</span><div className="muted small">{t("qtn.closes", { date: date(x.tenderClosingDate!) })}</div></> : "—"}</td>
                <td data-label={t("qtn.validUntil")}>{date(x.validUntil)}</td>
                <td data-label={t("inv.net")} className="num">{formatMoney(x.netTotal)}</td>
                <td data-label={t("qtn.margin")} className="num">{x.needsApproval ? <span className="negative-text">{pct(x.marginPercent)}</span> : pct(x.marginPercent)}</td>
                <td data-label={t("qtn.order")} className="mono small">{x.orderNumber ?? "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.state] ?? "neutral"}>{t(`qtn.states.${x.state}`)}</ObjectStatus>
                  {x.approval !== "NotRequired" && x.state === "Draft" && <> <ObjectStatus tone={APPROVAL_TONE[x.approval] ?? "neutral"}>{t(`qtn.approval.${x.approval}`)}</ObjectStatus></>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={!!form} wide title={form === "edit" && editing ? t("qtn.change", { number: editing.number })
        : form === "amend" && editing ? t("lifecycle.amendTitle", { number: editing.number ?? "" }) : t("qtn.new")} onClose={() => setForm(null)}
        footer={<><button type="submit" form="qtn-form" className="secondary" disabled={save.isPending}>{t("qtn.saveDraft")}</button><button className="secondary" onClick={() => setForm(null)}>{t("common.cancel")}</button></>}>
        <form id="qtn-form" className="dialog-form" onSubmit={onSave} key={editing ? `${form}-${editing.id}` : "new"}>
          {form === "amend" && editing && <FormModeNote mode="amend" number={editing.number} />}
          <div className="segmented" role="tablist">
            <button type="button" role="tab" aria-selected={!tender} className={!tender ? "on" : ""} onClick={() => setTender(false)}>{t("qtn.kindQuotation")}</button>
            <button type="button" role="tab" aria-selected={tender} className={tender ? "on" : ""} onClick={() => setTender(true)}>{t("qtn.kindTender")}</button>
          </div>
          {form !== "edit" && <div className="segmented" role="tablist">
            <button type="button" role="tab" aria-selected={!prospect} className={!prospect ? "on" : ""} onClick={() => setProspect(false)}>{t("inv.customer")}</button>
            <button type="button" role="tab" aria-selected={prospect} className={prospect ? "on" : ""} onClick={() => setProspect(true)}>{t("qtn.prospect")}</button>
          </div>}
          <div className="form-columns">
            {form === "edit" ? <label>{t("inv.customer")}<input value={editing?.customerName ?? editing?.prospectName ?? ""} readOnly /></label>
              : prospect ? <>
                <label>{t("qtn.prospectName")}<span className="required" aria-hidden>*</span><input name="prospectName" maxLength={140} required defaultValue={editing?.prospectName ?? ""} /></label>
                <label>{t("fields.tin")}<input name="prospectTin" maxLength={10} inputMode="numeric" defaultValue={editing?.customerId ? "" : editing?.tin ?? ""} /></label>
              </> : <label>{t("inv.customer")}<span className="required" aria-hidden>*</span><SearchSelect name="customerId" required value={customerId} onChange={(e) => setCustomerId(e.target.value)}><option value="" disabled>—</option>
                {customers.map((c) => <option data-search={c.tin ?? undefined} key={c.id} value={c.id}>{c.name}</option>)}</SearchSelect></label>}
            <label>{t("qtn.salesOwner")}<input value={editing?.salesOwner ?? me.username} readOnly /></label>
            {tender && <>
              <label>{t("qtn.tenderReference")}<span className="required" aria-hidden>*</span><input name="tenderReference" maxLength={100} required defaultValue={editing?.tenderReference ?? ""} placeholder="e.g. ERA/NCB/045/2026" /></label>
              <label>{t("qtn.closingDate")}<span className="required" aria-hidden>*</span><DateField name="tenderClosingDate" required min={todayIso()} defaultValue={editing?.tenderClosingDate ?? ""} /></label>
              <label>{t("qtn.bidBondRequired")}<input type="number" name="bidBondRequired" min={0} step="0.01" defaultValue={editing?.bidBondRequired ?? ""} /></label>
            </>}
            <label>{t("qtn.productLine")}<select name="productLine" defaultValue={editing?.productLine ?? ""}><option value="">{t("qtn.productLineAuto")}</option>
              {policy.data?.itemGroups.map((g) => <option key={g} value={g}>{g}</option>)}</select></label>
            <label>{t("qtn.validUntil")}<DateField name="validUntil" defaultValue={editing?.validUntil ?? (tender ? "" : addDays(todayIso(), 30))} />
              {tender && <span className="muted small">{t("qtn.bidValidityHint")}</span>}</label>
          </div>
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("qtn.discount")}</th><th>{t("nav.warehouses")}</th>
              <th className="num">{t("qtn.unitCost")}</th><th className="num">{t("qtn.margin")}</th><th /></tr></thead>
            <tbody>{lines.map((l, i) => {
              const info = l.itemId ? itemRow(l.itemId) : undefined;
              const where = l.itemId ? storeRow(l) : undefined;
              const m = marginOf(l, costOf(l));
              const low = info?.minMarginPercent != null && (m == null || m < info.minMarginPercent);
              return (
                <tr key={i}>
                  <td><SearchSelect value={l.itemId} onChange={(e) => price(i, { itemId: e.target.value, unit: itemOf(e.target.value)?.sellingUnit ?? "" })} aria-label={t("nav.items")}><option value="">—</option>
                    {items.data?.filter((it) => it.isActive).map((it) => <option key={it.id} value={it.id}>{it.code} · {it.name}</option>)}</SearchSelect>
                    {where && <div className={`small ${Number(l.qty || 0) * size(l) > where.available ? "negative-text" : "muted"}`}>
                      {t("qtn.availableNow", { available: where.available, onHand: where.onHand, held: where.held })}</div>}</td>
                  <td><input type="number" min={0} step="any" value={l.qty} onChange={(e) => price(i, { qty: e.target.value })} aria-label={t("stock.qty")} style={{ width: 90 }} />
                    <UnitChoice item={itemOf(l.itemId)} value={l.unit} qty={l.qty} onChange={(unit) => price(i, { unit, rate: rateFor(l.rate, size(l), sizeOf(itemOf(l.itemId), unit)) })} /></td>
                  <td><input type="number" min={0} step="any" value={l.rate} onChange={(e) => set(i, { rate: e.target.value, auto: undefined })} aria-label={t("inv.rate")} style={{ width: 110 }} />
                    {l.auto && <div className="muted small">{l.auto}</div>}</td>
                  <td><input type="number" min={0} max={100} step="0.5" value={l.discount} onChange={(e) => set(i, { discount: e.target.value })} aria-label={t("qtn.discount")} style={{ width: 70 }} /></td>
                  <td><select value={l.warehouseId} onChange={(e) => set(i, { warehouseId: e.target.value })} aria-label={t("nav.warehouses")}><option value="">—</option>
                    {warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select></td>
                  <td className="num muted">{costOf(l) != null ? formatMoney(costOf(l)!) : "—"}</td>
                  <td className="num">{l.itemId && <span className={low ? "negative-text" : undefined}>{m == null ? (info?.minMarginPercent != null ? t("qtn.noCost") : "—") : pct(m)}</span>}
                    {info?.minMarginPercent != null && <div className="muted small">{t("qtn.minimum", { min: info.minMarginPercent })}</div>}</td>
                  <td><button type="button" className="link-button" onClick={() => setLines(lines.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
                </tr>
              );
            })}</tbody>
            <tfoot><tr><td colSpan={2}><button type="button" className="secondary" onClick={() => setLines([...lines, emptyLine()])}>{t("ui.add")}</button></td>
              <td colSpan={3} className="num">{t("inv.net")} {formatMoney(net)}</td><td className="num muted">{costed.length > 0 && formatMoney(costTotal)}</td>
              <td className="num">{costedNet > 0 && pct(((costedNet - costTotal) / costedNet) * 100)}</td><td /></tr></tfoot>
          </table>
          {below.length > 0 && <MessageStrip tone="critical">{t("qtn.belowWarning")}</MessageStrip>}
          <div className="form-columns">
            <label>{t("qtn.delivery")}<input name="deliveryTerms" maxLength={300} placeholder={t("qtn.deliveryHint")} defaultValue={editing?.deliveryTerms ?? ""} /></label>
            <label>{t("rfq.payment")}<input name="paymentTerms" maxLength={300} placeholder={t("qtn.paymentHint")} defaultValue={editing?.paymentTerms ?? ""} /></label>
          </div>
          <label>{t("acc.remark")}<input name="remark" maxLength={500} defaultValue={editing?.remark ?? ""} /></label>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={q ? stateSteps(t, [t("status.Draft"), t("steps.sent"), t("steps.accepted")], q.state, { Draft: 0, Sent: 1, Accepted: 2, Expired: 1, Lost: 1, Cancelled: 0 }, { Expired: "qtn.states.Expired", Lost: "qtn.states.Lost", Cancelled: "status.Cancelled" }) : undefined} open={!!q && dialog === null && !form} wide title={q ? `${q.number} · ${q.customerName ?? q.prospectName}` : ""} onClose={() => { setOpenId(null); act.reset(); }}
        footer={q && <>
          {canAskApproval && <button onClick={() => act.mutate({ path: "request-approval" })}>{t("qtn.requestApproval")}</button>}
          {canSend && <button onClick={() => act.mutate({ path: "send" })}>{sendLabel}</button>}
          {approver && q.approval === "Pending" && <><button onClick={() => { act.reset(); setDialog("approve"); }}>{t("qtn.approve")}</button>
            <button className="secondary" onClick={() => { act.reset(); setDialog("reject"); }}>{t("qtn.reject")}</button></>}
          {(q.state === "Draft" || q.status === "Cancelled") && <LifecycleActions doc={q} canWrite={may.create} open={() => openEdit(q)}
            deletePath={`/api/selling/quotations/${q.id}`} onDeleted={() => { setOpenId(null); refresh(); }} />}
          {q.tenderReference && can(me, "selling.guarantees.create") && (q.state === "Draft" || q.state === "Sent") && <button className="secondary" onClick={() => { bond.reset(); setDialog("bond"); }}>{t("qtn.recordBond")}</button>}
          {q.state === "Sent" && can(me, "selling.orders.create") && <button onClick={() => { act.reset(); setDialog("accept"); }}>{t("qtn.accept")}</button>}
          {may.edit && (q.state === "Sent" || q.state === "Expired") && <button className="secondary" onClick={() => { act.reset(); setDialog("lost"); }}>{t("qtn.lost")}</button>}
          <Link to="/print/quotation/$id" params={{ id: q.id }} className="button secondary">{t("qtn.print")}</Link>
          <More>{may.cancel && (q.state === "Draft" || q.state === "Sent") && <button className="secondary" data-confirm={t("qtn.confirmCancel")} onClick={() => act.mutate({ path: "cancel" })}>{t("cancelDoc.quotation")}</button>}</More>
        </>}>
        {q && <>
          <AmendmentNotes doc={q} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <p className="small"><ObjectStatus tone={TONE[q.state] ?? "neutral"}>{t(`qtn.states.${q.state}`)}</ObjectStatus> · {date(q.date)} · {t("qtn.validUntil")} {date(q.validUntil)}
            {q.tin && ` · ${t("fields.tin")} ${q.tin}`} · {t("qtn.salesOwner")} {q.salesOwner}{q.productLine && ` · ${q.productLine}`}{q.revision > 0 && ` · ${t("qtn.revision", { n: q.revision })}`}</p>
          {q.tenderReference && <p className="small">{t("qtn.tender")} <span className="mono">{q.tenderReference}</span> · {t("qtn.closes", { date: date(q.tenderClosingDate!) })}
            {q.bidBondRequired != null && <> · {t("qtn.bondStatus", { required: formatMoney(q.bidBondRequired), held: formatMoney(q.bidBondHeld) })}</>}</p>}
          {q.state === "Draft" && q.needsApproval && <MessageStrip tone={q.approval === "Approved" ? "positive" : q.approval === "Rejected" ? "negative" : "critical"}>
            {t(`qtn.approvalNote.${q.approval}`, { by: q.approvedBy ?? "" })}</MessageStrip>}
          {q.state === "Draft" && q.bidBondRequired != null && q.bidBondHeld < q.bidBondRequired && <MessageStrip tone="critical">{t("qtn.bondMissing")}</MessageStrip>}
          <table className="table responsive">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("qtn.netRate")}</th><th className="num">{t("cash.amount")}</th>
              <th className="num">{t("qtn.unitCost")}</th><th className="num">{t("qtn.margin")}</th></tr></thead>
            <tbody>{q.lines.map((l) => (
              <tr key={l.itemId}><td data-label={t("nav.items")}><span className="mono">{l.itemCode}</span> · {l.itemName}</td><td data-label={t("stock.qty")} className="num"><Qty line={l} /></td>
                <td data-label={t("qtn.netRate")} className="num">{formatMoney(l.unit ? written(l, l.discountPercent).rate ?? 0 : l.netRate)}{l.discountPercent > 0 && <div className="muted small">{formatMoney(l.unitRate ?? l.rate)} − {l.discountPercent}%</div>}</td>
                <td data-label={t("cash.amount")} className="num">{formatMoney(l.amount)}</td>
                <td data-label={t("qtn.unitCost")} className="num muted">{l.unitCost != null ? formatMoney(l.unitCost * (l.unitSize ?? 1)) : "—"}</td>
                <td data-label={t("qtn.margin")} className="num"><span className={l.belowMinimum ? "negative-text" : undefined}>{l.marginPercent != null ? pct(l.marginPercent) : l.minMarginPercent != null ? t("qtn.noCost") : "—"}</span>
                  {l.minMarginPercent != null && <div className="muted small">{t("qtn.minimum", { min: l.minMarginPercent })}</div>}</td></tr>
            ))}</tbody>
            <tfoot>
              {q.discountTotal > 0 && <tr><td colSpan={3}>{t("qtn.discountTotal")}</td><td className="num">−{formatMoney(q.discountTotal)}</td><td colSpan={2} /></tr>}
              <tr><td colSpan={3}>{t("inv.net")}</td><td className="num">{formatMoney(q.netTotal)}</td><td className="num muted">{q.costTotal != null && formatMoney(q.costTotal)}</td><td className="num">{pct(q.marginPercent)}</td></tr>
              <tr><td colSpan={3}>{t("qtn.vat", { rate: q.vatPercent })}</td><td className="num">{formatMoney(q.vatAmount)}</td><td colSpan={2} /></tr>
              <tr><th colSpan={3}>{t("common.total")}</th><th className="num">{formatMoney(q.grandTotal)}</th><td colSpan={2} /></tr>
            </tfoot>
          </table>
          {(q.deliveryTerms || q.paymentTerms) && <p className="small">{q.deliveryTerms && <>{t("qtn.delivery")}: {q.deliveryTerms}. </>}{q.paymentTerms && <>{t("rfq.payment")}: {q.paymentTerms}.</>}</p>}
          {!!q.guarantees?.length && <>
            <h3>{t("nav.salesGuarantees")}</h3>
            <table className="table responsive"><tbody>{q.guarantees.map((g) => (
              <tr key={g.id}><td className="mono small">{g.number}</td><td>{t(`bg.kinds.${g.kind}`)} · {t(`bg.forms.${g.form}`)}</td><td>{g.issuer}{g.reference && ` · ${g.reference}`}</td>
                <td className="num">{formatMoney(g.amount)}</td><td>{t("bg.expires", { date: date(g.expiryDate) })}</td><td><ObjectStatus tone={g.state === "Active" ? "positive" : g.state === "Expired" ? "negative" : "neutral"}>{t(`bg.states.${g.state}`)}</ObjectStatus></td></tr>
            ))}</tbody></table>
          </>}
          {!!q.approvals?.length && <details><summary className="small">{t("qtn.history")}</summary>
            <ul className="small">{q.approvals.map((a, i) => <li key={i}>{new Date(a.at).toLocaleString()} · {t(`qtn.events.${a.action}`)} · {a.by} · {t("qtn.revision", { n: a.revision })} · {pct(a.marginPercent)}{a.comment && ` · ${a.comment}`}</li>)}</ul>
          </details>}
          {q.lostReason && <MessageStrip tone="negative">{t("qtn.lostBecause", { reason: q.lostReason })}</MessageStrip>}
          {q.orderId && <MessageStrip tone="positive">{t("qtn.orderMade", { number: q.orderNumber })} <Link to="/selling/orders/$id" params={{ id: q.orderId }}>{t("qtn.openOrder")}</Link></MessageStrip>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <Dialog open={dialog === "approve" || dialog === "reject"} title={dialog === "approve" ? t("qtn.approve") : t("qtn.reject")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="qtn-decide" disabled={act.isPending}>{dialog === "approve" ? t("qtn.approve") : t("qtn.reject")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        {q && <form id="qtn-decide" className="dialog-form" onSubmit={(e) => { e.preventDefault(); act.mutate({ path: dialog!, body: { comment: new FormData(e.currentTarget).get("comment") || null } }); }}>
          <p className="small">{t("qtn.decideHint", { margin: pct(q.marginPercent), number: q.number })}</p>
          <ul className="small">{q.lines.filter((l) => l.belowMinimum).map((l) => <li key={l.itemId}>{l.itemCode}: {l.marginPercent != null ? pct(l.marginPercent) : t("qtn.noCost")} ({t("qtn.minimum", { min: l.minMarginPercent })})</li>)}</ul>
          <label>{dialog === "approve" ? t("qtn.comment") : t("qtn.rejectReason")}{dialog === "reject" && <span className="required" aria-hidden>*</span>}
            <textarea name="comment" rows={2} maxLength={500} required={dialog === "reject"} /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>}
      </Dialog>

      <Dialog open={dialog === "bond"} title={t("qtn.recordBond")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="qtn-bond" disabled={bond.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        {q && <form id="qtn-bond" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget);
          bond.mutate({ companyId: company.id, quotationId: q.id, kind: f.get("kind"), form: f.get("form"), amount: Number(f.get("amount")), issuer: f.get("issuer"), reference: f.get("reference") || null,
            issueDate: f.get("issueDate"), expiryDate: f.get("expiryDate") }); }}>
          <div className="form-columns">
            <label>{t("bg.kind")}<select name="kind" defaultValue={q.state === "Sent" ? "Performance" : "BidBond"}>{["BidBond", "Performance", "AdvancePayment"].map((k) => <option key={k} value={k}>{t(`bg.kinds.${k}`)}</option>)}</select></label>
            <label>{t("bg.form")}<select name="form" defaultValue="Cpo">{["Cpo", "BankGuarantee", "InsuranceBond", "Cash"].map((k) => <option key={k} value={k}>{t(`bg.forms.${k}`)}</option>)}</select></label>
            <label>{t("cash.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" min={0.01} step="0.01" required defaultValue={q.bidBondRequired ?? ""} /></label>
            <label>{t("bg.issuer")}<span className="required" aria-hidden>*</span><input name="issuer" maxLength={140} required placeholder={t("bg.issuerHint")} /></label>
            <label>{t("bg.reference")}<input name="reference" maxLength={60} /></label>
            <label>{t("bg.issueDate")}<DateField name="issueDate" required defaultValue={todayIso()} /></label>
            <label>{t("bg.expiryDate")}<span className="required" aria-hidden>*</span><DateField name="expiryDate" required defaultValue={q.tenderClosingDate ? addDays(q.tenderClosingDate, 28) : ""} /></label>
          </div>
          <p className="muted small">{t("bg.coverHint")}</p>
          {bond.isError && <MessageStrip tone="negative">{bond.error.message}</MessageStrip>}
        </form>}
      </Dialog>

      <Dialog open={dialog === "accept"} title={t("qtn.accept")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="qtn-accept" disabled={act.isPending}>{t("qtn.makeOrder")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        {q && <form id="qtn-accept" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget);
          act.mutate({ path: "accept", body: { customerId: f.get("customerId") || null, deliveryDate: f.get("deliveryDate") || null } }); }}>
          <p className="muted small">{t("qtn.acceptHint")}</p>
          {!q.customerId && <label>{t("qtn.customerNow")}<span className="required" aria-hidden>*</span><SearchSelect name="customerId" required defaultValue="">
            <option value="" disabled>—</option>{customers.map((c) => <option data-search={c.tin ?? undefined} key={c.id} value={c.id}>{c.name}</option>)}</SearchSelect></label>}
          <label>{t("print.deliveryDate")}<DateField name="deliveryDate" defaultValue={todayIso()} /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>}
      </Dialog>

      <Dialog open={dialog === "lost"} title={t("qtn.lost")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="qtn-lost" disabled={act.isPending}>{t("qtn.lost")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="qtn-lost" className="dialog-form" onSubmit={(e) => { e.preventDefault(); act.mutate({ path: "lost", body: { reason: new FormData(e.currentTarget).get("reason") } }); }}>
          <label>{t("qtn.lostReason")}<span className="required" aria-hidden>*</span><textarea name="reason" rows={2} maxLength={300} required /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}

/** A quotation opened from a link (the inbox, an alert): the list with its dialog open. */
export function QuotationOpen() {
  const { id } = useParams({ strict: false }) as { id?: string };
  return <Quotations initialId={id ?? null} />;
}
