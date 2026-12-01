import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useItems, useParties, useWarehouses } from "../../lib/queries";
import { can, type SalesQuotationDto } from "../../lib/types";
import { usePriceLookup } from "../../lib/prices";
import { currentMonth, monthRange } from "../payroll/month";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";

const TONE: Record<string, Tone> = { Draft: "critical", Sent: "information", Expired: "negative", Accepted: "positive", Lost: "negative", Cancelled: "neutral" };
type Line = { itemId: string; qty: string; rate: string; discount: string; warehouseId: string; auto?: string };
const emptyLine = (): Line => ({ itemId: "", qty: "", rate: "", discount: "", warehouseId: "" });

/** Quotations to customers and prospects, printed as pro-forma invoices; accepted into sales orders, or lost. */
export function Quotations() {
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
  const [creating, setCreating] = useState(false);
  const [prospect, setProspect] = useState(false);
  const [lines, setLines] = useState<Line[]>([emptyLine()]);
  const [customerId, setCustomerId] = useState("");
  const lookup = usePriceLookup(customerId);
  const [openId, setOpenId] = useState<string | null>(null);
  const [dialog, setDialog] = useState<"accept" | "lost" | null>(null);
  const manage = can(me, "selling.quotations.manage");
  const customers = (parties.data ?? []).filter((p) => p.type !== "Supplier");
  const list = useQuery({ queryKey: ["quotations", company?.id, from, to], queryFn: () => api<SalesQuotationDto[]>(`/api/selling/quotations?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && from <= to });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["quotations"] });
  const create = useMutation({ mutationFn: (body: object) => post<SalesQuotationDto>("/api/selling/quotations", body), onSuccess: (q) => { setCreating(false); setOpenId(q.id); refresh(); } });
  const act = useMutation({ mutationFn: ({ path, body }: { path: string; body?: object }) => post<SalesQuotationDto>(`/api/selling/quotations/${openId}/${path}`, body),
    onSuccess: () => { setDialog(null); refresh(); } });
  const rows = useMemo(() => (list.data ?? []).filter((q) => !state || q.state === state), [list.data, state]);
  const q = list.data?.find((x) => x.id === openId) ?? null;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const net = lines.reduce((a, l) => a + Number(l.qty || 0) * Number(l.rate || 0) * (1 - Number(l.discount || 0) / 100), 0);
  const set = (i: number, patch: Partial<Line>) => setLines((ls) => ls.map((x, j) => (j === i ? { ...x, ...patch } : x)));
  /** Fills the rate from the price list (the customer's, or the default for a prospect) unless typed by hand. */
  const price = (i: number, patch: Partial<Line>) => {
    const next = { ...lines[i]!, ...patch };
    set(i, patch);
    if (next.itemId && (!next.rate || next.auto)) void lookup(next.itemId, Number(next.qty || 1)).then((p) => { if (p?.rate != null) set(i, { rate: String(p.rate), auto: p.priceList ?? "" }); });
  };

  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, customerId: prospect ? null : f.get("customerId"), prospectName: prospect ? f.get("prospectName") : null, prospectTin: prospect ? f.get("prospectTin") || null : null,
      validUntil: f.get("validUntil") || null, deliveryTerms: f.get("deliveryTerms") || null, paymentTerms: f.get("paymentTerms") || null, remark: f.get("remark") || null,
      lines: lines.filter((l) => l.itemId && Number(l.qty) > 0).map((l) => ({ itemId: l.itemId, qty: Number(l.qty), rate: Number(l.rate || 0), discountPercent: Number(l.discount || 0), warehouseId: l.warehouseId || null })),
    });
  };

  return (
    <>
      <ListReport title={t("nav.quotations")}
        filters={<FilterBar>
          <FilterField label={t("fields.status")}><select value={state} onChange={(e) => setState(e.target.value)}><option value="">{t("ui.all")}</option>
            {Object.keys(TONE).map((s) => <option key={s} value={s}>{t(`qtn.states.${s}`)}</option>)}</select></FilterField>
          <FilterField label={t("periods.from")}><input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("periods.to")}><input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>}
        messages={list.data && list.data.length > 0 && <div className="kpis kpis-gap">
          <div className="kpi"><div className="kpi-label">{t("qtn.open")}</div><div className="kpi-value">{formatMoney(list.data.filter((x) => x.state === "Sent").reduce((a, x) => a + x.netTotal, 0))}</div></div>
          <div className="kpi"><div className="kpi-label">{t("qtn.winRate")}</div><div className="kpi-value">{(() => { const won = list.data.filter((x) => x.state === "Accepted").length; const decided = won + list.data.filter((x) => x.state === "Lost" || x.state === "Expired").length; return decided ? `${Math.round((won / decided) * 100)}%` : "—"; })()}</div></div>
        </div>}
        tableTitle={t("nav.quotations")} count={rows.length}
        toolbar={manage && <button onClick={() => { create.reset(); setLines([emptyLine()]); setCustomerId(""); setProspect(false); setCreating(true); }}>{t("qtn.new")}</button>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("inv.customer")}</th><th>{t("qtn.validUntil")}</th><th className="num">{t("inv.net")}</th>
              <th className="num">{t("qtn.withVat")}</th><th>{t("qtn.order")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => setOpenId(x.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}</td>
                <td data-label={t("attendance.date")}>{date(x.date)}</td>
                <td data-label={t("inv.customer")}>{x.customerName ?? x.prospectName}{!x.customerId && <span className="muted small"> · {t("qtn.prospect")}</span>}</td>
                <td data-label={t("qtn.validUntil")}>{date(x.validUntil)}</td>
                <td data-label={t("inv.net")} className="num">{formatMoney(x.netTotal)}</td>
                <td data-label={t("qtn.withVat")} className="num">{formatMoney(x.grandTotal)}</td>
                <td data-label={t("qtn.order")} className="mono small">{x.orderNumber ?? "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.state] ?? "neutral"}>{t(`qtn.states.${x.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={creating} wide title={t("qtn.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="qtn-form" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="qtn-form" className="dialog-form" onSubmit={onCreate}>
          <div className="segmented" role="tablist">
            <button type="button" role="tab" aria-selected={!prospect} className={!prospect ? "on" : ""} onClick={() => setProspect(false)}>{t("inv.customer")}</button>
            <button type="button" role="tab" aria-selected={prospect} className={prospect ? "on" : ""} onClick={() => setProspect(true)}>{t("qtn.prospect")}</button>
          </div>
          <div className="form-columns">
            {prospect ? <>
              <label>{t("qtn.prospectName")}<span className="required" aria-hidden>*</span><input name="prospectName" maxLength={140} required /></label>
              <label>{t("fields.tin")}<input name="prospectTin" maxLength={10} inputMode="numeric" /></label>
            </> : <label>{t("inv.customer")}<span className="required" aria-hidden>*</span><select name="customerId" required value={customerId} onChange={(e) => setCustomerId(e.target.value)}><option value="" disabled>—</option>
              {customers.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>}
            <label>{t("qtn.validUntil")}<input type="date" name="validUntil" defaultValue={new Date(Date.parse(todayIso()) + 30 * 86_400_000).toISOString().slice(0, 10)} /></label>
          </div>
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("qtn.discount")}</th><th>{t("nav.warehouses")}</th><th /></tr></thead>
            <tbody>{lines.map((l, i) => (
              <tr key={i}>
                <td><select value={l.itemId} onChange={(e) => price(i, { itemId: e.target.value })} aria-label={t("nav.items")}><option value="">—</option>
                  {items.data?.filter((it) => it.isActive).map((it) => <option key={it.id} value={it.id}>{it.code} · {it.name}</option>)}</select></td>
                <td><input type="number" min={0} step="any" value={l.qty} onChange={(e) => price(i, { qty: e.target.value })} aria-label={t("stock.qty")} style={{ width: 90 }} /></td>
                <td><input type="number" min={0} step="0.01" value={l.rate} onChange={(e) => set(i, { rate: e.target.value, auto: undefined })} aria-label={t("inv.rate")} style={{ width: 110 }} />
                  {l.auto && <div className="muted small">{l.auto}</div>}</td>
                <td><input type="number" min={0} max={100} step="0.5" value={l.discount} onChange={(e) => set(i, { discount: e.target.value })} aria-label={t("qtn.discount")} style={{ width: 70 }} /></td>
                <td><select value={l.warehouseId} onChange={(e) => set(i, { warehouseId: e.target.value })} aria-label={t("nav.warehouses")}><option value="">—</option>
                  {warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.name}</option>)}</select></td>
                <td><button type="button" className="link-button" onClick={() => setLines(lines.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={2}><button type="button" className="secondary" onClick={() => setLines([...lines, emptyLine()])}>{t("ui.add")}</button></td><td colSpan={2} className="num">{t("inv.net")} {formatMoney(net)}</td><td colSpan={2} /></tr></tfoot>
          </table>
          <div className="form-columns">
            <label>{t("qtn.delivery")}<input name="deliveryTerms" maxLength={300} placeholder={t("qtn.deliveryHint")} /></label>
            <label>{t("rfq.payment")}<input name="paymentTerms" maxLength={300} placeholder={t("qtn.paymentHint")} /></label>
          </div>
          <label>{t("acc.remark")}<input name="remark" maxLength={500} /></label>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!q && dialog === null} wide title={q ? `${q.number} · ${q.customerName ?? q.prospectName}` : ""} onClose={() => { setOpenId(null); act.reset(); }}
        footer={q && <>
          {manage && q.state === "Draft" && <button onClick={() => act.mutate({ path: "send" })}>{t("qtn.send")}</button>}
          {q.state === "Sent" && can(me, "selling.orders.create") && <button onClick={() => { act.reset(); setDialog("accept"); }}>{t("qtn.accept")}</button>}
          {manage && (q.state === "Sent" || q.state === "Expired") && <button className="secondary" onClick={() => { act.reset(); setDialog("lost"); }}>{t("qtn.lost")}</button>}
          <Link to="/print/quotation/$id" params={{ id: q.id }} className="button secondary">{t("qtn.print")}</Link>
          {manage && (q.state === "Draft" || q.state === "Sent") && <button className="secondary" data-confirm={t("qtn.confirmCancel")} onClick={() => act.mutate({ path: "cancel" })}>{t("common.cancel")}</button>}
        </>}>
        {q && <>
          <p className="small"><ObjectStatus tone={TONE[q.state] ?? "neutral"}>{t(`qtn.states.${q.state}`)}</ObjectStatus> · {date(q.date)} · {t("qtn.validUntil")} {date(q.validUntil)}{q.tin && ` · ${t("fields.tin")} ${q.tin}`}</p>
          <table className="table responsive">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("qtn.discount")}</th><th className="num">{t("qtn.netRate")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
            <tbody>{q.lines.map((l) => (
              <tr key={l.itemId}><td data-label={t("nav.items")}><span className="mono">{l.itemCode}</span> · {l.itemName}</td><td data-label={t("stock.qty")} className="num">{l.qty} {l.uom}</td>
                <td data-label={t("inv.rate")} className="num">{formatMoney(l.rate)}</td><td data-label={t("qtn.discount")} className="num">{l.discountPercent ? `${l.discountPercent}%` : "—"}</td>
                <td data-label={t("qtn.netRate")} className="num">{formatMoney(l.netRate)}</td><td data-label={t("cash.amount")} className="num">{formatMoney(l.amount)}</td></tr>
            ))}</tbody>
            <tfoot>
              {q.discountTotal > 0 && <tr><td colSpan={5}>{t("qtn.discountTotal")}</td><td className="num">−{formatMoney(q.discountTotal)}</td></tr>}
              <tr><td colSpan={5}>{t("inv.net")}</td><td className="num">{formatMoney(q.netTotal)}</td></tr>
              <tr><td colSpan={5}>{t("qtn.vat", { rate: q.vatPercent })}</td><td className="num">{formatMoney(q.vatAmount)}</td></tr>
              <tr><th colSpan={5}>{t("common.total")}</th><th className="num">{formatMoney(q.grandTotal)}</th></tr>
            </tfoot>
          </table>
          {(q.deliveryTerms || q.paymentTerms) && <p className="small">{q.deliveryTerms && <>{t("qtn.delivery")}: {q.deliveryTerms}. </>}{q.paymentTerms && <>{t("rfq.payment")}: {q.paymentTerms}.</>}</p>}
          {q.lostReason && <MessageStrip tone="negative">{t("qtn.lostBecause", { reason: q.lostReason })}</MessageStrip>}
          {q.orderId && <MessageStrip tone="positive">{t("qtn.orderMade", { number: q.orderNumber })} <Link to="/selling/orders/$id" params={{ id: q.orderId }}>{t("qtn.openOrder")}</Link></MessageStrip>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <Dialog open={dialog === "accept"} title={t("qtn.accept")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="qtn-accept" disabled={act.isPending}>{t("qtn.makeOrder")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        {q && <form id="qtn-accept" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget);
          act.mutate({ path: "accept", body: { customerId: f.get("customerId") || null, deliveryDate: f.get("deliveryDate") || null } }); }}>
          <p className="muted small">{t("qtn.acceptHint")}</p>
          {!q.customerId && <label>{t("qtn.customerNow")}<span className="required" aria-hidden>*</span><select name="customerId" required defaultValue="">
            <option value="" disabled>—</option>{customers.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>}
          <label>{t("print.deliveryDate")}<input type="date" name="deliveryDate" defaultValue={todayIso()} /></label>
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
