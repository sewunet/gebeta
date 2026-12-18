import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { can, type BillDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { PAYMENT_METHODS, needsTransaction, type PaymentMethod } from "./bill";
import { OutletPicker, birr, clock, useOutlet } from "./outlet";
import { usePaper } from "./paper";
import { Receipt } from "./Receipt";

/** The bills of a business day: receipts again, the number from the sales register machine, and money given back. */
export function Bills() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const { outlet, outlets, choose } = useOutlet();
  const { print, sheet } = usePaper();
  const [day, setDay] = useState("");
  const [dialog, setDialog] = useState<{ bill: BillDto; refund: boolean; key: string } | null>(null);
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
  const start = (bill: BillDto, refund: boolean) => { save.reset(); setMethod((bill.payments[0]?.method as PaymentMethod | undefined) ?? "Cash"); setDialog({ bill, refund, key: crypto.randomUUID() }); };
  const onSubmit = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); save.mutate(new FormData(e.currentTarget)); };
  const sum = (bills.data ?? []).reduce((s, b) => s + b.total - b.refunded, 0);
  return (
    <>
      <div className="no-print">
        <ListReport title={t("nav.restaurantBills")} tableTitle={`${outlet.name} · ${birr(sum)}`} count={bills.data?.length ?? 0}
          filters={<div className="rest-bar"><OutletPicker outlets={outlets.data} outlet={outlet} onChoose={choose} /><label>{t("rest.businessDay")}<input type="date" value={day} onChange={(e) => setDay(e.target.value)} /></label></div>}
          messages={bills.isError && <MessageStrip tone="negative">{bills.error.message}</MessageStrip>}>
          {bills.data?.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("rest.time")}</th><th>{t("rest.cashier")}</th><th>{t("rest.buyer")}</th><th>{t("rest.payWith")}</th><th>{t("rest.fiscalReceipt")}</th><th className="num">{t("common.total")}</th><th>{t("rest.actions")}</th></tr></thead>
              <tbody>{bills.data.map((b) => (
                <tr key={b.id}>
                  <td data-label={t("fields.number")}>{b.number}</td><td data-label={t("rest.time")}>{clock(b.at)}</td><td data-label={t("rest.cashier")}>{b.cashier}</td>
                  <td data-label={t("rest.buyer")}>{b.buyerName ?? "—"}{b.buyerTin && <small className="muted"> {b.buyerTin}</small>}</td>
                  <td data-label={t("rest.payWith")}>{[...new Set(b.payments.filter((p) => p.amount > 0).map((p) => t(`rest.method.${p.method}`)))].join(", ") || "—"}</td>
                  <td data-label={t("rest.fiscalReceipt")}>{b.fiscalReceiptNumber ?? <ObjectStatus tone="critical">{t("rest.notTyped")}</ObjectStatus>}</td>
                  <td data-label={t("common.total")} className="num">{birr(b.total)}{b.refunded > 0 && <small className="muted"> {t("rest.refunded")} {birr(b.refunded)}</small>}</td>
                  <td data-label={t("rest.actions")}><button type="button" className="secondary" onClick={() => print(<Receipt outlet={outlet} bill={b} />)}>{t("rest.print")}</button>{" "}
                    <button type="button" className="secondary" onClick={() => start(b, false)}>{t("rest.fiscalReceipt")}</button>
                    {can(me, "restaurant.bills.refund") && b.refunded < b.total && <> <button type="button" className="secondary" onClick={() => start(b, true)}>{t("rest.refund")}</button></>}</td>
                </tr>))}</tbody>
            </table>
          ) : <div className="empty">{bills.isPending ? t("common.loading") : t("rest.noBills")}</div>}
        </ListReport>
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
