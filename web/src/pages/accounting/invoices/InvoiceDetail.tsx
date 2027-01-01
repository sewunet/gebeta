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
import { Dialog, MessageStrip, More, ObjectStatus, PageLoading } from "../../../ui/fiori";
import { ChildTable, connectionsTab, DocForm, Field } from "../../../ui/DocForm";
import { documentSteps } from "../../../lib/lifecycle";
import { AmendmentNotes, LifecycleActions } from "../../../app/Lifecycle";
import { paymentState, useInvoiceRefresh } from "./shared";
import { useBankAccounts } from "../../../lib/queries";
import { attachmentsSection } from "../../../app/attachments";
import { DateField } from "../../../app/DateField";

/** One invoice: Gebeta's header (actions, status bar, key figures) over the ERPNext form body: Details (party and dates, items, totals), Payments and Connections; notes, attachments and activity in the side panel. */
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

  const mono = (v?: string | null) => v ? <span className="mono">{v}</span> : undefined;

  return (
    <>
      <DocForm
        breadcrumb={<Link to="/accounting/invoices" search={{ kind: inv.kind }}>{t("nav.invoices")}</Link>}
        title={inv.number ?? t("status.Draft")}
        subtitle={<>{kind} · {can(me, "core.parties.read")
          ? <Link to="/accounting/parties/$id" params={{ id: inv.partyId }}>{inv.partyName}</Link> : inv.partyName}</>}
        status={<ObjectStatus tone={state.tone}>{t(state.key)}</ObjectStatus>}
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
          {inv.status === "Draft" && inv.needsPurchaseVoucher && (
            <MessageStrip tone={inv.sellerIdNumber || inv.sellerAddress ? "information" : "critical"}>
              {t("voucher.sellerHint")}{" "}
              {can(me, "accounting.invoices.edit") && <button className="link-button" onClick={() => setDialog("seller")}>{t("voucher.sellerSection")}</button>}
            </MessageStrip>
          )}
          {inv.status === "Draft" && inv.kind === "Sales" && !inv.isReturn && !inv.isOpening &&
            <CreditWarning customerId={inv.partyId} amount={inv.payableAmount} againstOrder={inv.orderReference} />}
        </>}
        recordId={id}
        asides={attachmentsSection(t, me, id)}
        steps={documentSteps(t, inv.status, inv.isReturn || inv.isOpening ? {} : { end: { label: t("inv.paid"), reached: inv.status === "Submitted" && inv.outstanding === 0 } })}
        tabs={[
          { id: "details", title: t("erp.details"), sections: [
            { id: "main", columns: [
              <>
                <Field label={t(sales ? "inv.customer" : "inv.supplier")} value={inv.partyName} />
                <Field label={t("fields.tin")} value={mono(inv.partyTin)} />
                <Field label={t(sales ? "sell.order" : "buy.order")} value={mono(inv.orderReference)} hidden={!inv.orderReference} />
                <Field label={t("inv.returnOf")} value={inv.returnAgainstNumber} hidden={!inv.isReturn} />
                <Field label={t("inv.opening")} value={t("inv.openingHint")} hidden={!inv.isOpening} />
              </>,
              <>
                <Field label={t("attendance.date")} value={date(inv.postingDate)} />
                <Field label={t("inv.dueDate")} value={date(inv.dueDate)} />
                {!sales && inv.status === "Draft" && !inv.isReturn && can(me, "accounting.invoices.edit") ? (
                  <form className="doc-inline-form" onSubmit={(e) => { e.preventDefault(); supplierNumber.mutate(String(new FormData(e.currentTarget).get("number") ?? "").trim()); }}>
                    <Field label={t("inv.supplierInvoiceNumber")}><input name="number" defaultValue={inv.supplierInvoiceNumber ?? ""} key={inv.supplierInvoiceNumber ?? ""} maxLength={60} /></Field>
                    <button type="submit" className="secondary" disabled={supplierNumber.isPending}>{t("common.save")}</button>
                    {supplierNumber.isError && <span className="error">{supplierNumber.error.message}</span>}
                  </form>
                ) : <Field label={t("inv.supplierInvoiceNumber")} value={inv.supplierInvoiceNumber} hidden={sales} />}
                <Field label={t("receipt.short")} value={mono(inv.withholdingReceiptNumber)} hidden={!inv.withholdingReceiptNumber} />
              </>,
            ] },
            { id: "seller", title: t("voucher.sellerSection"), hidden: !inv.needsPurchaseVoucher && !inv.purchaseVoucherNumber, columns: [
              <>
                <Field label={t("voucher.seller")} value={inv.sellerName} />
                <Field label={t("voucher.idNumber")} value={mono(inv.sellerIdNumber)} />
              </>,
              <>
                <Field label={t("voucher.address")} value={inv.sellerAddress} />
                <Field label={t("voucher.phone")} value={inv.sellerPhone} />
                <Field label={t("voucher.purchase")} value={mono(inv.purchaseVoucherNumber)} hidden={!inv.purchaseVoucherNumber} />
              </>,
            ] },
            { id: "match", title: t("match.title"), hidden: !match.data?.lines.length, content: match.data && (
              <ChildTable label={t("match.title")} readOnly rows={match.data.lines} rowKey={(l) => l.itemId} columns={[
                { key: "code", label: t("acc.code"), cell: (l) => <span className="mono">{l.itemCode}</span> },
                { key: "ordered", label: t("match.ordered"), num: true, cell: (l) => l.orderedQty },
                { key: "received", label: t("match.received"), num: true, cell: (l) => l.againstReceipts ? l.receivedQty : "—" },
                { key: "before", label: t("match.billedBefore"), num: true, cell: (l) => l.billedBefore },
                { key: "this", label: t("match.thisInvoice"), num: true, cell: (l) => <span className={l.issues.some((i) => i !== "RateAboveOrder") ? "neg" : undefined}>{l.invoiceQty}</span> },
                { key: "orderRate", label: t("match.orderRate"), num: true, cell: (l) => formatMoney(l.orderRate) },
                { key: "rate", label: t("inv.rate"), num: true, cell: (l) => <span className={l.issues.includes("RateAboveOrder") ? "neg" : undefined}>{formatMoney(l.invoiceRate)}</span> },
                { key: "status", label: t("fields.status"), cell: (l) => l.issues.length
                  ? <ObjectStatus tone="negative">{l.issues.map((i) => t(`match.issue.${i}`)).join(", ")}</ObjectStatus>
                  : <ObjectStatus tone="positive">{t("match.ok")}</ObjectStatus> },
              ]} />
            ) },
            { id: "items", title: t("nav.items"), content: (
              <ChildTable label={t("nav.items")} readOnly rows={inv.lines} columns={[
                { key: "item", label: t("cash.description"), cell: (l) => <>{l.itemCode && <span className="mono muted">{l.itemCode} · </span>}{l.description}</> },
                { key: "qty", label: t("inv.qty"), num: true, cell: (l) => <Qty line={{ ...l, qty: l.quantity }} /> },
                { key: "rate", label: t("inv.rate"), num: true, cell: (l) => formatMoney(written({ ...l, qty: l.quantity }).rate ?? 0) },
                { key: "account", label: t("acc.code"), cell: (l) => <span className="mono">{l.accountCode}</span> },
                { key: "type", label: t("fields.type"), cell: (l) => <span className="muted small">{l.isService ? t("inv.service") : t("inv.goods")}{l.vatApplicable ? "" : ` · ${t("inv.exempt")}`}</span> },
                { key: "amount", label: t("cash.amount"), num: true, cell: (l) => formatMoney(l.amount) },
              ]} footer={{ type: t("inv.net"), amount: formatMoney(inv.netTotal) }} />
            ) },
            { id: "totals", title: t("inv.totals"), columns: [
              <>
                <Field label={t("inv.net")} value={formatMoney(inv.netTotal)} />
                <Field label={t("inv.vat")} value={formatMoney(inv.vatAmount)} hidden={!inv.vatAmount && !!inv.totAmount} />
                <Field label={t("tot.short")} value={formatMoney(inv.totAmount ?? 0)} hidden={!inv.totAmount} />
                <Field label={t("inv.grandTotal")} value={formatMoney(inv.grandTotal)} />
              </>,
              <>
                <Field label={t("inv.withholding")} value={formatMoney(inv.withholdingAmount)} />
                <Field label={t("inv.payable")} value={formatMoney(inv.payableAmount)} strong />
                <Field label={t(inv.isReturn ? "inv.givenBackAtTill" : "inv.paidAtTill")} value={formatMoney(inv.paidAtTill)} hidden={!inv.paidAtTill} />
                <Field label={t("inv.outstanding")} value={<span className={state.tone === "negative" ? "neg" : undefined}>{formatMoney(inv.outstanding)}</span>} strong hidden={inv.isReturn} />
              </>,
            ] },
          ] },
          { id: "payments", title: t("ui.payments"), hidden: inv.isReturn, sections: [{ id: "payments", content: (
            <ChildTable label={t("ui.payments")} readOnly rows={payments.data ?? []} rowKey={(p) => p.id} empty={t("inv.noPayments")} columns={[
              { key: "number", label: t("fields.number"), cell: (p) => <span className={p.status === "Cancelled" ? "mono muted" : "mono"}>{p.number}</span> },
              { key: "date", label: t("attendance.date"), cell: (p) => date(p.postingDate) },
              { key: "reference", label: t("inv.reference"), cell: (p) => p.reference },
              { key: "amount", label: t("cash.amount"), num: true, cell: (p) => <>{formatMoney(p.allocations?.find((a) => a.invoiceId === inv.id)?.amount ?? p.amount)}
                {p.allocations && p.allocations.length > 1 && <div className="muted small">{t("inv.ofPayment")} {formatMoney(p.amount)}</div>}</> },
              { key: "status", label: t("fields.status"), cell: (p) => <ObjectStatus tone={p.status === "Submitted" ? "positive" : "negative"}>{t(`status.${p.status}`)}</ObjectStatus> },
              { key: "actions", label: t("rest.actions"), cell: (p) => <span className="actions">
                <Link to="/accounting/payments/$id/voucher" params={{ id: p.id }} className="link-button">{t("voucher.print")}</Link>{" "}
                {p.status === "Submitted" && can(me, "accounting.payments.cancel") &&
                  <button className="link-button" data-confirm={t("inv.confirmCancelPayment", { number: p.number })} data-confirm-label={t("inv.cancelPayment")}
                    onClick={() => cancelPayment.mutate(p.id)} disabled={cancelPayment.isPending}>{t("inv.cancelPayment")}</button>}</span> },
            ]} />
          ) }] },
          ...connectionsTab(t, id, inv.number),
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
