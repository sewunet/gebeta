import { useState, type FormEvent } from "react";
import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { ApiError, api, post } from "../../lib/api";
import { useParties } from "../../lib/queries";
import { can, type BillDto, type OrderDto, type ShiftDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";
import { PAYMENT_METHODS, change, missing, needsTransaction, settled, shares, unbilled, type PaymentMethod, type PaymentRow } from "./bill";
import { birr, useDishName } from "./outlet";

const newRow = (amount = ""): PaymentRow => ({ key: crypto.randomUUID(), method: "Cash", amount, transactionNumber: "", tendered: "" });

/** Takes payment for an order or some of its dishes. Sending it again after a lost connection never charges twice. */
export function PayDialog({ order, onClose, onPaid }: { order: OrderDto; onClose: () => void; onPaid: (b: BillDto) => void }) {
  const { t } = useTranslation();
  const { me } = useSession();
  const nameOf = useDishName();
  const [id] = useState(() => crypto.randomUUID());
  const [amounts, setAmounts] = useState<Record<string, string>>({});
  const [shown, setShown] = useState(0);
  const [splitting, setSplitting] = useState(false);
  const [discount, setDiscount] = useState({ kind: "percent", value: "", reason: "" });
  const [buyer, setBuyer] = useState({ customerId: "", name: "", tin: "" });
  const [fiscal, setFiscal] = useState("");
  const [rows, setRows] = useState<PaymentRow[]>(() => [newRow()]);
  const parties = useParties();
  const shifts = useQuery({ queryKey: ["shifts", order.outletId], queryFn: () => api<ShiftDto[]>(`/api/restaurant/outlets/${order.outletId}/shifts`) });
  const noShift = shifts.data && !shifts.data.some((s) => s.isOpen && s.cashier === me.username);
  const lines = order.lines.filter((l) => unbilled(l) > 0);
  const chosen = splitting ? lines.map((l) => ({ lineId: l.id, quantity: Number(amounts[l.id] ?? 0) })).filter((l) => l.quantity > 0)
    : lines.map((l) => ({ lineId: l.id, quantity: unbilled(l) })); // named one by one, so that a dish added meanwhile is not paid unseen
  const off = Number(discount.value) > 0 ? { [discount.kind === "percent" ? "discountPercent" : "discountAmount"]: Number(discount.value) } : {};
  const what = { orderId: order.id, lines: chosen, ...off };
  const preview = useQuery({
    queryKey: ["bill-preview", what], queryFn: () => post<BillDto>("/api/restaurant/bills/preview", what), enabled: chosen.length > 0, placeholderData: keepPreviousData, retry: false, gcTime: 0,
  });
  const pay = useMutation({ mutationFn: (body: object) => post<BillDto>("/api/restaurant/bills", body), onSuccess: onPaid });
  const unsure = pay.isError && !(pay.error instanceof ApiError && pay.error.status < 500);
  const ready = chosen.length > 0 && preview.data && !preview.isPlaceholderData && !preview.isError;
  const total = preview.data?.total ?? 0;
  const payments = settled(total, rows);
  const rest = missing(total, payments);
  const set = (key: string, patch: Partial<PaymentRow>) => setRows(rows.map((r) => (r.key === key ? { ...r, ...patch } : r)));
  const customers = parties.data?.filter((p) => p.type !== "Supplier") ?? [];
  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    if (pay.isPending) return;
    if (unsure) { pay.mutate(pay.variables); return; }
    if (!ready || rest !== 0) return;
    pay.mutate({
      id, ...what, discountReason: discount.reason || null, fiscalReceiptNumber: fiscal || null,
      buyer: buyer.customerId ? { customerId: buyer.customerId } : buyer.name || buyer.tin ? { name: buyer.name, tin: buyer.tin || null } : null,
      payments: total === 0 ? [] : payments.map((r) => ({ method: r.method, amount: Number(r.amount), transactionNumber: r.method === "Cash" || r.method === "Credit" ? null : r.transactionNumber || null,
        tendered: r.method === "Cash" && r.tendered !== "" ? Number(r.tendered) : null })),
    });
  };
  return (
    <Dialog key={shown} open wide title={`${t("rest.pay")} · ${order.number}`}
      // Escape closes the window by itself: while it is not known whether the payment arrived, it opens again.
      onClose={() => (pay.isPending || unsure ? setShown((n) => n + 1) : onClose())}
      footer={<><button type="submit" form="pay" disabled={pay.isPending || !!noShift || (!unsure && (!ready || rest !== 0))}>{unsure ? t("rest.sendAgain") : `${t("rest.paid")} · ${birr(total)}`}</button>
        <button className="secondary" disabled={pay.isPending || unsure} onClick={onClose}>{t("common.back")}</button></>}>
      <form id="pay" className="dialog-form pay-form" onSubmit={onSubmit}>
        {noShift && <MessageStrip tone="critical">{t("rest.needShift")}</MessageStrip>}
        <fieldset className="rest-plain" disabled={pay.isPending || unsure}>
          <label className="check"><input type="checkbox" checked={splitting} onChange={(e) => setSplitting(e.target.checked)} /> {t("rest.splitDishes")}</label>
          {splitting && <ul className="order-lines">{lines.map((l) => {
            const left = unbilled(l), value = amounts[l.id] ?? "0";
            return <li key={l.id}><span><b>{left} ×</b> {nameOf(l)}</span>
              <button type="button" className="secondary" onClick={() => setAmounts({ ...amounts, [l.id]: Number(value) > 0 ? "0" : String(left) })}>{t(Number(value) > 0 ? "rest.none" : "ui.all")}</button>
              <input type="number" inputMode="decimal" min="0" max={left} step="0.001" value={value} aria-label={`${t("rest.quantity")}: ${nameOf(l)}`} onChange={(e) => setAmounts({ ...amounts, [l.id]: e.target.value })} /></li>;
          })}</ul>}
          {can(me, "restaurant.bills.discount") && <div className="rest-bar">
            <label>{t("rest.discount")}<input type="number" inputMode="decimal" min="0" max={discount.kind === "percent" ? 100 : undefined} step="0.01" value={discount.value} onChange={(e) => setDiscount({ ...discount, value: e.target.value })} /></label>
            <label>{t("rest.discountIn")}<select value={discount.kind} onChange={(e) => setDiscount({ ...discount, kind: e.target.value })}><option value="percent">%</option><option value="amount">{t("rest.birr")}</option></select></label>
            {Number(discount.value) > 0 && <label>{t("rest.reason")}<input maxLength={200} required value={discount.reason} placeholder={t("rest.discountExample")} onChange={(e) => setDiscount({ ...discount, reason: e.target.value })} /></label>}
          </div>}
          {preview.isError && chosen.length > 0 && <MessageStrip tone="negative">{preview.error.message}</MessageStrip>}
          <p className="pay-total"><span>{t("rest.toPay")}</span><strong>{chosen.length ? birr(total) : birr(0)}</strong></p>

          {rows.map((r) => {
            const amount = payments.find((x) => x.key === r.key)!;
            return <div key={r.key} className="rest-bar">
              <label>{t("rest.payWith")}<select value={r.method} onChange={(e) => set(r.key, { method: e.target.value as PaymentMethod })}>{PAYMENT_METHODS.map((m) => <option key={m} value={m}>{t(`rest.method.${m}`)}</option>)}</select></label>
              <label>{t("fields.amount")}<input type="number" inputMode="decimal" min="0.01" step="0.01" value={r.amount} placeholder={amount.amount} onChange={(e) => set(r.key, { amount: e.target.value })} /></label>
              {r.method === "Cash" && <label>{t("rest.received")}<input type="number" inputMode="decimal" min={amount.amount || 0} step="0.01" value={r.tendered} onChange={(e) => set(r.key, { tendered: e.target.value })} /></label>}
              {change(amount) > 0 && <span className="pay-change">{t("rest.change")}: <strong>{birr(change(amount))}</strong></span>}
              {(needsTransaction(r.method) || r.method === "Card") && <label>{t("rest.transaction")}<input maxLength={60} required={needsTransaction(r.method)} autoComplete="off" value={r.transactionNumber} onChange={(e) => set(r.key, { transactionNumber: e.target.value })} /></label>}
              {rows.length > 1 && <button type="button" className="secondary" onClick={() => setRows(rows.filter((x) => x.key !== r.key))}>{t("ui.remove")}</button>}
            </div>;
          })}
          <div className="rest-bar">
            <button type="button" className="secondary" onClick={() => setRows([...rows, newRow()])}>+ {t("rest.anotherPayment")}</button>
            {order.guests > 1 && order.guests <= 20 && total > 0 && <button type="button" className="secondary" onClick={() => setRows(shares(total, order.guests).map((a) => newRow(String(a))))}>{t("rest.splitEqually", { count: order.guests })}</button>}
            {ready && rest !== 0 && <span className="pay-change">{t(rest > 0 ? "rest.stillMissing" : "rest.tooMuch", { amount: birr(Math.abs(rest)) })}</span>}
          </div>
          {rows.some((r) => needsTransaction(r.method)) && <p className="muted small">{t("rest.transactionHint")}</p>}

          <div className="rest-bar">
            {customers.length > 0 && <label>{t("rest.customer")}<select value={buyer.customerId} required={rows.some((r) => r.method === "Credit")} onChange={(e) => setBuyer({ customerId: e.target.value, name: "", tin: "" })}>
              <option value="">{t("rest.walkIn")}</option>{customers.map((p) => <option key={p.id} value={p.id}>{p.name}{p.tin ? ` · ${p.tin}` : ""}</option>)}</select></label>}
            {!buyer.customerId && <><label>{t("rest.buyerName")}<input maxLength={140} required={!!buyer.tin} value={buyer.name} onChange={(e) => setBuyer({ ...buyer, name: e.target.value })} /></label>
              <label>{t("rest.buyerTin")}<input inputMode="numeric" maxLength={13} value={buyer.tin} placeholder="0012345678" onChange={(e) => setBuyer({ ...buyer, tin: e.target.value })} /></label></>}
            <label>{t("rest.fiscalReceipt")}<input maxLength={40} value={fiscal} autoComplete="off" onChange={(e) => setFiscal(e.target.value)} /></label>
          </div>
          <p className="muted small">{t("rest.fiscalHint")}</p>
        </fieldset>
        {pay.isError && <MessageStrip tone="negative">{unsure ? t("rest.payUnsure") : pay.error.message}</MessageStrip>}
      </form>
    </Dialog>
  );
}
