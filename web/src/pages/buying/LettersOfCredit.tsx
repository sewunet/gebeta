import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useBankAccounts } from "../../lib/queries";
import { rightsOn, type LetterOfCreditDto, type PurchaseOrderDto, type StockEntryDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";

const KINDS = ["Freight", "Insurance", "CustomsDuty", "ExciseTax", "Surtax", "ClearingAndForwarding", "BankCharges", "InlandTransport", "Other", "ImportVat", "CustomsWithholding", "Margin"] as const;
const TONE: Record<string, Tone> = { Open: "information", Closed: "positive", Cancelled: "neutral" };

/** Import letters of credit: FOB, CIF and landed value, the import costs as they are paid, and closing the LC on the goods received. */
export function LettersOfCredit() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const bankAccounts = useBankAccounts();
  const [status, setStatus] = useState("Open");
  const [opening, setOpening] = useState(false);
  const [openId, setOpenId] = useState<string | null>(null);
  const [step, setStep] = useState<"cost" | "close" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "buying.lc");
  const list = useQuery({ queryKey: ["letters-of-credit", company?.id],
    queryFn: () => api<LetterOfCreditDto[]>(`/api/buying/letters-of-credit?companyId=${company!.id}`), enabled: !!company });
  const orders = useQuery({ queryKey: ["purchase-orders", "for-lc", company?.id],
    queryFn: () => api<PurchaseOrderDto[]>(`/api/buying/purchase-orders?companyId=${company!.id}&from=2000-01-01&to=2100-12-31`), enabled: !!company && opening });
  const lc = list.data?.find((x) => x.id === openId);
  const receipts = useQuery({ queryKey: ["stock-entries", "receipts-for", lc?.orderNumber],
    queryFn: () => api<StockEntryDto[]>(`/api/stock/entries?companyId=${company!.id}&from=2000-01-01&to=2100-12-31`),
    enabled: !!company && step === "close", select: (entries) => entries.filter((e) => e.purpose === "Receipt" && e.status === "Submitted" && e.reference === lc?.orderNumber) });
  const done = (x: LetterOfCreditDto, message?: string) => {
    setStep(null); setNotice(message ?? `LC ${x.number}`);
    void queryClient.invalidateQueries({ queryKey: ["letters-of-credit"] });
  };
  const open = useMutation({ mutationFn: (body: object) => post<LetterOfCreditDto>("/api/buying/letters-of-credit", body),
    onSuccess: (x) => { setOpening(false); done(x); setOpenId(x.id); } });
  const addCost = useMutation({ mutationFn: (body: object) => post<LetterOfCreditDto>(`/api/buying/letters-of-credit/${openId}/costs`, body), onSuccess: (x) => done(x) });
  const removeCost = useMutation({ mutationFn: (costId: string) => api<LetterOfCreditDto>(`/api/buying/letters-of-credit/${openId}/costs/${costId}`, { method: "DELETE" }), onSuccess: (x) => done(x) });
  const close = useMutation({ mutationFn: (body: object) => post<LetterOfCreditDto>(`/api/buying/letters-of-credit/${openId}/close`, body),
    onSuccess: (x) => done(x, t("lc.closed", { number: x.number, amount: formatMoney(x.landedCosts) })) });
  const cancel = useMutation({ mutationFn: () => post<LetterOfCreditDto>(`/api/buying/letters-of-credit/${openId}/cancel`), onSuccess: (x) => done(x) });
  const rows = useMemo(() => (list.data ?? []).filter((x) => !status || x.status === status), [list.data, status]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const error = addCost.error ?? removeCost.error ?? close.error ?? cancel.error;
  const payAccounts = <>
    <option value="1110">1110 · {t("claims.cash")}</option>
    {bankAccounts.data?.length
      ? bankAccounts.data.map((b) => <option key={b.id} value={b.ledgerAccountCode}>{b.ledgerAccountCode} · {b.bankName} · {b.name}</option>)
      : <option value="1120">1120 · {t("claims.bank")}</option>}
  </>;

  return (
    <>
      <ListReport
        title={t("nav.lettersOfCredit")}
        filters={<FilterBar><FilterField label={t("fields.status")}>
          <select value={status} onChange={(e) => setStatus(e.target.value)}><option value="">{t("ui.all")}</option>
            {["Open", "Closed", "Cancelled"].map((s) => <option key={s} value={s}>{t(`lc.status.${s}`)}</option>)}</select>
        </FilterField></FilterBar>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {!company.isImporter && <MessageStrip tone="critical">{t("lc.notImporter")}</MessageStrip>}
        </>}
        tableTitle={t("nav.lettersOfCredit")}
        count={rows.length}
        toolbar={may.create && company.isImporter && <button onClick={() => setOpening(true)}>{t("lc.open")}</button>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("lc.number")}</th><th>{t("inv.supplier")}</th><th>{t("buy.order")}</th><th className="num">{t("lc.amount")}</th>
              <th className="num">{t("lc.cif")}</th><th className="num">{t("lc.landedValue")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => { setStep(null); setOpenId(x.id); }} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("lc.number")} className="mono">{x.number}<div className="muted small">{x.bank}</div></td>
                <td data-label={t("inv.supplier")}>{x.supplierName}</td>
                <td data-label={t("buy.order")} className="mono">{x.orderNumber}</td>
                <td data-label={t("lc.amount")} className="num">{x.currency} {formatMoney(x.foreignAmount)}</td>
                <td data-label={t("lc.cif")} className="num">{formatMoney(x.cifValue)}</td>
                <td data-label={t("lc.landedValue")} className="num strong">{formatMoney(x.landedValue)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={x.expired ? "negative" : TONE[x.status] ?? "neutral"}>{x.expired ? t("lc.expired") : t(`lc.status.${x.status}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={opening} title={t("lc.open")} onClose={() => setOpening(false)}
        footer={<><button type="submit" form="lc-open" disabled={open.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setOpening(false)}>{t("common.cancel")}</button></>}>
        <form id="lc-open" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          open.mutate({ number: f.get("number"), orderId: f.get("orderId"), bank: f.get("bank"), openingDate: f.get("openingDate"), expiryDate: f.get("expiryDate") || null,
            currency: f.get("currency"), foreignAmount: Number(f.get("foreignAmount")), exchangeRate: Number(f.get("exchangeRate")) });
        }}>
          <label>{t("lc.number")}<span className="required" aria-hidden>*</span><input name="number" maxLength={60} required /></label>
          <label>{t("buy.order")}<span className="required" aria-hidden>*</span>
            <select name="orderId" required defaultValue=""><option value="" disabled>—</option>
              {orders.data?.filter((o) => o.status === "Submitted" && o.state !== "Closed" && !list.data?.some((x) => x.orderId === o.id && x.status !== "Cancelled"))
                .map((o) => <option key={o.id} value={o.id}>{o.number} · {o.supplierName} · {formatMoney(o.netTotal)}</option>)}</select>
          </label>
          <label>{t("bank.bank")}<span className="required" aria-hidden>*</span><input name="bank" maxLength={140} required placeholder="Commercial Bank of Ethiopia" /></label>
          <label>{t("lc.openingDate")}<span className="required" aria-hidden>*</span><DateField name="openingDate" defaultValue={todayIso()} required /></label>
          <label>{t("lc.expiryDate")}<DateField name="expiryDate" /></label>
          <label>{t("lc.currency")}<span className="required" aria-hidden>*</span><input name="currency" defaultValue="USD" maxLength={3} required /></label>
          <label>{t("lc.foreignAmount")}<span className="required" aria-hidden>*</span><input type="number" name="foreignAmount" step="0.01" min="0.01" required /></label>
          <label>{t("lc.rate")}<span className="required" aria-hidden>*</span><input type="number" name="exchangeRate" step="0.0001" min="0.0001" required /></label>
          {open.isError && <MessageStrip tone="negative">{open.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!lc} title={lc ? `LC ${lc.number} · ${lc.supplierName}` : ""} onClose={() => { setOpenId(null); setStep(null); }}
        footer={lc && <>
          {lc.status === "Open" && (may.edit || may.cancel) && !step && <>
            {may.edit && <button onClick={() => setStep("cost")}>{t("lc.addCost")}</button>}
            {may.edit && <button className="secondary" onClick={() => setStep("close")}>{t("lc.close")}</button>}
            <More>{may.cancel && lc.costs.length === 0 && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => cancel.mutate()} disabled={cancel.isPending}>{t("cancelDoc.lc")}</button>}</More>
          </>}
          {step && <button className="secondary" onClick={() => setStep(null)}>{t("common.back")}</button>}
        </>}>
        {lc && <>
          <Fields items={[
            { label: t("fields.status"), value: <ObjectStatus tone={lc.expired ? "negative" : TONE[lc.status] ?? "neutral"}>{lc.expired ? t("lc.expired") : t(`lc.status.${lc.status}`)}</ObjectStatus> },
            { label: t("buy.order"), value: <span className="mono">{lc.orderNumber}</span> },
            { label: t("bank.bank"), value: `${lc.bank} · ${date(lc.openingDate)}${lc.expiryDate ? ` – ${date(lc.expiryDate)}` : ""}` },
            { label: t("lc.amount"), value: `${lc.currency} ${formatMoney(lc.foreignAmount)} × ${lc.exchangeRate}` },
            { label: t("lc.fob"), value: formatMoney(lc.fobValue) },
            { label: t("lc.cif"), value: <strong>{formatMoney(lc.cifValue)}</strong> },
            { label: t("lc.landedCosts"), value: formatMoney(lc.landedCosts) },
            { label: t("lc.landedValue"), value: <strong>{formatMoney(lc.landedValue)}</strong> },
            { label: t("lc.taxes"), value: formatMoney(lc.recoverableTaxes), hidden: !lc.recoverableTaxes },
            { label: t("lc.margin"), value: formatMoney(lc.marginDeposited), hidden: !lc.marginDeposited },
            { label: t("lc.closedOn"), value: lc.closedOn && date(lc.closedOn), hidden: !lc.closedOn },
          ]} />
          <p className="muted small">{t("lc.cifHint")}</p>
          {step === "cost" && (
            <form className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
              e.preventDefault();
              const f = new FormData(e.currentTarget);
              addCost.mutate({ date: f.get("date"), kind: f.get("kind"), description: f.get("description") || null, amount: Number(f.get("amount")),
                paidFromAccountCode: f.get("paidFrom"), reference: f.get("reference") || null });
            }}>
              <label>{t("lc.kind")}<select name="kind" defaultValue="Freight">{KINDS.map((k) => <option key={k} value={k}>{t(`lc.kinds.${k}`)}</option>)}</select></label>
              <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} required /></label>
              <label>{t("cash.amount")}<input type="number" name="amount" step="0.01" min="0.01" required /></label>
              <label>{t("claims.paidFrom")}<select name="paidFrom" defaultValue={bankAccounts.data?.[0]?.ledgerAccountCode ?? "1120"}>{payAccounts}</select></label>
              <label>{t("cash.description")}<input name="description" maxLength={200} /></label>
              <label>{t("inv.reference")}<input name="reference" maxLength={60} /></label>
              <div><button type="submit" disabled={addCost.isPending}>{t("common.save")}</button></div>
            </form>
          )}
          {step === "close" && (
            <form className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
              e.preventDefault();
              const f = new FormData(e.currentTarget);
              close.mutate({ receiptId: f.get("receiptId"), date: f.get("date") });
            }}>
              <p className="muted small">{t("lc.closeHint", { amount: formatMoney(lc.landedCosts) })}</p>
              <label>{t("lc.receipt")}<span className="required" aria-hidden>*</span>
                <select name="receiptId" required defaultValue=""><option value="" disabled>—</option>
                  {receipts.data?.map((r) => <option key={r.id} value={r.id}>{r.number} · {date(r.postingDate)} · {formatMoney(r.totalValue)}</option>)}</select>
              </label>
              {receipts.data && !receipts.data.length && <MessageStrip tone="critical">{t("lc.noReceipt", { order: lc.orderNumber })}</MessageStrip>}
              <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} required /></label>
              <div><button type="submit" disabled={close.isPending || !receipts.data?.length}>{t("lc.close")}</button></div>
            </form>
          )}
          <table className="table">
            <thead><tr><th>{t("attendance.date")}</th><th>{t("lc.kind")}</th><th>{t("acc.code")}</th><th className="num">{t("cash.amount")}</th><th /></tr></thead>
            <tbody>{lc.costs.map((c) => (
              <tr key={c.id}><td>{date(c.date)}</td>
                <td>{t(`lc.kinds.${c.kind}`)}{c.description && <div className="muted small">{c.description}</div>}{!c.landed && <div className="muted small">{t("lc.notLanded")}</div>}</td>
                <td className="mono">{c.accountCode} ← {c.paidFromAccountCode}</td><td className="num">{formatMoney(c.amount)}</td>
                <td className="actions">{lc.status === "Open" && may.edit &&
                  <button className="link-button" onClick={() => removeCost.mutate(c.id)} disabled={removeCost.isPending}>{t("ui.remove")}</button>}</td></tr>
            ))}</tbody>
          </table>
          {error && <MessageStrip tone="negative">{error.message}</MessageStrip>}
        </>}
      </Dialog>
    </>
  );
}
