import { useState, type FormEvent } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Qty } from "../../../app/Units";
import { written } from "../../../lib/units";
import { useSession } from "../../../app/context";
import { api, post, put } from "../../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../../lib/ethiopian";
import { can, type EmployeeAdvanceDto, type InvoiceDto, type InvoiceMatchDto, type PaymentDto } from "../../../lib/types";
import { CreditWarning } from "../../../app/credit";
import { RepeatDialog } from "../../../app/recurring";
import { Dialog, Fields, MessageStrip, More, ObjectPage, ObjectStatus, PageLoading } from "../../../ui/fiori";
import { documentSteps } from "../../../lib/lifecycle";
import { AmendmentNotes, LifecycleActions } from "../../../app/Lifecycle";
import { paymentState, useInvoiceRefresh } from "./shared";
import { useBankAccounts } from "../../../lib/queries";
import { historySection } from "../../../app/history";
import { attachmentsSection } from "../../../app/attachments";
import { relatedSection } from "../../../app/related";
import { DateField } from "../../../app/DateField";

/** Object page of one invoice: header with key figures and actions, then General, Lines, Taxes and Payments. */
export function InvoiceDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const { id } = useParams({ from: "/accounting/invoices/$id" });
  const [dialog, setDialog] = useState<"pay" | "return" | "repeat" | "seller" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const refresh = useInvoiceRefresh();
  const bankAccounts = useBankAccounts();
  const today = todayIso();
  const invoice = useQuery({ queryKey: ["invoice", id], queryFn: () => api<InvoiceDto>(`/api/accounting/invoices/${id}`) });
  const payments = useQuery({ queryKey: ["invoice", id, "payments"], queryFn: () => api<PaymentDto[]>(`/api/accounting/invoices/${id}/payments`) });
  // A supplier paid by an employee with their advance (HR): paid from 1400 Employee Advances and recorded on the advance.
  const [advanceId, setAdvanceId] = useState("");
  const openAdvances = useQuery({
    queryKey: ["advances", invoice.data?.companyId],
    queryFn: () => api<EmployeeAdvanceDto[]>(`/api/hr/advances?companyId=${invoice.data!.companyId}`),
    enabled: dialog === "pay" && invoice.data?.kind === "Purchase" && can(me, "hr.claims.read"),
    select: (list) => list.filter((a) => a.outstanding > 0),
  });
  const done = (message: string) => { setDialog(null); setNotice(message); refresh(); };
  // A purchase invoice naming an order: checked against the order and the goods received note (three-way match).
  const match = useQuery({
    queryKey: ["invoice", id, "match"],
    queryFn: () => api<InvoiceMatchDto>(`/api/accounting/invoices/${id}/match`),
    enabled: invoice.data?.kind === "Purchase" && !!invoice.data.orderReference && !invoice.data.isReturn,
  });
  const act = useMutation({
    mutationFn: (action: "submit" | "cancel" | "accept") =>
      post<InvoiceDto>(action === "accept" ? `/api/accounting/invoices/${id}/submit?acceptMatchDifferences=true` : `/api/accounting/invoices/${id}/${action}`),
    onSuccess: (inv) => done(t(inv.status === "Cancelled" ? "inv.cancelled" : "inv.submitted", { number: inv.number })),
  });
  const pay = useMutation({ mutationFn: (body: object) => post<PaymentDto>("/api/accounting/payments", body),
    onSuccess: (p) => done(t("inv.paymentSaved", { number: p.number, amount: formatMoney(p.amount) })) });
  const cancelPayment = useMutation({ mutationFn: (paymentId: string) => post<PaymentDto>(`/api/accounting/payments/${paymentId}/cancel`),
    onSuccess: (p) => done(t("inv.paymentCancelled", { number: p.number })) });
  // A draft purchase invoice (made from a recurring template, or before the paper invoice arrived) takes the supplier's invoice number here.
  const supplierNumber = useMutation({ mutationFn: (number: string) => put<InvoiceDto>(`/api/accounting/invoices/${id}/supplier-invoice-number`, { supplierInvoiceNumber: number || null }),
    onSuccess: () => done(t("ui.saved")) });
  // A purchase from a seller without a TIN or invoice: who sold, for the purchase voucher.
  const seller = useMutation({ mutationFn: (body: object) => put<InvoiceDto>(`/api/accounting/invoices/${id}/seller`, body), onSuccess: () => done(t("ui.saved")) });
  const makeReturn = useMutation({ mutationFn: (body: object) => post<InvoiceDto>(`/api/accounting/invoices/${id}/return`, body),
    onSuccess: (note) => { refresh(); void navigate({ to: "/accounting/invoices/$id", params: { id: note.id } }); setDialog(null); } });

  if (invoice.isError) return <MessageStrip tone="negative">{invoice.error.message}</MessageStrip>;
  if (!invoice.data) return <PageLoading />;
  const inv = invoice.data;
  const am = i18n.language === "am";
  const sales = inv.kind === "Sales";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const state = paymentState(inv, today);
  const kind = inv.isReturn ? t(sales ? "inv.creditNote" : "inv.debitNote") : t(sales ? "inv.salesInvoice" : "inv.purchaseInvoice");
  const payable = inv.status === "Submitted" && !inv.isReturn && inv.outstanding > 0;
  const error = act.error ?? cancelPayment.error;

  const onPay = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    pay.mutate({ invoiceId: inv.id, amount: Number(f.get("amount")), postingDate: f.get("postingDate"), reference: f.get("reference") || null,
      bankAccountCode: advanceId ? null : f.get("bankAccountCode") || null, employeeAdvanceId: advanceId || null });
  };
  const onSeller = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    seller.mutate({ name: f.get("name") || null, idNumber: f.get("idNumber") || null, address: f.get("address") || null, phone: f.get("phone") || null });
  };
  const onReturn = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    makeReturn.mutate({
      postingDate: f.get("postingDate"),
      lines: inv.lines.map((l, i) => ({ description: l.description, quantity: Number(f.get(`q${i}`) || 0), rate: l.unitRate ?? l.rate, unit: l.unit ?? null, accountCode: l.accountCode,
        isService: l.isService, vatApplicable: l.vatApplicable })).filter((l) => l.quantity > 0),
    });
  };

  return (
    <>
      <ObjectPage
        breadcrumb={<Link to="/accounting/invoices" search={{ kind: inv.kind }}>{t("nav.invoices")}</Link>}
        title={inv.number ?? t("status.Draft")}
        subtitle={<>{kind} · {can(me, "core.parties.read")
          ? <Link to="/accounting/parties/$id" params={{ id: inv.partyId }}>{inv.partyName}</Link> : inv.partyName}</>}
        status={<ObjectStatus tone={state.tone}>{t(state.key)}</ObjectStatus>}
        steps={documentSteps(t, inv.status, inv.isReturn || inv.isOpening ? {} : { end: { label: t("inv.paid"), reached: inv.status === "Submitted" && inv.outstanding === 0 } })}
        kpis={[
          { label: t("inv.grandTotal"), value: formatMoney(inv.grandTotal) },
          { label: t("inv.payable"), value: formatMoney(inv.payableAmount) },
          ...(inv.isReturn ? [] : [{ label: t("inv.outstanding"), value: formatMoney(inv.outstanding), tone: state.tone === "negative" ? "negative" as const : undefined }]),
          { label: t("inv.dueDate"), value: date(inv.dueDate) },
        ]}
        actions={<>
          {!inv.isReturn && !inv.isOpening && can(me, "accounting.invoices.create") &&
            <Link to="/accounting/invoices/new" search={{ kind: inv.kind, copy: inv.id }} className="button secondary">{t("copy.action")}</Link>}
          {!inv.isReturn && !inv.isOpening && can(me, "accounting.recurring.create") &&
            <button className="secondary" onClick={() => setDialog("repeat")}>{t("recurring.repeat")}</button>}
          <LifecycleActions doc={inv} canWrite={can(me, "accounting.invoices.create")} canEdit={!inv.isReturn && !inv.isOpening && !inv.paidAtTill /* a till sale is corrected at the till */}
            open={(mode) => void navigate({ to: "/accounting/invoices/new", search: { kind: inv.kind, [mode]: inv.id } })}
            deletePath={`/api/accounting/invoices/${inv.id}`} onDeleted={() => { refresh(); void navigate({ to: "/accounting/invoices", search: { kind: inv.kind } }); }} />
          {inv.status === "Draft" && can(me, "accounting.invoices.submit") && (match.data?.result === "Differences"
            ? match.data.canAccept && <button className="danger" onClick={() => act.mutate("accept")} disabled={act.isPending}>{t("match.acceptSubmit")}</button>
            : <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>)}
          {payable && can(me, "accounting.payments.create") && <button onClick={() => setDialog("pay")}>{t(sales ? "inv.receive" : "inv.pay")}</button>}
          {payable && !inv.isOpening && can(me, "accounting.invoices.create") && <button className="secondary" onClick={() => setDialog("return")}>{t(sales ? "inv.creditNote" : "inv.debitNote")}</button>}
          {inv.purchaseVoucherNumber && <Link to="/accounting/invoices/$id/voucher" params={{ id: inv.id }} className="button secondary">{t("voucher.purchase")}</Link>}
          {inv.withholdingReceiptNumber && <Link to="/accounting/invoices/$id/receipt" params={{ id: inv.id }} className="button secondary">{t("receipt.short")}</Link>}
          <More>
            <Link to="/accounting/parties/$id/statement" params={{ id: inv.partyId }} className="button secondary">{t("statement.open")}</Link>
            {inv.status === "Submitted" && (inv.isReturn || inv.outstanding === inv.payableAmount - inv.paidAtTill) && can(me, "accounting.invoices.cancel") &&
            <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.invoice")}</button>}
          </More>
        </>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {error && <MessageStrip tone="negative">{error.message}</MessageStrip>}
          {inv.status === "Draft" && <MessageStrip tone="critical">{t("inv.draftHint")}</MessageStrip>}
          <AmendmentNotes doc={inv} link={(to, number) => <Link to="/accounting/invoices/$id" params={{ id: to }}>{number}</Link>} />
          {match.data?.result === "Differences" && inv.status === "Draft" && (
            <MessageStrip tone="negative">
              {t("match.differs", { order: match.data.orderNumber })} {match.data.problems.join("; ")}.{" "}
              {match.data.canAccept ? t("match.mayAccept") : t("match.askSomeone")}
            </MessageStrip>
          )}
          {match.data?.acceptedBy && <MessageStrip tone="critical">{t("match.accepted", { user: match.data.acceptedBy, at: match.data.acceptedAt ? new Date(match.data.acceptedAt).toLocaleString(am ? "am-ET" : "en-GB") : "" })}</MessageStrip>}
          {inv.status === "Draft" && !sales && !inv.isReturn && can(me, "accounting.invoices.edit") && (
            <form className="inline-form" onSubmit={(e) => { e.preventDefault(); supplierNumber.mutate(String(new FormData(e.currentTarget).get("number") ?? "").trim()); }}>
              <label>{t("inv.supplierInvoiceNumber")} <input name="number" defaultValue={inv.supplierInvoiceNumber ?? ""} key={inv.supplierInvoiceNumber ?? ""} maxLength={60} /></label>
              <button type="submit" className="secondary" disabled={supplierNumber.isPending}>{t("common.save")}</button>
              {supplierNumber.isError && <span className="error">{supplierNumber.error.message}</span>}
            </form>
          )}
          {inv.status === "Draft" && inv.needsPurchaseVoucher && (
            <MessageStrip tone={inv.sellerIdNumber || inv.sellerAddress ? "information" : "critical"}>
              {t("voucher.sellerHint")}{" "}
              {can(me, "accounting.invoices.edit") && <button className="link-button" onClick={() => setDialog("seller")}>{t("voucher.sellerSection")}</button>}
            </MessageStrip>
          )}
          {inv.status === "Draft" && inv.kind === "Sales" && !inv.isReturn && !inv.isOpening &&
            <CreditWarning customerId={inv.partyId} amount={inv.payableAmount} againstOrder={inv.orderReference} />}
        </>}
        sections={[
          ...(match.data && match.data.lines.length > 0 ? [{ id: "match", title: t("match.title"), content: (
            <table className="table responsive">
              <thead><tr><th>{t("acc.code")}</th><th className="num">{t("match.ordered")}</th><th className="num">{t("match.received")}</th><th className="num">{t("match.billedBefore")}</th>
                <th className="num">{t("match.thisInvoice")}</th><th className="num">{t("match.orderRate")}</th><th className="num">{t("inv.rate")}</th><th>{t("fields.status")}</th></tr></thead>
              <tbody>{match.data.lines.map((l) => (
                <tr key={l.itemId}>
                  <td data-label={t("acc.code")} className="mono">{l.itemCode}</td>
                  <td data-label={t("match.ordered")} className="num">{l.orderedQty}</td>
                  <td data-label={t("match.received")} className="num">{l.againstReceipts ? l.receivedQty : "—"}</td>
                  <td data-label={t("match.billedBefore")} className="num">{l.billedBefore}</td>
                  <td data-label={t("match.thisInvoice")} className={`num ${l.issues.some((i) => i !== "RateAboveOrder") ? "neg" : ""}`}>{l.invoiceQty}</td>
                  <td data-label={t("match.orderRate")} className="num">{formatMoney(l.orderRate)}</td>
                  <td data-label={t("inv.rate")} className={`num ${l.issues.includes("RateAboveOrder") ? "neg" : ""}`}>{formatMoney(l.invoiceRate)}</td>
                  <td data-label={t("fields.status")}>{l.issues.length
                    ? <ObjectStatus tone="negative">{l.issues.map((i) => t(`match.issue.${i}`)).join(", ")}</ObjectStatus>
                    : <ObjectStatus tone="positive">{t("match.ok")}</ObjectStatus>}</td>
                </tr>
              ))}</tbody>
            </table>
          ) }] : []),
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t(sales ? "inv.customer" : "inv.supplier"), value: inv.partyName },
              { label: t("fields.tin"), value: inv.partyTin && <span className="mono">{inv.partyTin}</span> },
              { label: t("attendance.date"), value: date(inv.postingDate) },
              { label: t("inv.dueDate"), value: date(inv.dueDate) },
              { label: t("inv.supplierInvoiceNumber"), value: inv.supplierInvoiceNumber, hidden: sales },
              { label: t(sales ? "sell.order" : "buy.order"), value: inv.orderReference && <span className="mono">{inv.orderReference}</span>, hidden: !inv.orderReference },
              { label: t("inv.returnOf"), value: inv.returnAgainstNumber, hidden: !inv.isReturn },
              { label: t("inv.opening"), value: t("inv.openingHint"), hidden: !inv.isOpening },
              { label: t("voucher.purchase"), value: inv.purchaseVoucherNumber && <span className="mono">{inv.purchaseVoucherNumber}</span>, hidden: !inv.purchaseVoucherNumber },
              { label: t("voucher.seller"), value: inv.sellerName, hidden: !inv.needsPurchaseVoucher && !inv.purchaseVoucherNumber },
              { label: t("voucher.idNumber"), value: inv.sellerIdNumber && <span className="mono">{inv.sellerIdNumber}</span>, hidden: !inv.sellerIdNumber },
              { label: t("voucher.address"), value: inv.sellerAddress, hidden: !inv.sellerAddress },
              { label: t("voucher.phone"), value: inv.sellerPhone, hidden: !inv.sellerPhone },
              { label: t("receipt.short"), value: inv.withholdingReceiptNumber && <span className="mono">{inv.withholdingReceiptNumber}</span>, hidden: !inv.withholdingReceiptNumber },
            ]} />
          ) },
          { id: "lines", title: t("ui.lines"), content: (
            <table className="table">
              <thead><tr><th>{t("cash.description")}</th><th className="num">{t("inv.qty")}</th><th className="num">{t("inv.rate")}</th><th>{t("acc.code")}</th><th /><th className="num">{t("cash.amount")}</th></tr></thead>
              <tbody>{inv.lines.map((l, i) => (
                <tr key={i}><td>{l.itemCode && <span className="mono muted">{l.itemCode} · </span>}{l.description}</td><td className="num"><Qty line={{ ...l, qty: l.quantity }} /></td><td className="num">{formatMoney(written({ ...l, qty: l.quantity }).rate ?? 0)}</td><td className="mono">{l.accountCode}</td>
                  <td className="muted small">{l.isService ? t("inv.service") : t("inv.goods")}{l.vatApplicable ? "" : ` · ${t("inv.exempt")}`}</td>
                  <td className="num">{formatMoney(l.amount)}</td></tr>
              ))}</tbody>
              <tfoot><tr><td colSpan={5}>{t("inv.net")}</td><td className="num">{formatMoney(inv.netTotal)}</td></tr></tfoot>
            </table>
          ) },
          { id: "taxes", title: t("ui.taxes"), content: (
            <Fields items={[
              { label: t("inv.net"), value: formatMoney(inv.netTotal) },
              { label: t("inv.vat"), value: formatMoney(inv.vatAmount), hidden: !inv.vatAmount && !!inv.totAmount },
              { label: t("tot.short"), value: formatMoney(inv.totAmount ?? 0), hidden: !inv.totAmount },
              { label: t("inv.grandTotal"), value: formatMoney(inv.grandTotal) },
              { label: t("inv.withholding"), value: formatMoney(inv.withholdingAmount) },
              { label: t("inv.payable"), value: <strong>{formatMoney(inv.payableAmount)}</strong> },
              { label: t(inv.isReturn ? "inv.givenBackAtTill" : "inv.paidAtTill"), value: formatMoney(inv.paidAtTill), hidden: !inv.paidAtTill },
            ]} />
          ) },
          { id: "payments", title: t("ui.payments"), hidden: inv.isReturn, content: payments.data?.length ? (
            <table className="table">
              <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("inv.reference")}</th><th className="num">{t("cash.amount")}</th><th>{t("fields.status")}</th><th /></tr></thead>
              <tbody>{payments.data.map((p) => {
                const share = p.allocations?.find((a) => a.invoiceId === inv.id)?.amount ?? p.amount;
                return (
                  <tr key={p.id} className={p.status === "Cancelled" ? "muted" : ""}>
                    <td className="mono">{p.number}</td><td>{date(p.postingDate)}</td><td>{p.reference}</td>
                    <td className="num">{formatMoney(share)}{p.allocations && p.allocations.length > 1 && <div className="muted small">{t("inv.ofPayment")} {formatMoney(p.amount)}</div>}</td>
                    <td><ObjectStatus tone={p.status === "Submitted" ? "positive" : "negative"}>{t(`status.${p.status}`)}</ObjectStatus></td>
                    <td className="actions">
                      <Link to="/accounting/payments/$id/voucher" params={{ id: p.id }} className="link-button">{t("voucher.print")}</Link>{" "}
                      {p.status === "Submitted" && can(me, "accounting.payments.cancel") &&
                      <button className="link-button" onClick={() => cancelPayment.mutate(p.id)} disabled={cancelPayment.isPending}>{t("inv.cancelPayment")}</button>}</td>
                  </tr>
                );
              })}</tbody>
            </table>
          ) : <div className="empty">{t("inv.noPayments")}</div> },
        ...relatedSection(t, id, inv.number),
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "Invoice")
      ]}
      />

      <RepeatDialog open={dialog === "repeat"} onClose={() => setDialog(null)} kind={sales ? "SalesInvoice" : "PurchaseInvoice"} partyId={inv.partyId}
        customerWithholds={sales && inv.withholdingAmount > 0} name={`${inv.partyName}: ${inv.lines[0]?.description ?? ""}`.slice(0, 140)}
        invoiceLines={inv.lines.map((l) => ({ description: l.description, quantity: l.quantity, rate: l.rate, accountCode: l.accountCode, isService: l.isService,
          vatApplicable: l.vatApplicable, itemId: l.itemId ?? null }))} />
      <Dialog open={dialog === "pay"} title={t(sales ? "inv.receive" : "inv.pay")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="pay-one" disabled={pay.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="pay-one" onSubmit={onPay} className="dialog-form">
          <label>{t("cash.amount")}<input name="amount" type="number" step="0.01" min="0.01" max={inv.outstanding} defaultValue={inv.outstanding} required /></label>
          <label>{t("attendance.date")}<DateField name="postingDate" defaultValue={today} required /></label>
          <label>{t("inv.reference")}<input name="reference" placeholder="CHQ / TRF" /></label>
          {!!openAdvances.data?.length && (
            <label>{t("advances.paidByEmployee")}
              <select value={advanceId} onChange={(e) => setAdvanceId(e.target.value)}>
                <option value="">{t("advances.notByEmployee")}</option>
                {openAdvances.data.map((a) => <option key={a.id} value={a.id}>{a.number} · {a.employeeName} · {t("advances.outstanding")} {formatMoney(a.outstanding)}</option>)}
              </select>
            </label>
          )}
          {!!bankAccounts.data?.length && !advanceId && (
            <label>{t("bank.bank")}
              <select name="bankAccountCode" defaultValue={bankAccounts.data[0]!.ledgerAccountCode}>
                {bankAccounts.data.map((b) => <option key={b.id} value={b.ledgerAccountCode}>{b.bankName} · {b.name}</option>)}
              </select>
            </label>
          )}
          {pay.isError && <MessageStrip tone="negative">{pay.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={dialog === "seller"} title={t("voucher.sellerSection")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="seller-form" disabled={seller.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="seller-form" onSubmit={onSeller} className="dialog-form">
          <label>{t("voucher.sellerName")}<input name="name" maxLength={140} defaultValue={inv.sellerName ?? ""} /></label>
          <label>{t("voucher.idNumber")}<input name="idNumber" maxLength={60} defaultValue={inv.sellerIdNumber ?? ""} /></label>
          <label>{t("voucher.address")}<input name="address" maxLength={200} defaultValue={inv.sellerAddress ?? ""} /></label>
          <label>{t("voucher.phone")}<input name="phone" type="tel" maxLength={40} defaultValue={inv.sellerPhone ?? ""} /></label>
          {seller.isError && <MessageStrip tone="negative">{seller.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={dialog === "return"} title={t(sales ? "inv.creditNote" : "inv.debitNote")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="return-form" disabled={makeReturn.isPending}>{t("inv.saveDraft")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="return-form" onSubmit={onReturn} className="dialog-form">
          <p className="muted small">{t("inv.returnHint", { amount: formatMoney(inv.outstanding) })}</p>
          <table className="table inner"><tbody>
            {inv.lines.map((l, i) => (
              <tr key={i}><td>{l.description}</td><td className="num">{formatMoney(l.unitRate ?? l.rate)}</td>
                <td className="num"><input name={`q${i}`} type="number" step="0.001" min="0" max={l.unitQty ?? l.quantity} defaultValue={l.unitQty ?? l.quantity} aria-label={l.description} /> / {l.unitQty ?? l.quantity} {l.unit}</td></tr>
            ))}
          </tbody></table>
          <label>{t("attendance.date")}<DateField name="postingDate" defaultValue={today} min={inv.postingDate} required /></label>
          {makeReturn.isError && <MessageStrip tone="negative">{makeReturn.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
