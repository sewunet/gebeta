import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatAmount, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useBankAccounts } from "../../lib/queries";
import { can, type VatClosingDto } from "../../lib/types";
import { Dialog, MessageStrip, ObjectPage, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";

/** The first day of the previous Gregorian month: a date inside the month most likely to be closed next. */
const lastMonth = () => {
  const d = new Date();
  d.setDate(1);
  d.setMonth(d.getMonth() - 1);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-15`;
};

const tone = (status: string) => (status === "Paid" ? "positive" : status === "Closed" ? "information" : "critical");

/**
 * Monthly VAT closing: output VAT less input VAT less the credit brought forward, payable to the Ministry of Revenue by the end of the next month
 * or carried forward as a credit. Closing locks the VAT accounts for the month; the payment is recorded here.
 */
export function VatClosing() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [dialog, setDialog] = useState<"close" | "pay" | "cancel" | null>(null);
  const [selected, setSelected] = useState<VatClosingDto | null>(null);
  const [monthDate, setMonthDate] = useState(lastMonth());
  const [notice, setNotice] = useState<string | null>(null);
  const bankAccounts = useBankAccounts();

  const closings = useQuery({
    queryKey: ["vat-closings", company?.id],
    queryFn: () => api<VatClosingDto[]>(`/api/accounting/vat-closings?companyId=${company!.id}`),
    enabled: !!company,
  });
  const preview = useQuery({
    queryKey: ["vat-closings", "preview", company?.id, monthDate],
    queryFn: () => api<VatClosingDto>(`/api/accounting/vat-closings/preview?companyId=${company!.id}&date=${monthDate}`),
    enabled: !!company && dialog === "close" && !!monthDate,
  });
  const refresh = () => {
    for (const key of ["vat-closings", "journals", "trial-balance", "financial"]) void queryClient.invalidateQueries({ queryKey: [key] });
  };
  const done = (message: string) => { setDialog(null); setSelected(null); setNotice(message); refresh(); };
  const close = useMutation({
    mutationFn: () => post<VatClosingDto>("/api/accounting/vat-closings", { companyId: company!.id, date: monthDate }),
    onSuccess: (c) => done(c.payable > 0
      ? t("vatClose.closedPayable", { label: c.label, amount: formatMoney(c.payable), due: date(c.dueDate) })
      : t("vatClose.closedCredit", { label: c.label, amount: formatMoney(c.creditCarriedForward) })),
  });
  const pay = useMutation({
    mutationFn: (body: Record<string, string>) => post<VatClosingDto>(`/api/accounting/vat-closings/${selected!.id}/pay`, {
      postingDate: body.postingDate, bankAccountCode: body.bankAccountCode || null, reference: body.reference || null,
    }),
    onSuccess: (c) => done(t("vatClose.paidNotice", { label: c.label, amount: formatMoney(c.payable), number: c.paymentJournalNumber })),
  });
  const cancel = useMutation({
    mutationFn: (reason: string) => post<VatClosingDto>(`/api/accounting/vat-closings/${selected!.id}/cancel`, { reason }),
    onSuccess: (c) => done(t("vatClose.cancelledNotice", { label: c.label })),
  });

  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  function date(iso: string) { return formatDate(iso, me.calendar, am); }
  const manage = can(me, "accounting.periods.close");
  const canPay = can(me, "accounting.payments.create");
  const active = closings.data?.filter((c) => c.status !== "Cancelled") ?? [];
  const latest = active[0];
  const unpaid = active.filter((c) => c.status === "Closed" && c.payable > 0);
  const owed = unpaid.reduce((sum, c) => sum + c.payable, 0);
  const field = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); return Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>; };
  const open = (kind: "pay" | "cancel", c: VatClosingDto) => { setSelected(c); setDialog(kind); };
  const footer = (form: string, pending: boolean, label: string) => (
    <><button type="submit" form={form} disabled={pending}>{label}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>
  );
  const p = preview.data;

  return (
    <>
      <ObjectPage
        title={t("nav.vatClosing")}
        subtitle={company.name}
        status={latest && <ObjectStatus tone="information">{t("vatClose.lockedShort", { label: latest.label })}</ObjectStatus>}
        kpis={[
          { label: t("vatClose.lastClosed"), value: latest?.label ?? "—" },
          { label: t("vatClose.owed"), value: formatMoney(owed), tone: owed > 0 ? "critical" : undefined },
          { label: t("vatClose.credit"), value: latest ? formatMoney(latest.creditCarriedForward) : "—" },
          { label: t("vatClose.nextDue"), value: unpaid.length ? date(unpaid[unpaid.length - 1]!.dueDate) : "—" },
        ]}
        actions={manage && <>
          <button onClick={() => setDialog("close")}>{t("vatClose.closeMonth")}</button>
          {latest && <button className="secondary" onClick={() => open("cancel", latest)}>{t("vatClose.cancelTitle", { label: latest.label })}</button>}
        </>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {latest && <MessageStrip tone="information">{t("vatClose.lockedUntil", { label: latest.label, date: date(latest.end) })}</MessageStrip>}
        </>}
        sections={[
          { id: "history", title: t("vatClose.history"), content: closings.data?.length ? (
            <div className="table-scroll"><table className="table">
              <thead><tr>
                <th>{t("fields.period")}</th><th className="num">{t("vatClose.output")}</th><th className="num">{t("vatClose.input")}</th>
                <th className="num" title={t("vatClose.broughtForward")}>{t("vatClose.broughtShort")}</th><th className="num">{t("vatClose.payable")}</th>
                <th className="num" title={t("vatClose.carried")}>{t("vatClose.carriedShort")}</th>
                <th>{t("vatClose.journals")}</th><th>{t("fields.status")}</th>
              </tr></thead>
              <tbody>
                {closings.data.map((c) => (
                  <tr key={c.id} className={c.status === "Cancelled" ? "muted" : ""}>
                    <td>{c.label}</td>
                    <td className="num">{formatAmount(c.outputVat)}</td>
                    <td className="num" title={c.inputVat !== c.invoiceInputVat ? t("vatClose.byJournal", { amount: formatMoney(c.inputVat - c.invoiceInputVat) }) : undefined}>
                      {formatAmount(c.inputVat)}</td>
                    <td className="num">{formatAmount(c.creditBroughtForward)}</td>
                    <td className="num strong">{formatAmount(c.payable)}{c.payable > 0 && <div className="muted small">{t("vatClose.dueOn", { date: date(c.dueDate) })}</div>}
                      {canPay && c.status === "Closed" && c.payable > 0 && <button className="link-button small" onClick={() => open("pay", c)}>{t("vatClose.pay")}</button>}</td>
                    <td className="num">{formatAmount(c.creditCarriedForward)}</td>
                    <td>
                      {c.journalId && <Link to="/accounting/journals/$id" params={{ id: c.journalId }}>{c.journalNumber}</Link>}
                      {c.paymentJournalId && <> · <Link to="/accounting/journals/$id" params={{ id: c.paymentJournalId }}>{c.paymentJournalNumber}</Link></>}
                    </td>
                    <td><ObjectStatus tone={c.status === "Closed" && c.payable === 0 ? "positive" : tone(c.status)}>
                      {c.status === "Closed" && c.payable === 0 ? t("vatClose.statusCredit") : t(`vatClose.status${c.status}`)}{c.status === "Paid" && c.paidOn ? ` · ${date(c.paidOn)}${c.paymentReference ? ` · ${c.paymentReference}` : ""}` : ""}
                      {c.status === "Cancelled" && c.cancelReason ? ` · ${c.cancelReason}` : ""}
                    </ObjectStatus></td>
                  </tr>
                ))}
              </tbody>
            </table></div>
          ) : <div className="empty">{closings.isPending ? t("common.loading") : t("vatClose.none")}</div> },
          { id: "how", title: t("vatClose.how"), content: <p className="muted small">{t("vatClose.hint")}</p> },
        ]}
      />

      <Dialog open={dialog === "close"} title={t("vatClose.closeMonth")} onClose={() => setDialog(null)} footer={footer("close-vat", close.isPending || !p, t("periods.close"))}>
        <form id="close-vat" className="dialog-form" onSubmit={(e) => { e.preventDefault(); close.mutate(); }}>
          <p className="muted small">{t("vatClose.closeHint")}</p>
          <label>{t("vatClose.monthOf")}<DateField value={monthDate} onChange={(e) => setMonthDate(e.target.value)} max={todayIso()} required /></label>
          {preview.isError && <MessageStrip tone="negative">{preview.error.message}</MessageStrip>}
          {p && (
            <table className="table inner"><tbody>
              <tr><td colSpan={2}><span className="strong">{p.label}</span><div className="muted small">{date(p.start)} – {date(p.end)}</div></td></tr>
              <tr><td>{t("vatClose.output")}</td><td className="num">{formatMoney(p.outputVat)}</td></tr>
              <tr><td>{t("vatClose.input")}</td><td className="num">{formatMoney(p.inputVat)}</td></tr>
              {p.inputVat !== p.invoiceInputVat && <tr><td className="muted small" colSpan={2}>{t("vatClose.byJournal", { amount: formatMoney(p.inputVat - p.invoiceInputVat) })}</td></tr>}
              <tr><td>{t("vatClose.broughtForward")}</td><td className="num">{formatMoney(p.creditBroughtForward)}</td></tr>
              {p.payable > 0
                ? <tr><td className="strong">{t("vatClose.payableBy", { date: date(p.dueDate) })}</td><td className="num strong">{formatMoney(p.payable)}</td></tr>
                : <tr><td className="strong">{t("vatClose.carried")}</td><td className="num strong">{formatMoney(p.creditCarriedForward)}</td></tr>}
            </tbody></table>
          )}
          {close.isError && <MessageStrip tone="negative">{close.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={dialog === "pay"} title={selected ? t("vatClose.payTitle", { label: selected.label }) : ""} onClose={() => setDialog(null)} footer={footer("pay-vat", pay.isPending, t("vatClose.pay"))}>
        <form id="pay-vat" className="dialog-form" onSubmit={(e) => pay.mutate(field(e))}>
          {selected && <p>{t("vatClose.payAmount", { amount: formatMoney(selected.payable), due: date(selected.dueDate) })}</p>}
          <label>{t("attendance.date")}<DateField name="postingDate" defaultValue={todayIso()} required /></label>
          <label>{t("vatClose.reference")}<input name="reference" placeholder={t("vatClose.referenceHint")} /></label>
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

      <Dialog open={dialog === "cancel"} title={selected ? t("vatClose.cancelTitle", { label: selected.label }) : ""} onClose={() => setDialog(null)} footer={footer("cancel-vat", cancel.isPending, t("vatClose.cancel"))}>
        <form id="cancel-vat" className="dialog-form" onSubmit={(e) => cancel.mutate(field(e).reason ?? "")}>
          <p className="muted small">{t("vatClose.cancelHint")}</p>
          <label>{t("periods.reason")}<input name="reason" required /></label>
          {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
