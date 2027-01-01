import { useEffect, useState, type FormEvent } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { UnitChoice } from "../../../app/Units";
import { rateFor, rest, sizeOf, written } from "../../../lib/units";
import { useSession } from "../../../app/context";
import { api, post, put } from "../../../lib/api";
import { formSource, keepsParticulars, submitOrKeepDraft } from "../../../lib/lifecycle";
import { FormModeNote } from "../../../app/Lifecycle";
import { formatMoney, todayIso } from "../../../lib/ethiopian";
import { can, withholdingApplies, type AccountDto, type InvoiceDto, type TransportOrderDto } from "../../../lib/types";
import { DynamicPage, flash, FormStep, FormStepFooter, FormStepper, MessageStrip, useFormSteps } from "../../../ui/fiori";
import { useInvoiceRefresh, type Kind } from "./shared";
import { useItems, useParties, usePurchaseOrder, useSalesOrder } from "../../../lib/queries";
import { DateField } from "../../../app/DateField";
import { SearchSelect } from "../../../ui/SearchSelect";
import { FormRule } from "../../../app/FormCheck";
import { NewParty } from "../../../app/NewParty";
import { InvoiceTotals } from "./InvoiceTotals";

type Line = { itemId: string; unit: string; description: string; quantity: string; rate: string; accountCode: string; isService: boolean; vatApplicable: boolean };
const emptyLine = (kind: Kind): Line => ({ itemId: "", unit: "", description: "", quantity: "1", rate: "", accountCode: kind === "Sales" ? "4100" : "", isService: false, vatApplicable: true });

/** A new invoice as a page in create mode, with Save and Cancel in the footer bar. */
export function InvoiceCreate() {
  const { t } = useTranslation();
  const steps = useFormSteps(3);
  const { me, company } = useSession();
  const navigate = useNavigate();
  const search = useSearch({ from: "/accounting/invoices/new" });
  const { kind, po, so, transport } = search;
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode); // editing a draft or correcting a cancelled invoice keeps its date, references and seller
  const trip = useQuery({ queryKey: ["transport-order", transport], queryFn: () => api<TransportOrderDto>(`/api/buying/transport/orders/${transport}`), enabled: !!transport });
  // Copying: same party and lines, dated today. Not copied: the supplier's invoice number (each tax invoice is recorded once), the order it billed,
  // the due date and the withholding receipt; VAT and withholding are worked out again on save from the party as it is now.
  const source = useQuery({ queryKey: ["invoice", sourceId], queryFn: () => api<InvoiceDto>(`/api/accounting/invoices/${sourceId}`), enabled: !!sourceId });
  const order = usePurchaseOrder(po);
  const salesOrder = useSalesOrder(so);
  const [partyId, setPartyId] = useState(search.party ?? "");
  const [supplierNumber, setSupplierNumber] = useState("");
  const sales = kind === "Sales";
  const [lines, setLines] = useState<Line[]>([emptyLine(kind)]);
  const parties = useParties();
  const items = useItems();
  useEffect(() => {
    // Billing a purchase order: its supplier and what is not billed yet, on 2150 for stock items (cleared against the goods received).
    if (!order.data || !items.data) return; // whether a line is goods or a service comes from the item
    setPartyId(order.data.supplierId);
    setLines(order.data.lines.filter((l) => l.qty > l.billedQty).map((l) => {
      const item = items.data?.find((x) => x.id === l.itemId);
      const { unit, qty, rate } = rest(l, l.qty - l.billedQty, item);
      return { itemId: l.itemId, unit, description: l.itemName, quantity: qty, rate,
        accountCode: item?.isStockItem ? "2150" : "", isService: !item?.isStockItem, vatApplicable: true };
    }));
  }, [order.data, items.data, items.isLoading]);
  useEffect(() => {
    // Invoicing a sales order: its customer and what is not invoiced yet.
    if (!salesOrder.data || items.isLoading) return;
    setPartyId(salesOrder.data.customerId);
    setLines(salesOrder.data.lines.filter((l) => l.qty > l.billedQty).map((l) => {
      // The price after the order's discount, in the unit the order was written in.
      const { unit, qty, rate } = rest({ ...l, unitRate: l.unit ? written(l, l.discountPercent).rate : null }, l.qty - l.billedQty, items.data?.find((x) => x.id === l.itemId));
      return { itemId: l.itemId, unit, description: l.itemName, quantity: qty, rate, accountCode: "4100", isService: false, vatApplicable: true };
    }));
  }, [salesOrder.data, items.data, items.isLoading]);
  useEffect(() => {
    // The transporter's bill for a transport order: the freight as one service line (3% withheld above ETB 10,000), on 2150 for goods bought
    // (cleared into their cost by a landed cost) or 6400 Freight and Transport.
    if (!trip.data) return;
    const o = trip.data;
    setPartyId(o.transporterId);
    setLines([{ itemId: "", unit: "", description: `Freight ${o.number}${o.plateNumber ? `, truck ${o.plateNumber}` : ""}: ${o.quintals} qt × ${o.distanceKm} km × ${o.ratePerQuintalKm}`,
      quantity: "1", rate: String(o.amount), accountCode: o.billAccountCode, isService: true, vatApplicable: true }]);
  }, [trip.data]);
  useEffect(() => {
    if (!source.data || items.isLoading) return;
    setPartyId(source.data.partyId);
    setLines(source.data.lines.map((l) => {
      const { unit, qty, rate } = rest({ ...l, qty: l.quantity }, l.quantity, items.data?.find((x) => x.id === l.itemId));
      return { itemId: l.itemId ?? "", unit, description: l.description, quantity: qty, rate, accountCode: l.accountCode, isService: l.isService, vatApplicable: l.vatApplicable };
    }));
  }, [source.data, items.data, items.isLoading]);
  const [withholds, setWithholds] = useState(false);
  const [typedDate, setTypedDate] = useState<string | null>(null); // the invoice date once changed: the totals use the tax rules of that day
  useEffect(() => { if (source.data) setWithholds(source.data.withholdingAmount > 0); }, [source.data]);
  useEffect(() => { if (source.data && keeps) setSupplierNumber(source.data.supplierInvoiceNumber ?? ""); }, [source.data, keeps]);
  const [adding, setAdding] = useState<string | null>(null); // the name typed for a customer or supplier not there yet
  const refresh = useInvoiceRefresh();
  const accounts = useQuery({
    queryKey: ["accounts", company?.id],
    queryFn: () => api<AccountDto[]>(`/api/accounting/accounts?companyId=${company!.id}`),
    enabled: !!company,
  });
  const create = useMutation({
    mutationFn: async ({ body, submit }: { body: Record<string, unknown>; submit: boolean }) => {
      let inv: InvoiceDto;
      if (mode === "edit") inv = await put<InvoiceDto>(`/api/accounting/invoices/${sourceId}`, body);
      else {
        inv = await post<InvoiceDto>("/api/accounting/invoices", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
        if (transport) await post(`/api/buying/transport/orders/${transport}/bill`, { invoiceId: inv.id }); // link the bill to its transport order
      }
      if (!submit) return inv;
      const draft = inv;
      return submitOrKeepDraft(mode, () => post<InvoiceDto>(`/api/accounting/invoices/${draft.id}/submit`),
        () => { refresh(); void navigate({ to: "/accounting/invoices/new", search: { kind, edit: draft.id }, replace: true }); });
    },
    onSuccess: (inv) => {
      refresh();
      if (inv.status === "Submitted") flash(t("inv.submitted", { number: inv.number }));
      void navigate({ to: "/accounting/invoices/$id", params: { id: inv.id } });
    },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;

  const partyList = parties.data?.filter((p) => p.type === "Both" || p.type === (sales ? "Customer" : "Supplier")) ?? [];
  // A supplier without a TIN who gives no invoice: the company makes out a purchase voucher naming the seller, so who sold is asked for here.
  const party = partyList.find((p) => p.id === partyId);
  // Withholding only in B2B and B2G dealings: a B2C or G2C party is never withheld on.
  const noWithholding = !!party && !withholdingApplies(party.transactionType);
  const needsVoucher = !sales && !!party && !party.tin && !supplierNumber.trim();
  const postable = accounts.data?.filter((a) => !a.isGroup && (sales ? a.rootType === "Income" : ["Expense", "Asset"].includes(a.rootType) || a.code === "2150")) ?? [];
  const pickItem = (i: number, itemId: string) => {
    const item = items.data?.find((x) => x.id === itemId);
    setLine(i, item
      ? { itemId, unit: (sales ? item.sellingUnit : item.buyingUnit) ?? "", description: item.name, isService: !item.isStockItem, accountCode: sales ? "4100" : item.isStockItem ? "2150" : shown(i).accountCode }
      : { itemId: "", unit: "" });
  };
  const itemOf = (l: Line) => items.data?.find((x) => x.id === l.itemId);
  const shown = (i: number) => lines[i]!;
  const setLine = (i: number, patch: Partial<Line>) => setLines((ls) => ls.map((l, j) => (j === i ? { ...l, ...patch } : l)));
  // A line nobody filled in is left out; any other needs its description and account, or it would be dropped without a word.
  const unused = (l: Line) => !l.itemId && !l.description.trim() && !Number(l.rate || 0);
  const net = lines.reduce((a, l) => a + Number(l.quantity || 0) * Number(l.rate || 0), 0);
  const back = () => void (keeps && sourceId ? navigate({ to: "/accounting/invoices/$id", params: { id: sourceId } }) : navigate({ to: "/accounting/invoices", search: { kind } }));
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({ submit: steps.how.current === "submit", body: {
      kind, companyId: company.id, partyId: f.get("partyId"), postingDate: f.get("postingDate"), dueDate: f.get("dueDate") || null,
      supplierInvoiceNumber: supplierNumber.trim() || null,
      seller: needsVoucher ? { name: f.get("sellerName") || null, idNumber: f.get("sellerIdNumber") || null, address: f.get("sellerAddress") || null,
        phone: f.get("sellerPhone") || null } : null, customerWithholds: sales && !noWithholding && withholds,
      orderReference: order.data?.number ?? salesOrder.data?.number ?? (keeps ? source.data?.orderReference : null) ?? null,
      lines: lines.filter((l) => !unused(l)).map((l) => ({ ...l, itemId: l.itemId || null, unit: l.unit || null, quantity: Number(l.quantity), rate: Number(l.rate || 0) })),
    } });
  };
  const blocked = create.isPending || (keeps && !source.data) || (mode === "edit" && source.data?.status !== "Draft");

  return (
    <DynamicPage
      title={mode === "edit" || mode === "amend" ? t(`lifecycle.${mode}Title`, { number: source.data?.number ?? "" }) : t(sales ? "inv.newSales" : "inv.newPurchase")}
      breadcrumb={<Link to="/accounting/invoices" search={{ kind }}>{t("nav.invoices")}</Link>}
      footer={<FormStepFooter steps={steps} onCancel={back} error={create.isError ? create.error.message : undefined} finish={<>
        <button type="button" className={can(me, "accounting.invoices.submit") ? "secondary" : undefined} disabled={blocked} onClick={() => steps.finish("draft")}>
          {t(mode === "edit" ? "lifecycle.saveChanges" : "inv.saveDraft")}</button>
        {can(me, "accounting.invoices.submit") && <button type="button" disabled={blocked} onClick={() => steps.finish("submit")}>{t("ui.saveAndSubmit")}</button>}
      </>} />}
    >
      {order.data && <MessageStrip tone="information">{t("buy.billingAgainst", { number: order.data.number, supplier: order.data.supplierName })}</MessageStrip>}
      {source.data && mode === "copy" && <MessageStrip tone="information">{t("copy.from", { number: source.data.number })}{!sales && <> {t("copy.supplierNumber")}</>}</MessageStrip>}
      {source.data && <FormModeNote mode={mode} number={source.data.number} status={source.data.status} />}
      {source.isError && <MessageStrip tone="negative">{source.error.message}</MessageStrip>}
      {salesOrder.data && <MessageStrip tone="information">{t("sell.invoicingAgainst", { number: salesOrder.data.number, customer: salesOrder.data.customerName })}</MessageStrip>}
      <FormStepper steps={steps} titles={[t("ui.general"), t("ui.lines"), t("ui.review")]} />
      <form id="invoice-create" ref={steps.formRef} onSubmit={onSubmit}>
        <FormStep steps={steps} index={0}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t(sales ? "inv.customer" : "inv.supplier")}<span className="required" aria-hidden>*</span>
              <SearchSelect name="partyId" required value={partyId} onChange={(e) => setPartyId(e.target.value)}
                create={can(me, "core.parties.create") ? { label: t(sales ? "pick.newCustomer" : "pick.newSupplier"), onCreate: setAdding } : undefined}>
                <option value="" disabled>—</option>
                {partyList.map((p) => <option data-search={p.tin ?? undefined} key={p.id} value={p.id}>{p.name}{p.tin ? ` · ${p.tin}` : ""}</option>)}
              </SearchSelect>
            </label>
            <label>{t("attendance.date")}<span className="required" aria-hidden>*</span><DateField key={`d${source.data?.id ?? ""}`} name="postingDate" defaultValue={keeps && source.data ? source.data.postingDate : todayIso()} required onChange={(e) => setTypedDate(e.target.value)} /></label>
            <label>{t("inv.dueDate")}<DateField key={`due${source.data?.id ?? ""}`} name="dueDate" defaultValue={keeps && source.data ? source.data.dueDate : undefined} /></label>
            {sales && noWithholding ? null : sales
              ? <label className="check"><input type="checkbox" checked={withholds} onChange={(e) => setWithholds(e.target.checked)} /> {t("inv.customerWithholds")}</label>
              : <label>{t("inv.supplierInvoiceNumber")}<input name="supplierInvoiceNumber" maxLength={60} value={supplierNumber} onChange={(e) => setSupplierNumber(e.target.value)} /></label>}
          </div>
        </section>
        {needsVoucher && (
          <section className="object-section">
            <h2>{t("voucher.sellerSection")}</h2>
            <MessageStrip tone="information">{t("voucher.sellerHint")}</MessageStrip>
            <div className="form-columns">
              <label>{t("voucher.sellerName")}<input name="sellerName" maxLength={140} placeholder={party?.name} defaultValue={keeps ? source.data?.sellerName : undefined} /></label>
              <label>{t("voucher.idNumber")}<input name="sellerIdNumber" maxLength={60} defaultValue={keeps ? source.data?.sellerIdNumber : undefined} /></label>
              <label>{t("voucher.address")}<input name="sellerAddress" maxLength={200} defaultValue={keeps ? source.data?.sellerAddress : undefined} /></label>
              <label>{t("voucher.phone")}<input name="sellerPhone" type="tel" maxLength={40} defaultValue={keeps ? source.data?.sellerPhone : undefined} /></label>
            </div>
          </section>
        )}
        </FormStep>
        <FormStep steps={steps} index={1}>
        <FormRule ok={net > 0} message={t("formCheck.lines")} />
        <section className="object-section">
          <h2>{t("ui.lines")}</h2>
          <table className="table edit-table">
            <thead><tr><th>{t("nav.items")}</th><th>{t("cash.description")}</th><th className="num">{t("inv.qty")}</th><th className="num">{t("inv.rate")}</th><th>{t("acc.code")}</th>
              <th>{t("inv.service")}</th><th>{t("inv.vat")}</th><th className="num">{t("cash.amount")}</th><th /></tr></thead>
            <tbody>
              {lines.map((l, i) => (
                <tr key={i}>
                  <td><SearchSelect aria-label={t("nav.items")} value={l.itemId} onChange={(e) => pickItem(i, e.target.value)}>
                    <option value="">—</option>{items.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name}</option>)}
                  </SearchSelect></td>
                  <td><input aria-label={t("cash.description")} required={!unused(l)} value={l.description} onChange={(e) => setLine(i, { description: e.target.value })} /></td>
                  <td><input aria-label={t("inv.qty")} className="num" type="number" step="0.001" min="0" value={l.quantity} onChange={(e) => setLine(i, { quantity: e.target.value })} />
                    <UnitChoice item={itemOf(l)} value={l.unit} qty={l.quantity} onChange={(unit) => setLine(i, { unit, rate: rateFor(l.rate, sizeOf(itemOf(l), l.unit), sizeOf(itemOf(l), unit)) })} /></td>
                  <td><input aria-label={t("inv.rate")} className="num" type="number" step="any" min="0" value={l.rate} onChange={(e) => setLine(i, { rate: e.target.value })} /></td>
                  <td>
                    <SearchSelect aria-label={t("acc.code")} required={!unused(l)} value={l.accountCode} onChange={(e) => setLine(i, { accountCode: e.target.value })}>
                      <option value="">—</option>
                      {postable.map((a) => <option key={a.id} value={a.code}>{a.code} · {a.name}</option>)}
                    </SearchSelect>
                  </td>
                  <td><input type="checkbox" aria-label={t("inv.service")} checked={l.isService} onChange={(e) => setLine(i, { isService: e.target.checked })} /></td>
                  <td><input type="checkbox" aria-label={t("inv.vat")} checked={l.vatApplicable} onChange={(e) => setLine(i, { vatApplicable: e.target.checked })} /></td>
                  <td className="num">{formatMoney(Number(l.quantity || 0) * Number(l.rate || 0))}</td>
                  <td>{lines.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => setLines((ls) => ls.filter((_, j) => j !== i))}>×</button>}</td>
                </tr>
              ))}
            </tbody>
            <tfoot><tr><td colSpan={7}><button type="button" className="secondary" onClick={() => setLines((ls) => [...ls, emptyLine(kind)])}>{t("acc.addLine")}</button></td>
              <td className="num">{formatMoney(net)}</td><td /></tr></tfoot>
          </table>
          {!sales && party && !party.tin && !noWithholding && <MessageStrip tone="critical">{t("party.noTinRate", { name: party.name })}</MessageStrip>}
          {noWithholding && <MessageStrip tone="information">{t("party.noWithholding", { name: party.name, type: party.transactionType })}</MessageStrip>}
          {!sales && <MessageStrip tone="information">{t("inv.stockItemHint")}</MessageStrip>}
        </section>
        </FormStep>
        <FormStep steps={steps} index={2}>
        <section className="object-section sheet-totals">
          <h2>{t("inv.totals")}</h2>
          <InvoiceTotals kind={kind} partyId={partyId} postingDate={typedDate || (keeps && source.data ? source.data.postingDate : todayIso())} customerWithholds={sales && !noWithholding && withholds} lines={lines} />
          <p className="review-note">{t("inv.draftHint")}</p>
        </section>
        </FormStep>
      </form>
      <NewParty open={adding !== null} name={adding ?? ""} type={sales ? "Customer" : "Supplier"} onClose={() => setAdding(null)} onSaved={(p) => { setAdding(null); setPartyId(p.id); }} />
    </DynamicPage>
  );
}
