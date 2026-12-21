import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { Link, useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useBankAccounts } from "../../lib/queries";
import { can, type PaymentProposalDto, type PaymentRunDto, type ProposedInvoiceDto } from "../../lib/types";
import { Dialog, DynamicPage, FilterBar, FilterField, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { useInvoiceRefresh } from "./invoices/shared";
import { DateField } from "../../app/DateField";

const inDays = (iso: string, days: number) => {
  const d = new Date(`${iso}T00:00:00`);
  d.setDate(d.getDate() + days);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
};

/**
 * Suggested supplier payments: every open purchase invoice due by a date, grouped by supplier. Everything is ticked to start with;
 * paying makes one payment per supplier for what is still outstanding on the ticked invoices.
 */
export function PaymentProposal() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const today = todayIso();
  const [dueBy, setDueBy] = useState(inDays(today, 7));
  const [unticked, setUnticked] = useState<Set<string>>(new Set());
  const [paying, setPaying] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const bankAccounts = useBankAccounts();
  const refresh = useInvoiceRefresh();

  const proposal = useQuery({
    queryKey: ["invoices", "proposal", company?.id, dueBy],
    queryFn: () => api<PaymentProposalDto>(`/api/accounting/payment-proposal?companyId=${company!.id}&dueBy=${dueBy}`),
    enabled: !!company && !!dueBy,
  });
  const pay = useMutation({
    mutationFn: (body: object) => post<PaymentRunDto>("/api/accounting/payment-proposal/pay", body),
    onSuccess: (run) => {
      setPaying(false);
      setUnticked(new Set());
      setNotice(t("proposal.paid", { count: run.payments.length, amount: formatMoney(run.total), numbers: run.payments.map((p) => p.number).join(", ") }));
      refresh();
    },
  });

  const suppliers = useMemo(() => proposal.data?.suppliers ?? [], [proposal.data]);
  const ticked = useMemo(() => suppliers.flatMap((s) => s.invoices.filter((i) => !unticked.has(i.invoiceId)).map((i) => ({ supplier: s, invoice: i }))), [suppliers, unticked]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const canPay = can(me, "accounting.payments.create");
  const tickedTotal = ticked.reduce((sum, x) => sum + x.invoice.outstanding, 0);
  const tickedSuppliers = new Set(ticked.map((x) => x.supplier.partyId)).size;

  const toggle = (ids: string[], on: boolean) => setUnticked((prev) => {
    const next = new Set(prev);
    for (const id of ids) {
      if (on) next.delete(id);
      else next.add(id);
    }
    return next;
  });
  // Counted from today, not from the "due by" date, so the treasurer sees what is late now.
  const dueLabel = (i: ProposedInvoiceDto) => {
    const late = Math.round((Date.parse(today) - Date.parse(i.dueDate)) / 86_400_000);
    return late > 0
      ? <ObjectStatus tone="negative">{t("proposal.daysOverdue", { count: late })}</ObjectStatus>
      : <ObjectStatus tone="neutral">{late === 0 ? t("proposal.dueToday") : t("proposal.dueIn", { count: -late })}</ObjectStatus>;
  };

  const onPay = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    pay.mutate({
      companyId: company.id, postingDate: String(f.get("postingDate")), reference: String(f.get("reference") ?? "") || null,
      bankAccountCode: String(f.get("bankAccountCode") ?? "") || null, invoiceIds: ticked.map((x) => x.invoice.invoiceId),
    });
  };

  return (
    <DynamicPage
      title={t("nav.paymentProposal")}
      subtitle={<>{company.name} · {t("proposal.dueBy")} {formatDate(dueBy, me.calendar, am)}</>}
      actions={canPay && <button disabled={!ticked.length} onClick={() => { pay.reset(); setPaying(true); }}>{t("proposal.pay")} ({ticked.length})</button>}
      header={<>
        <FilterBar>
          <FilterField label={t("proposal.dueBy")}><DateField value={dueBy} onChange={(e) => { setDueBy(e.target.value); setUnticked(new Set()); }} /></FilterField>
        </FilterBar>
        {proposal.data && (
          <div className="kpis" style={{ marginTop: 12 }}>
            <div className="kpi"><div className="kpi-label">{t("proposal.dueTotal")}</div><div className="kpi-value">{formatMoney(proposal.data.total)}</div></div>
            <div className="kpi"><div className="kpi-label">{t("proposal.selectedTotal")}</div><div className="kpi-value">{formatMoney(tickedTotal)}</div></div>
            <div className="kpi"><div className="kpi-label">{t("proposal.suppliers")}</div><div className="kpi-value">{tickedSuppliers} / {suppliers.length}</div></div>
          </div>
        )}
      </>}
    >
      {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
      {proposal.isError && <MessageStrip tone="negative">{proposal.error.message}</MessageStrip>}
      <section className="table-card">
        <div className="table-toolbar"><h2>{t("ageing.payables")}<span className="count"> ({suppliers.reduce((n, s) => n + s.invoices.length, 0)})</span></h2></div>
        {suppliers.length ? (
          <table className="table responsive">
            <thead><tr>
              <th aria-label={t("inv.select")} />
              <th>{t("fields.number")}</th><th>{t("proposal.supplierInvoice")}</th><th>{t("attendance.date")}</th><th>{t("proposal.due")}</th>
              <th className="num">{t("inv.payable")}</th><th className="num">{t("inv.outstanding")}</th>
            </tr></thead>
            {suppliers.map((s) => {
              const ids = s.invoices.map((i) => i.invoiceId);
              const on = ids.filter((id) => !unticked.has(id)).length;
              return (
                <tbody key={s.partyId}>
                  <tr className="group-row">
                    <td>{canPay && <input type="checkbox" aria-label={s.partyName} checked={on === ids.length}
                      ref={(el) => { if (el) el.indeterminate = on > 0 && on < ids.length; }} onChange={(e) => toggle(ids, e.target.checked)} />}</td>
                    <td colSpan={5} className="strong">{s.partyName}{s.partyTin && <span className="muted small mono"> · {s.partyTin}</span>}</td>
                    <td className="num strong">{formatMoney(s.total)}</td>
                  </tr>
                  {s.invoices.map((i) => (
                    <tr key={i.invoiceId} className="navigable" onClick={() => void navigate({ to: "/accounting/invoices/$id", params: { id: i.invoiceId } })}>
                      <td onClick={(e) => e.stopPropagation()}>{canPay && <input type="checkbox" aria-label={i.number} checked={!unticked.has(i.invoiceId)}
                        onChange={(e) => toggle([i.invoiceId], e.target.checked)} />}</td>
                      <td data-label={t("fields.number")}><Link to="/accounting/invoices/$id" params={{ id: i.invoiceId }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{i.number}</span></Link></td>
                      <td data-label={t("proposal.supplierInvoice")} className="mono">{i.supplierInvoiceNumber}</td>
                      <td data-label={t("attendance.date")}>{formatDate(i.postingDate, me.calendar, am)}</td>
                      <td data-label={t("proposal.due")}>{formatDate(i.dueDate, me.calendar, am)} {dueLabel(i)}</td>
                      <td className="num" data-label={t("inv.payable")}>{formatMoney(i.payableAmount)}</td>
                      <td className="num" data-label={t("inv.outstanding")}>{formatMoney(i.outstanding)}</td>
                    </tr>
                  ))}
                </tbody>
              );
            })}
            <tfoot><tr><td /><td colSpan={5}>{t("common.total")}</td><td className="num">{formatMoney(proposal.data!.total)}</td></tr></tfoot>
          </table>
        ) : <div className="empty">{proposal.isPending ? t("common.loading") : t("proposal.nothingDue")}</div>}
      </section>
      <p className="muted small">{t("proposal.hint")}</p>

      <Dialog open={paying} title={t("proposal.payTitle", { count: ticked.length })} onClose={() => setPaying(false)}
        footer={<><button type="submit" form="pay-proposal" disabled={pay.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setPaying(false)}>{t("common.cancel")}</button></>}>
        <form id="pay-proposal" onSubmit={onPay} className="dialog-form">
          <p className="muted small">{t("proposal.paySummary")}</p>
          <table className="table inner"><tbody>
            {suppliers.map((s) => {
              const amount = ticked.filter((x) => x.supplier.partyId === s.partyId).reduce((sum, x) => sum + x.invoice.outstanding, 0);
              return amount > 0 && <tr key={s.partyId}><td>{s.partyName}</td><td className="num">{formatMoney(amount)}</td></tr>;
            })}
            <tr><td className="strong">{t("common.total")}</td><td className="num strong">{formatMoney(tickedTotal)}</td></tr>
          </tbody></table>
          <label>{t("attendance.date")}<DateField name="postingDate" defaultValue={today} required /></label>
          <label>{t("inv.reference")}<input name="reference" placeholder="CHQ / TRF" /></label>
          {!!bankAccounts.data?.length && (
            <label>{t("bank.bank")}
              <select name="bankAccountCode" defaultValue={bankAccounts.data[0]!.ledgerAccountCode}>
                {bankAccounts.data.map((b) => <option key={b.id} value={b.ledgerAccountCode}>{b.bankName} · {b.name}</option>)}
              </select>
            </label>
          )}
          {pay.isError && <MessageStrip tone="negative">{pay.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </DynamicPage>
  );
}
