import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatAmount, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useBankAccounts, useParties } from "../../lib/queries";
import { rightsOn, type CustomerAdvanceDto, type InvoiceDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

/** Customer advances: money received before the invoice, with its VAT; set against the customer's invoices. */
export function Advances() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const parties = useParties();
  const banks = useBankAccounts();
  const search = useSearch({ strict: false }) as { customer?: string; order?: string };
  const [customer, setCustomer] = useState(search.customer ?? "");
  const [onlyOpen, setOnlyOpen] = useState(false);
  const [receiving, setReceiving] = useState(!!search.order);
  const [applying, setApplying] = useState<CustomerAdvanceDto | null>(null);
  const may = rightsOn(me, "accounting.payments");
  const customers = (parties.data ?? []).filter((p) => p.type !== "Supplier");
  const list = useQuery({ queryKey: ["advances", company?.id, customer], queryFn: () => api<CustomerAdvanceDto[]>(`/api/accounting/advances?companyId=${company!.id}${customer ? `&customerId=${customer}` : ""}`),
    enabled: !!company });
  const open = useQuery({ queryKey: ["open-sales-invoices", company?.id, applying?.customerId], enabled: !!company && !!applying,
    queryFn: async () => (await api<InvoiceDto[]>(`/api/accounting/invoices?companyId=${company!.id}&kind=Sales&from=2000-01-01&to=2100-12-31`))
      .filter((i) => i.partyId === applying!.customerId && i.status === "Submitted" && !i.isReturn && i.outstanding > 0) });
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ["advances"] }); void queryClient.invalidateQueries({ queryKey: ["invoices"] }); };
  const receive = useMutation({ mutationFn: (body: object) => post<CustomerAdvanceDto>("/api/accounting/advances", body), onSuccess: () => { setReceiving(false); refresh(); } });
  const act = useMutation({ mutationFn: ({ id, path, body }: { id: string; path: string; body?: object }) => post<CustomerAdvanceDto>(`/api/accounting/advances/${id}/${path}`, body),
    onSuccess: () => { setApplying(null); refresh(); } });
  const rows = useMemo(() => (list.data ?? []).filter((a) => !onlyOpen || (a.status === "Submitted" && a.remaining > 0)), [list.data, onlyOpen]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const held = (list.data ?? []).filter((a) => a.status === "Submitted").reduce((s, a) => s + a.remaining, 0);

  const onReceive = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    receive.mutate({ companyId: company.id, customerId: f.get("customerId"), postingDate: f.get("postingDate"), amount: Number(f.get("amount")), bankAccountCode: f.get("bank") || null,
      reference: f.get("reference") || null, orderReference: f.get("order") || null });
  };

  return (
    <>
      <ListReport title={t("nav.customerAdvances")}
        filters={<FilterBar>
          <FilterField label={t("inv.customer")}><SearchSelect value={customer} onChange={(e) => setCustomer(e.target.value)}><option value="">{t("ui.all")}</option>
            {customers.map((c) => <option data-search={c.tin ?? undefined} key={c.id} value={c.id}>{c.name}</option>)}</SearchSelect></FilterField>
          <FilterField label={t("clock.show")}><label className="check"><input type="checkbox" checked={onlyOpen} onChange={(e) => setOnlyOpen(e.target.checked)} /> {t("adv.onlyOpen")}</label></FilterField>
        </FilterBar>}
        messages={<>
          <p className="muted small">{t("adv.hint")}</p>
          {held > 0 && <div className="kpis kpis-gap"><div className="kpi"><div className="kpi-label">{t("adv.held")}</div><div className="kpi-value">{formatMoney(held)}</div></div></div>}
        </>}
        tableTitle={t("nav.customerAdvances")} count={rows.length}
        toolbar={may.create && <button onClick={() => { receive.reset(); setReceiving(true); }}>{t("adv.receive")}</button>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("inv.customer")}</th><th className="num">{t("cash.amount")}</th>
              <th className="num">{t("adv.vat")}</th><th className="num">{t("adv.remaining")}</th><th>{t("adv.appliedTo")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((a) => (
              <tr key={a.id}>
                <td data-label={t("fields.number")} className="mono">{a.number}{a.orderReference && <div className="muted small" title={t("adv.order")}>{a.orderReference}</div>}</td>
                <td data-label={t("attendance.date")}>{date(a.postingDate)}</td>
                <td data-label={t("inv.customer")}>{a.customerName}{a.reference && <div className="muted small">{a.reference}</div>}</td>
                <td data-label={t("cash.amount")} className="num">{formatAmount(a.amount)}</td>
                <td data-label={t("adv.vat")} className="num">{a.vatAmount ? formatAmount(a.vatAmount) : "—"}</td>
                <td data-label={t("adv.remaining")} className="num strong">{a.status === "Submitted" ? formatAmount(a.remaining) : "—"}</td>
                <td data-label={t("adv.appliedTo")} className="small">{a.applications.map((x) => `${x.invoiceNumber} (${formatAmount(x.amount)})`).join(", ") || "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={a.status === "Cancelled" ? "neutral" : a.remaining > 0 ? "information" : "positive"}>
                  {t(a.status === "Cancelled" ? "status.Cancelled" : a.remaining > 0 ? "adv.open" : "adv.used")}</ObjectStatus></td>
                <td className="actions">
                  <Link to="/print/customer-advance/$id" params={{ id: a.id }} className="link-button">{t("print.print")}</Link>
                  {may.create && a.status === "Submitted" && a.remaining > 0 && <button className="link-button" onClick={() => { act.reset(); setApplying(a); }}>{t("adv.apply")}</button>}
                  {may.cancel && a.status === "Submitted" && a.applications.length === 0 &&
                    <button className="link-button" data-confirm={t("adv.confirmCancel")} onClick={() => act.mutate({ id: a.id, path: "cancel" })}>{t("cancelDoc.advance")}</button>}
                </td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
        {act.isError && !applying && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
      </ListReport>

      <Dialog open={receiving} title={t("adv.receive")} onClose={() => setReceiving(false)}
        footer={<><button type="submit" form="adv-form" disabled={receive.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setReceiving(false)}>{t("common.cancel")}</button></>}>
        <form id="adv-form" className="dialog-form" onSubmit={onReceive}>
          <p className="muted small">{t("adv.receiveHint")}</p>
          <div className="form-columns">
            <label>{t("inv.customer")}<span className="required" aria-hidden>*</span><SearchSelect name="customerId" required defaultValue={search.customer ?? ""}><option value="" disabled>—</option>
              {customers.map((c) => <option data-search={c.tin ?? undefined} key={c.id} value={c.id}>{c.name}</option>)}</SearchSelect></label>
            <label>{t("attendance.date")}<span className="required" aria-hidden>*</span><DateField name="postingDate" required defaultValue={todayIso()} /></label>
            <label>{t("adv.amountReceived")}<span className="required" aria-hidden>*</span><input type="number" name="amount" min={0.01} step="0.01" required /></label>
            <label>{t("adv.into")}<select name="bank" defaultValue=""><option value="">{t("adv.mainBank")}</option>
              {banks.data?.map((b) => <option key={b.id} value={b.ledgerAccountCode}>{b.name} · {b.ledgerAccountCode}</option>)}<option value="1110">{t("adv.cash")}</option></select></label>
            <label>{t("adv.order")}<input name="order" maxLength={60} defaultValue={search.order ?? ""} placeholder="SO-…" /></label>
            <label>{t("adv.reference")}<input name="reference" maxLength={140} /></label>
          </div>
          {receive.isError && <MessageStrip tone="negative">{receive.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!applying} title={applying ? `${t("adv.apply")} · ${applying.number}` : ""} onClose={() => setApplying(null)}
        footer={<><button type="submit" form="adv-apply" disabled={act.isPending || !open.data?.length}>{t("adv.apply")}</button><button className="secondary" onClick={() => setApplying(null)}>{t("common.cancel")}</button></>}>
        {applying && <form id="adv-apply" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget);
          act.mutate({ id: applying.id, path: "apply", body: { invoiceId: f.get("invoiceId"), amount: f.get("amount") ? Number(f.get("amount")) : null } }); }}>
          <p className="small">{t("adv.applyHint", { remaining: formatMoney(applying.remaining) })}</p>
          {open.data?.length ? <>
            <label>{t("nav.invoices")}<select name="invoiceId" required>{open.data.map((i) => <option key={i.id} value={i.id}>{i.number} · {date(i.postingDate)} · {t("adv.owed")} {formatMoney(i.outstanding)}{i.orderReference ? ` · ${i.orderReference}` : ""}</option>)}</select></label>
            <label>{t("cash.amount")} <span className="muted small">({t("adv.amountHint")})</span><input type="number" name="amount" min={0.01} step="0.01" /></label>
          </> : <div className="empty">{open.isPending ? t("common.loading") : t("adv.noInvoice")}</div>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>}
      </Dialog>
    </>
  );
}
