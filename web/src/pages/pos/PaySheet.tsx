import { useEffect, useRef, useState } from "react";
import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { ArrowLeft, Banknote, CreditCard, Landmark, NotebookPen, Smartphone, X } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { ApiError, api, post } from "../../lib/api";
import { useParties } from "../../lib/queries";
import { can, type BillDto, type OrderDto, type ShiftDto } from "../../lib/types";
import { MessageStrip } from "../../ui/fiori";
import { PAYMENT_METHODS, change, missing, needsTransaction, settled, shares, unbilled, type PaymentMethod, type PaymentRow } from "../restaurant/bill";
import { birr, useDishName } from "../restaurant/outlet";
import { Keypad, Stepper } from "./Keypad";
import { amountText, cashOffers } from "./pos";

const ICONS = { Cash: Banknote, Telebirr: Smartphone, CbeBirr: Smartphone, Card: CreditCard, BankTransfer: Landmark, Credit: NotebookPen } as const;
const newRow = (amount = ""): PaymentRow => ({ key: crypto.randomUUID(), method: "Cash", amount, transactionNumber: "", tendered: "" });

/** A payment on its way: kept until an answer comes, also over a reload, so that it is sent again as it was and never taken twice. */
type Sent = { id: string; total: number; body: object };
const place = (order: string) => `gebeta.pay.${order}`;
const readSent = (order: string): Sent | undefined => { try { return (JSON.parse(sessionStorage.getItem(place(order)) ?? "null") as Sent | null) ?? undefined; } catch { return undefined; } };

/** Takes payment for an order or some of its dishes: what is paid on the left, how on the right, over the whole screen. */
export function PaySheet({ order, title, onClose, onPaid }: { order: OrderDto; title: string; onClose: () => void; onPaid: (b: BillDto) => void }) {
  const { t } = useTranslation();
  const { me } = useSession();
  const nameOf = useDishName();
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => { if (!ref.current!.open) ref.current!.showModal(); }, []);
  const [sent, setSent] = useState(() => readSent(order.id));
  const [amounts, setAmounts] = useState<Record<string, number>>({});
  const [splitting, setSplitting] = useState(false);
  const [discount, setDiscount] = useState({ kind: "percent", value: "", reason: "" });
  const [buyer, setBuyer] = useState({ customerId: "", name: "", tin: "" });
  const [fiscal, setFiscal] = useState("");
  const [rows, setRows] = useState<PaymentRow[]>(() => [newRow()]);
  const [active, setActive] = useState<{ key: string; field: "amount" | "tendered" }>(() => ({ key: rows[0]!.key, field: "tendered" }));
  const parties = useParties();
  const shifts = useQuery({ queryKey: ["shifts", order.outletId], queryFn: () => api<ShiftDto[]>(`/api/restaurant/outlets/${order.outletId}/shifts`) });
  const noShift = shifts.data && !shifts.data.some((s) => s.isOpen && s.cashier === me.username);
  const lines = order.lines.filter((l) => unbilled(l) > 0);
  const chosen = splitting ? lines.map((l) => ({ lineId: l.id, quantity: amounts[l.id] ?? 0 })).filter((l) => l.quantity > 0)
    : lines.map((l) => ({ lineId: l.id, quantity: unbilled(l) })); // named one by one, so that a dish added meanwhile is not paid unseen
  const off = Number(discount.value) > 0 ? { [discount.kind === "percent" ? "discountPercent" : "discountAmount"]: Number(discount.value) } : {};
  const what = { orderId: order.id, lines: chosen, ...off };
  const preview = useQuery({
    queryKey: ["bill-preview", what], queryFn: () => post<BillDto>("/api/restaurant/bills/preview", what), enabled: chosen.length > 0 && !sent, placeholderData: keepPreviousData, retry: false, gcTime: 0,
  });
  const forget = () => { sessionStorage.removeItem(place(order.id)); setSent(undefined); };
  const pay = useMutation({
    mutationFn: (s: Sent) => post<BillDto>("/api/restaurant/bills", s.body),
    onSuccess: (bill) => { forget(); onPaid(bill); },
    onError: (e) => { if (e instanceof ApiError && e.status < 500) forget(); },
  });
  const unsure = !!sent && !pay.isPending;
  const locked = pay.isPending || unsure;
  const ready = chosen.length > 0 && preview.data && !preview.isPlaceholderData && !preview.isError;
  const total = sent?.total ?? (chosen.length ? preview.data?.total ?? 0 : 0);
  const payments = settled(total, rows);
  const rest = missing(total, payments);
  const customers = parties.data?.filter((p) => p.type !== "Supplier") ?? [];
  const onCredit = rows.some((r) => r.method === "Credit");
  const set = (key: string, patch: Partial<PaymentRow>) => setRows(rows.map((r) => (r.key === key ? { ...r, ...patch } : r)));
  const row = rows.find((r) => r.key === active.key) ?? rows[0]!;
  const amountOf = (r: PaymentRow) => payments.find((x) => x.key === r.key)!;
  const problem = noShift ? t("rest.needShift") : splitting && chosen.length === 0 ? t("pos.chooseDishes") : Number(discount.value) > 0 && !discount.reason.trim() ? t("pos.whyDiscount")
    : rest !== 0 && ready ? t(rest > 0 ? "rest.stillMissing" : "rest.tooMuch", { amount: birr(Math.abs(rest)) })
    : payments.some((r) => change(r) < 0) ? t("pos.tooLittle") : payments.some((r) => needsTransaction(r.method) && !r.transactionNumber.trim()) ? t("pos.typeTransaction")
    : onCredit && !buyer.customerId ? t("pos.chooseCustomer") : buyer.tin && !buyer.name.trim() ? t("pos.nameWithTin") : undefined;
  const choose = (method: PaymentMethod) => { set(row.key, { method, tendered: "" }); setActive({ key: row.key, field: method === "Cash" ? "tendered" : "amount" }); };
  const focus = (key: string, field: "amount" | "tendered") => setActive({ key, field });
  const onPay = () => {
    if (pay.isPending) return;
    if (sent) { pay.mutate(sent); return; }
    if (!ready || problem) return;
    const id = crypto.randomUUID();
    const s: Sent = { id, total, body: {
      id, ...what, discountReason: discount.reason || null, fiscalReceiptNumber: fiscal || null,
      buyer: buyer.customerId ? { customerId: buyer.customerId } : buyer.name || buyer.tin ? { name: buyer.name, tin: buyer.tin || null } : null,
      payments: total === 0 ? [] : payments.map((r) => ({ method: r.method, amount: Number(r.amount), transactionNumber: r.method === "Cash" || r.method === "Credit" ? null : r.transactionNumber.trim() || null,
        tendered: r.method === "Cash" && r.tendered !== "" ? Number(r.tendered) : null })),
    } };
    sessionStorage.setItem(place(order.id), JSON.stringify(s));
    setSent(s);
    pay.mutate(s);
  };
  const field = (r: PaymentRow, name: "amount" | "tendered", label: string, placeholder: string) => (
    <label className={active.key === r.key && active.field === name ? "active" : ""}>{label}<input inputMode="none" autoComplete="off" value={r[name]} placeholder={placeholder} onFocus={() => focus(r.key, name)}
      onChange={(e) => { const v = amountText(e.target.value); if (v !== undefined) set(r.key, { [name]: v }); }} /></label>);
  const back = payments.reduce((sum, r) => sum + Math.max(0, change(r)), 0);

  return (
    <dialog ref={ref} className="pos-pay" aria-label={t("rest.pay")} onCancel={(e) => { e.preventDefault(); if (!locked) onClose(); }} onClose={() => { if (locked) ref.current?.showModal(); else onClose(); }}>
      <header><button type="button" className="pos-back" disabled={locked} aria-label={t("common.back")} onClick={onClose}><ArrowLeft size={22} aria-hidden="true" /></button><h2>{t("rest.pay")} · {title}</h2><span>{order.number}</span></header>
      <div className="pos-pay-main">
        <fieldset className="pos-what" disabled={locked}>
          <div className="pos-segments" role="group" aria-label={t("pos.whatToPay")}><button type="button" aria-pressed={!splitting} onClick={() => setSplitting(false)}>{t("pos.wholeBill")}</button>
            <button type="button" aria-pressed={splitting} onClick={() => { setSplitting(true); setAmounts({}); }}>{t("pos.someDishes")}</button></div>
          <ul className="pos-lines">{lines.map((l) => {
            const left = unbilled(l), value = amounts[l.id] ?? 0;
            return <li key={l.id}><b>{left}</b><span>{nameOf(l)}</span>{splitting ? <><button type="button" className="chip" aria-pressed={value === left} onClick={() => setAmounts({ ...amounts, [l.id]: value === left ? 0 : left })}>{t("ui.all")}</button>
              <Stepper value={value} min={0} max={left} label={nameOf(l)} onChange={(v) => setAmounts({ ...amounts, [l.id]: v })} /></> : <span className="num">{birr(l.quantity === left ? l.amount : (l.amount * left) / l.quantity)}</span>}</li>;
          })}</ul>
          {preview.data && chosen.length > 0 && !sent && <dl>
            {preview.data.discount > 0 && <div><dt>{t("rest.discount")}</dt><dd>−{birr(preview.data.discount)}</dd></div>}
            <div><dt>{t("rest.net")}</dt><dd>{birr(preview.data.net - preview.data.packaging)}</dd></div>
            {preview.data.packaging > 0 && <div><dt>{t("rest.packaging")}</dt><dd>{birr(preview.data.packaging)}</dd></div>}
            {preview.data.serviceCharge > 0 && <div><dt>{t("rest.charge")}</dt><dd>{birr(preview.data.serviceCharge)}</dd></div>}
            {preview.data.tax > 0 && <div><dt>{t(`rest.taxName.${preview.data.taxName}`, { percent: preview.data.taxPercent })}</dt><dd>{birr(preview.data.tax)}</dd></div>}</dl>}
          {can(me, "restaurant.bills.discount") && <details open={Number(discount.value) > 0 || undefined}><summary>{t("rest.discount")}</summary><div className="pos-fields">
            <label>{t("rest.discount")}<input inputMode="decimal" autoComplete="off" value={discount.value} onChange={(e) => { const v = amountText(e.target.value); if (v !== undefined && (discount.kind !== "percent" || Number(v) <= 100)) setDiscount({ ...discount, value: v }); }} /></label>
            <div className="pos-segments" role="group" aria-label={t("rest.discountIn")}>{["percent", "amount"].map((k) => <button key={k} type="button" aria-pressed={discount.kind === k} onClick={() => setDiscount({ ...discount, kind: k, value: "" })}>{k === "percent" ? "%" : t("rest.birr")}</button>)}</div>
            <label className="full">{t("rest.reason")}<input maxLength={200} value={discount.reason} placeholder={t("rest.discountExample")} onChange={(e) => setDiscount({ ...discount, reason: e.target.value })} /></label></div></details>}
          <details open={onCredit || undefined}><summary>{t("pos.buyerAndReceipt")}</summary><div className="pos-fields">
            {customers.length > 0 && <label className="full">{t("rest.customer")}<select value={buyer.customerId} onChange={(e) => setBuyer({ customerId: e.target.value, name: "", tin: "" })}><option value="">{t("rest.walkIn")}</option>
              {customers.map((p) => <option key={p.id} value={p.id}>{p.name}{p.tin ? ` · ${p.tin}` : ""}</option>)}</select></label>}
            {!buyer.customerId && <><label>{t("rest.buyerName")}<input maxLength={140} value={buyer.name} onChange={(e) => setBuyer({ ...buyer, name: e.target.value })} /></label>
              <label>{t("rest.buyerTin")}<input inputMode="numeric" maxLength={13} value={buyer.tin} placeholder="0012345678" onChange={(e) => setBuyer({ ...buyer, tin: e.target.value })} /></label></>}
            <label className="full">{t("rest.fiscalReceipt")}<input maxLength={40} autoComplete="off" value={fiscal} onChange={(e) => setFiscal(e.target.value)} /></label></div></details>
        </fieldset>

        <section className="pos-how">
          <p className="pos-sum"><span>{t("rest.toPay")}</span><strong>{birr(total)}</strong></p>
          {preview.isError && chosen.length > 0 && <MessageStrip tone="negative">{preview.error.message}</MessageStrip>}
          <fieldset disabled={locked}>
            {rows.length > 1 && <ol className="pos-rows">{rows.map((r) => <li key={r.key} className={r === row ? "active" : ""}><button type="button" aria-pressed={r === row} onClick={() => focus(r.key, r.method === "Cash" ? "tendered" : "amount")}>{t(`rest.method.${r.method}`)}<b>{amountOf(r).amount ? birr(Number(amountOf(r).amount)) : "—"}</b></button>
              <button type="button" aria-label={`${t("ui.remove")}: ${t(`rest.method.${r.method}`)}`} onClick={() => { const left = rows.filter((x) => x.key !== r.key); setRows(left.length === 1 ? [{ ...left[0]!, amount: "" }] : left); focus(left[0]!.key, left[0]!.method === "Cash" ? "tendered" : "amount"); }}><X size={18} aria-hidden="true" /></button></li>)}</ol>}
            <div className="pos-split"><button type="button" className="chip" onClick={() => { const r = newRow(); setRows([...settled(total, rows).map((x) => (x.key === row.key && rows.length === 1 && row.amount === "" ? { ...x, amount: "" } : x)), r]); focus(row.key, "amount"); }}>+ {t("rest.anotherPayment")}</button>
              {order.guests > 1 && order.guests <= 20 && total > 0 && <button type="button" className="chip" onClick={() => { const split = shares(total, order.guests).map((a) => newRow(String(a))); setRows(split); focus(split[0]!.key, "tendered"); }}>{t("rest.splitEqually", { count: order.guests })}</button>}</div>
            <div className="pos-methods" role="group" aria-label={t("rest.payWith")}>{PAYMENT_METHODS.map((m) => { const Icon = ICONS[m]; return <button key={m} type="button" aria-pressed={row.method === m} onClick={() => choose(m)}><Icon size={24} aria-hidden="true" />{t(`rest.method.${m}`)}</button>; })}</div>
            <div className={`pos-entry ${rows.length > 1 ? "" : "single"}`}>
              {rows.length > 1 && field(row, "amount", t("fields.amount"), amountOf(row).amount ? birr(Number(amountOf(row).amount)) : "0.00")}
              {row.method === "Cash" && field(row, "tendered", t("rest.received"), t("pos.exact"))}
              {(needsTransaction(row.method) || row.method === "Card") && <label className="full">{t("rest.transaction")}<input maxLength={60} autoComplete="off" autoCapitalize="characters" value={row.transactionNumber} onChange={(e) => set(row.key, { transactionNumber: e.target.value })} /></label>}
            </div>
            {needsTransaction(row.method) && <p className="muted">{t("rest.transactionHint")}</p>}
            {row.method === "Cash" && <div className="pos-offers">{cashOffers(Number(amountOf(row).amount)).map((n, i) => <button key={n} type="button" onClick={() => { set(row.key, { tendered: String(n) }); focus(row.key, "tendered"); }}>{i === 0 ? t("pos.exact") : n.toLocaleString("en-US")}</button>)}</div>}
            {(rows.length > 1 || row.method === "Cash") && <Keypad disabled={locked} value={row[active.field]} onChange={(v) => set(row.key, { [active.field]: v })} />}
          </fieldset>
        </section>
      </div>
      <footer>
        {unsure ? <MessageStrip tone="negative">{t("rest.payUnsure")}</MessageStrip> : pay.isError && <MessageStrip tone="negative">{pay.error.message}</MessageStrip>}
        {back > 0 && !problem && <p className="pos-back-money"><span>{t("rest.change")}</span><strong>{birr(back)}</strong></p>}
        <button type="button" className="pos-pay-now" disabled={pay.isPending || (!unsure && (!ready || !!problem))} onClick={onPay}>{unsure ? t("rest.sendAgain") : problem ?? <>{t("pos.takeMoney")} <b>{birr(total)}</b></>}</button>
      </footer>
    </dialog>
  );
}
