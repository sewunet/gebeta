import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Hash, Printer, Undo2 } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { can, type BillDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { PAYMENT_METHODS, needsTransaction, type PaymentMethod } from "./bill";
import { OutletPicker, birr, clock, useOutlet } from "./outlet";
import { usePaper } from "./paper";
import { Receipt } from "./Receipt";
import { DateField } from "../../app/DateField";

/** The bills of a business day: receipts again, the number from the sales register machine, and money given back. In the till (`embedded`) they are rows to tap. */
export function Bills({ embedded }: { embedded?: boolean }) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const { outlet, outlets, choose } = useOutlet();
  const { print, sheet } = usePaper();
  const [day, setDay] = useState("");
  const [dialog, setDialog] = useState<{ bill: BillDto; refund: boolean; key: string } | null>(null);
  const [untyped, setUntyped] = useState(false);
  const [method, setMethod] = useState<PaymentMethod>("Cash");
  const bills = useQuery({ queryKey: ["restaurant-bills", outlet?.id, day], queryFn: () => api<BillDto[]>(`/api/restaurant/outlets/${outlet!.id}/bills${day ? `?day=${day}` : ""}`), enabled: !!outlet });
  const save = useMutation({
    mutationFn: (f: FormData) => {
      const url = `/api/restaurant/bills/${dialog!.bill.id}`;
      return dialog!.refund ? post<BillDto>(`${url}/refund`, { key: dialog!.key, method, amount: Number(f.get("amount")), transactionNumber: f.get("transaction") || null, reason: f.get("reason") })
        : put<BillDto>(`${url}/fiscal-receipt`, { number: f.get("number") || null });
    },
    onSuccess: () => { setDialog(null); void queryClient.invalidateQueries({ queryKey: ["restaurant-bills"] }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (!outlet) return <p>{outlets.isPending ? t("common.loading") : t("rest.noOutlets")}</p>;
  const paidWith = (b: BillDto) => [...new Set(b.payments.filter((p) => p.amount > 0).map((p) => t(`rest.method.${p.method}`)))].join(", ") || "—";
  const start = (bill: BillDto, refund: boolean) => { save.reset(); setMethod((bill.payments[0]?.method as PaymentMethod | undefined) ?? "Cash"); setDialog({ bill, refund, key: crypto.randomUUID() }); };
  const onSubmit = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate(new FormData(e.currentTarget)); };
  const sum = (bills.data ?? []).reduce((s, b) => s + b.total - b.refunded, 0);
  return (
    <>
      <div className="no-print">
        {embedded ? <section className="pos-bills">
          <header><p><span>{t("nav.restaurantBills")} · {bills.data?.length ?? 0}</span><strong>{birr(sum)}</strong></p>
            <button type="button" className="chip" aria-pressed={untyped} onClick={() => setUntyped(!untyped)}>{t("pos.noFiscal")} <b>{bills.data?.filter((b) => !b.fiscalReceiptNumber).length ?? 0}</b></button>
            <label>{t("rest.businessDay")}<DateField value={day} onChange={(e) => setDay(e.target.value)} /></label></header>
          {bills.isError && <MessageStrip tone="negative">{bills.error.message}</MessageStrip>}
          <ul>{bills.data?.filter((b) => !untyped || !b.fiscalReceiptNumber).map((b) => (
            <li key={b.id}><time>{clock(b.at)}</time>
              <div><strong>{b.number.split("-").pop()}{b.buyerName && ` · ${b.buyerName}`}</strong><small>{paidWith(b)} · {b.cashier}</small></div>
              <p><strong>{birr(b.total)}</strong>{b.refunded > 0 && <small>{t("rest.refunded")} {birr(b.refunded)}</small>}</p>
              <div className="do"><button type="button" className={b.fiscalReceiptNumber ? "" : "todo"} aria-label={`${t("rest.fiscalReceipt")}: ${b.fiscalReceiptNumber ?? t("rest.notTyped")}`} onClick={() => start(b, false)}><Hash size={18} aria-hidden="true" />{b.fiscalReceiptNumber ?? t("rest.fiscalReceipt")}</button>
                <button type="button" aria-label={`${t("rest.print")}: ${b.number}`} title={t("rest.print")} onClick={() => print(<Receipt outlet={outlet} bill={b} />)}><Printer size={20} aria-hidden="true" /></button>
                {can(me, "restaurant.bills.refund") && b.refunded < b.total && <button type="button" onClick={() => start(b, true)}><Undo2 size={18} aria-hidden="true" />{t("rest.refund")}</button>}</div></li>))}</ul>
          {!bills.data?.length && <p className="screen-empty">{bills.isPending ? t("common.loading") : t("rest.noBills")}</p>}
        </section> : <ListReport title={t("nav.restaurantBills")} tableTitle={`${outlet.name} · ${birr(sum)}`} count={bills.data?.length ?? 0}
          filters={<div className="rest-bar"><OutletPicker outlets={outlets.data} outlet={outlet} onChoose={choose} /><label>{t("rest.businessDay")}<DateField value={day} onChange={(e) => setDay(e.target.value)} /></label></div>}
          messages={bills.isError && <MessageStrip tone="negative">{bills.error.message}</MessageStrip>}>
          {bills.data?.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("rest.time")}</th><th>{t("rest.cashier")}</th><th>{t("rest.buyer")}</th><th>{t("rest.payWith")}</th><th>{t("rest.fiscalReceipt")}</th><th className="num">{t("common.total")}</th><th>{t("rest.actions")}</th></tr></thead>
              <tbody>{bills.data.map((b) => (
                <tr key={b.id}>
                  <td data-label={t("fields.number")}>{b.number}</td><td data-label={t("rest.time")}>{clock(b.at)}</td><td data-label={t("rest.cashier")}>{b.cashier}</td>
                  <td data-label={t("rest.buyer")}>{b.buyerName ?? "—"}{b.buyerTin && <small className="muted"> {b.buyerTin}</small>}</td>
                  <td data-label={t("rest.payWith")}>{paidWith(b)}</td>
                  <td data-label={t("rest.fiscalReceipt")}>{b.fiscalReceiptNumber ?? <ObjectStatus tone="critical">{t("rest.notTyped")}</ObjectStatus>}</td>
                  <td data-label={t("common.total")} className="num">{birr(b.total)}{b.refunded > 0 && <small className="muted"> {t("rest.refunded")} {birr(b.refunded)}</small>}</td>
                  <td data-label={t("rest.actions")}><button type="button" className="secondary" onClick={() => print(<Receipt outlet={outlet} bill={b} />)}>{t("rest.print")}</button>{" "}
                    <button type="button" className="secondary" onClick={() => start(b, false)}>{t("rest.fiscalReceipt")}</button>
                    {can(me, "restaurant.bills.refund") && b.refunded < b.total && <> <button type="button" className="secondary" onClick={() => start(b, true)}>{t("rest.refund")}</button></>}</td>
                </tr>))}</tbody>
            </table>
          ) : <div className="empty">{bills.isPending ? t("common.loading") : t("rest.noBills")}</div>}
        </ListReport>}
        <Dialog open={!!dialog} title={dialog ? `${t(dialog.refund ? "rest.refund" : "rest.fiscalReceipt")} · ${dialog.bill.number}` : ""} onClose={() => setDialog(null)}
          footer={<><button type="submit" form="bill" disabled={save.isPending}>{t("ui.confirm")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
          {dialog && <form id="bill" className="dialog-form" onSubmit={onSubmit}>
            {dialog.refund ? <>
              <label>{t("rest.payWith")}<select value={method} onChange={(e) => setMethod(e.target.value as PaymentMethod)}>{PAYMENT_METHODS.filter((m) => m !== "Credit" || dialog.bill.payments.some((p) => p.method === "Credit")).map((m) => <option key={m} value={m}>{t(`rest.method.${m}`)}</option>)}</select></label>
              <label>{t("fields.amount")}<input name="amount" type="number" inputMode="decimal" min="0.01" max={Math.round((dialog.bill.total - dialog.bill.refunded) * 100) / 100} step="0.01" required defaultValue={Math.round((dialog.bill.total - dialog.bill.refunded) * 100) / 100} /></label>
              {needsTransaction(method) && <label>{t("rest.transaction")}<input name="transaction" maxLength={60} /></label>}
              <label>{t("rest.reason")}<input name="reason" maxLength={200} required /></label>
              <p className="muted small">{t("rest.refundHint")}</p></>
              : <label>{t("rest.fiscalReceipt")}<input name="number" maxLength={40} defaultValue={dialog.bill.fiscalReceiptNumber ?? ""} autoComplete="off" /></label>}
            {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
          </form>}
        </Dialog>
      </div>
      {sheet}
    </>
  );
}
