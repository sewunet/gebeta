import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Qty, UnitChoice } from "../../app/Units";
import { rateFor, rest, sizeOf, tidy, written } from "../../lib/units";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formSource, keepsParticulars, stateSteps } from "../../lib/lifecycle";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type CustomerAdvanceDto, type SalesOrderDto } from "../../lib/types";
import { CreditWarning } from "../../app/credit";
import { usePriceLookup } from "../../lib/prices";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, type Tone, useStepFlow, PageLoading } from "../../ui/fiori";
import { ChildTable, movedRow, withoutRows } from "../../ui/DocForm";
import { currentMonth, monthRange } from "../payroll/month";
import { useItems, useParties, useSalesOrder, useWarehouses } from "../../lib/queries";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { relatedSection } from "../../app/related";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";
import { FormRule } from "../../app/FormCheck";
import { NewParty } from "../../app/NewParty";

const TONE: Record<SalesOrderDto["state"], Tone> = {
  Draft: "critical", ToDeliverAndBill: "information", ToDeliver: "information", ToBill: "information", Completed: "positive", Closed: "neutral", Cancelled: "negative",
};

/** List report of purchase orders with their fulfilment. */
export function SalesOrders() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = monthRange(currentMonth());
  const [from, setFrom] = useState(month.start);
  const [to, setTo] = useState(month.end);
  const [state, setState] = useState("");
  const [search, setSearch] = useState("");
  const orders = useQuery({
    queryKey: ["sales-orders", company?.id, from, to],
    queryFn: () => api<SalesOrderDto[]>(`/api/selling/sales-orders?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && from <= to,
  });
  const rows = useMemo(() => (orders.data ?? []).filter((o) => (!state || o.state === state || (state === "open" && ["ToDeliverAndBill", "ToDeliver", "ToBill"].includes(o.state)))
    && (!search.trim() || [o.number, o.customerName, ...o.lines.map((l) => l.itemCode)].some((v) => v?.toLowerCase().includes(search.trim().toLowerCase())))), [orders.data, state, search]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.salesOrders")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("sell.searchHint")} /></FilterField>
          <FilterField label={t("fields.status")}>
            <select value={state} onChange={(e) => setState(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="open">{t("inv.open")}</option>
              {(Object.keys(TONE) as SalesOrderDto["state"][]).map((s) => <option key={s} value={s}>{t(`sell.states.${s}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("periods.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("periods.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.salesOrders")}
      count={rows.length}
      toolbar={can(me, "selling.orders.create") && <button onClick={() => void navigate({ to: "/selling/orders/new" })}>{t("sell.newOrder")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("inv.customer")}</th><th>{t("sell.deliveryDate")}</th>
            <th className="num">{t("inv.net")}</th><th className="num">{t("sell.delivered")}</th><th className="num">{t("sell.billed")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((o) => (
            <tr key={o.id} className="navigable" onClick={() => void navigate({ to: "/selling/orders/$id", params: { id: o.id } })}>
              <td data-label={t("fields.number")}><Link to="/selling/orders/$id" params={{ id: o.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{o.number}</span></Link></td>
              <td data-label={t("attendance.date")}>{formatDate(o.orderDate, me.calendar, am)}</td>
              <td data-label={t("inv.customer")}>{o.customerName}</td>
              <td data-label={t("sell.deliveryDate")}>{formatDate(o.deliveryDate, me.calendar, am)}</td>
              <td data-label={t("inv.net")} className="num">{formatMoney(o.netTotal)}</td>
              <td data-label={t("sell.delivered")} className="num">{o.status === "Draft" ? "" : `${o.percentDelivered}%`}</td>
              <td data-label={t("sell.billed")} className="num">{o.status === "Draft" ? "" : `${o.percentBilled}%`}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={TONE[o.state]}>{t(`sell.states.${o.state}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{orders.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Line = { itemId: string; unit: string; qty: string; rate: string; discount: string; warehouseId: string; auto?: string };

/** A new purchase order. */
export function SalesOrderCreate() {
  const { t } = useTranslation();
  const flow = useStepFlow("po-create");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const parties = useParties();
  const items = useItems();
  const warehouses = useWarehouses();
  const [lines, setLines] = useState<Line[]>([{ itemId: "", unit: "", qty: "", rate: "", discount: "", warehouseId: "" }]);
  const [adding, setAdding] = useState<string | null>(null); // the name typed for someone not there yet
  const [customerId, setCustomerId] = useState("");
  // Copying an order: same customer, items, quantities, rates and warehouses; dated today. Editing a draft or amending a cancelled order keeps its dates and remark.
  const { mode, sourceId } = formSource(useSearch({ from: "/selling/orders/new" }));
  const keeps = keepsParticulars(mode);
  const source = useSalesOrder(sourceId);
  const s = source.data;
  const kept = keeps ? s : undefined;
  useEffect(() => {
    if (!source.data || items.isLoading) return;
    setCustomerId(source.data.customerId);
    setLines(source.data.lines.map((l) => ({ itemId: l.itemId, ...rest({ ...l, rate: l.listRate || l.rate }, l.qty, items.data?.find((x) => x.id === l.itemId)), discount: l.discountPercent ? String(l.discountPercent) : "", warehouseId: l.warehouseId ?? "" })));
  }, [source.data, items.data, items.isLoading]);
  const create = useMutation({
    mutationFn: (body: object) => (mode === "edit" ? put<SalesOrderDto>(`/api/selling/sales-orders/${sourceId}`, body)
      : post<SalesOrderDto>("/api/selling/sales-orders", mode === "amend" ? { ...body, amendedFromId: sourceId } : body)),
    onSuccess: (o) => { void queryClient.invalidateQueries({ queryKey: ["sales-orders"] }); void navigate({ to: "/selling/orders/$id", params: { id: o.id } }); },
  });
  const lookup = usePriceLookup(customerId);
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const setLine = (i: number, patch: Partial<Line>) => setLines((ls) => ls.map((l, j) => (j === i ? { ...l, ...patch } : l)));
  /** Fills the rate from the customer's price list when the item or quantity changes, unless the rate was typed by hand. */
  const itemOf = (id: string) => items.data?.find((x) => x.id === id);
  const priceLine = (i: number, patch: Partial<Line>) => {
    const next = { ...lines[i]!, ...patch };
    const size = sizeOf(itemOf(next.itemId), next.unit);
    setLine(i, patch);
    if (next.itemId && (!next.rate || next.auto)) {
      void lookup(next.itemId, Number(next.qty || 1) * size).then((p) => { if (p?.rate != null) setLine(i, { rate: String(tidy(p.rate * size)), auto: p.priceList ?? "" }); });
    }
  };
  const net = (l: Line) => Number(l.qty || 0) * Number(l.rate || 0) * (1 - Number(l.discount || 0) / 100);
  const total = lines.reduce((a, l) => a + net(l), 0);
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, customerId: f.get("customerId"), orderDate: f.get("orderDate"), deliveryDate: f.get("deliveryDate") || null, remark: f.get("remark") || null,
      lines: lines.filter((l) => l.itemId && Number(l.qty) > 0).map((l) => ({ itemId: l.itemId, unit: l.unit || null, qty: Number(l.qty), rate: Number(l.rate || 0), discountPercent: l.discount ? Number(l.discount) : null, warehouseId: l.warehouseId || null })),
    });
  };

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("sell.newOrder")}
      breadcrumb={<Link to="/selling/orders">{t("nav.salesOrders")}</Link>}
      footer={flow.footer({ onCancel: () => void (keeps && sourceId ? navigate({ to: "/selling/orders/$id", params: { id: sourceId } }) : navigate({ to: "/selling/orders" })), before: <>{create.isError && <span className="error">{create.error.message}</span>}<span className="muted">{t("inv.net")} {formatMoney(total)}</span></>, finish: <><button type="submit" form="po-create" disabled={create.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("inv.saveDraft")}</button></> })}
    >
      {s && mode === "copy" && <MessageStrip tone="information">{t("copy.from", { number: s.number ?? "" })}</MessageStrip>}
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="po-create" onSubmit={onSubmit} key={kept?.id ?? "new"}>
        <FormRule ok={total > 0} message={t("formCheck.lines")} />
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("inv.customer")}<span className="required" aria-hidden>*</span>
              <SearchSelect name="customerId" required value={customerId} onChange={(e) => setCustomerId(e.target.value)}
                create={can(me, "core.parties.create") ? { label: t("pick.newCustomer"), onCreate: setAdding } : undefined}>
                <option value="" disabled>—</option>
                {parties.data?.filter((p) => p.type !== "Supplier").map((p) => <option data-search={p.tin ?? undefined} key={p.id} value={p.id}>{p.name}</option>)}
              </SearchSelect>
            </label>
            <label>{t("attendance.date")}<span className="required" aria-hidden>*</span><DateField name="orderDate" defaultValue={kept?.orderDate ?? todayIso()} required /></label>
            <label>{t("sell.deliveryDate")}<DateField name="deliveryDate" defaultValue={kept?.deliveryDate} /></label>
            <label>{t("acc.remark")}<input name="remark" defaultValue={kept?.remark ?? ""} /></label>
          </div>
          <CreditWarning customerId={customerId} orderNet={Math.round(total * 100) / 100} />
        </section>
        <section className="object-section">
          <h2>{t("ui.lines")}</h2>
          <ChildTable label={t("ui.lines")} rows={lines} footer={{ amount: formatMoney(total) }}
            onAdd={() => setLines((ls) => [...ls, { itemId: "", unit: "", qty: "", rate: "", discount: "", warehouseId: "" }])}
            onRemove={(gone) => setLines((ls) => withoutRows(ls, gone, () => ({ itemId: "", unit: "", qty: "", rate: "", discount: "", warehouseId: "" })))}
            onMove={(from, to) => setLines((ls) => movedRow(ls, from, to))}
            columns={[
              { key: "item", label: t("nav.items"), required: true, cell: (l, i) => (
                <SearchSelect aria-label={t("nav.items")} value={l.itemId} onChange={(e) => priceLine(i, { itemId: e.target.value, unit: itemOf(e.target.value)?.sellingUnit ?? "" })} required={i === 0}>
                  <option value="">—</option>{items.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name} ({x.uom})</option>)}
                </SearchSelect>) },
              { key: "qty", label: t("stock.qty"), num: true, cell: (l, i) => <>
                <input aria-label={t("stock.qty")} className="num" type="number" step="0.001" min="0" value={l.qty} onChange={(e) => priceLine(i, { qty: e.target.value })} />
                <UnitChoice item={itemOf(l.itemId)} value={l.unit} qty={l.qty} onChange={(unit) => priceLine(i, { unit, rate: rateFor(l.rate, sizeOf(itemOf(l.itemId), l.unit), sizeOf(itemOf(l.itemId), unit)) })} /></> },
              { key: "rate", label: t("inv.rate"), num: true, cell: (l, i) => <>
                <input aria-label={t("inv.rate")} className="num" type="number" step="any" min="0" value={l.rate} onChange={(e) => setLine(i, { rate: e.target.value, auto: undefined })} />
                {l.auto && <div className="muted small">{l.auto}</div>}</> },
              { key: "discount", label: t("qtn.discount"), num: true, cell: (l, i) =>
                <input aria-label={t("qtn.discount")} className="num" type="number" step="0.5" min="0" max="100" value={l.discount} onChange={(e) => setLine(i, { discount: e.target.value })} /> },
              { key: "from", label: t("stock.from"), cell: (l, i) => (
                <select aria-label={t("stock.from")} value={l.warehouseId} onChange={(e) => setLine(i, { warehouseId: e.target.value })}>
                  <option value="">—</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}
                </select>) },
              { key: "amount", label: t("cash.amount"), num: true, cell: (l) => formatMoney(net(l)) },
            ]} />
        </section>
      </form>
      <NewParty open={adding !== null} name={adding ?? ""} type="Customer" onClose={() => setAdding(null)} onSaved={(p) => { setAdding(null); setCustomerId(p.id); }} />
    </DynamicPage>
  );
}

/** Object page of a purchase order: fulfilment per line, and the actions that continue it in Stock and Accounting. */
export function SalesOrderDetail() {
  const { t, i18n } = useTranslation();
  const { me, modules } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/selling/orders/$id" });
  const [notice, setNotice] = useState<string | null>(null);
  const order = useSalesOrder(id);
  const { company } = useSession();
  const advances = useQuery({ queryKey: ["advances", company?.id, "order", order.data?.number],
    queryFn: () => api<CustomerAdvanceDto[]>(`/api/accounting/advances?companyId=${company!.id}&orderReference=${encodeURIComponent(order.data!.number!)}`),
    enabled: !!company && !!order.data?.number && modules.some((m) => m.id === "accounting") && can(me, "accounting.invoices.read") });
  const act = useMutation({
    mutationFn: (action: "submit" | "cancel" | "close" | "reopen") => post<SalesOrderDto>(`/api/selling/sales-orders/${id}/${action}`),
    onSuccess: (o) => { queryClient.setQueryData(["sales-order", id], o); void queryClient.invalidateQueries({ queryKey: ["sales-orders"] }); setNotice(t(`sell.states.${o.state}`)); },
  });
  if (order.isPending) return <PageLoading />;
  if (order.isError) return <MessageStrip tone="negative">{order.error.message}</MessageStrip>;
  const o = order.data;
  const am = i18n.language === "am";
  const open = ["ToDeliverAndBill", "ToDeliver", "ToBill"].includes(o.state);
  const has = (m: string) => modules.some((x) => x.id === m);

  return (
    <ObjectPage
      steps={stateSteps(t, [t("status.Draft"), t("status.Submitted"), t("steps.delivered"), t("steps.invoiced")], o.state, { Draft: 0, ToDeliverAndBill: 1, ToDeliver: 1, ToBill: 2, Completed: 3, Closed: 3, Cancelled: 1 }, { Cancelled: "status.Cancelled" })}
      breadcrumb={<Link to="/selling/orders">{t("nav.salesOrders")}</Link>}
      title={o.number ?? t("status.Draft")}
      subtitle={o.customerName}
      status={<ObjectStatus tone={TONE[o.state]}>{t(`sell.states.${o.state}`)}</ObjectStatus>}
      kpis={[
        { label: t("inv.net"), value: formatMoney(o.netTotal) },
        { label: t("sell.delivered"), value: `${o.percentDelivered}%`, tone: o.percentDelivered >= 100 ? "positive" : undefined },
        { label: t("sell.billed"), value: `${o.percentBilled}%`, tone: o.percentBilled >= 100 ? "positive" : undefined },
        { label: t("sell.deliveryDate"), value: formatDate(o.deliveryDate, me.calendar, am), tone: open && o.deliveryDate < todayIso() && o.percentDelivered < 100 ? "negative" : undefined },
      ]}
      actions={<>
        <LifecycleActions doc={o} canWrite={can(me, "selling.orders.create")} open={(mode) => void navigate({ to: "/selling/orders/new", search: { [mode]: o.id } })}
          deletePath={`/api/selling/sales-orders/${o.id}`} onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["sales-orders"] }); void navigate({ to: "/selling/orders" }); }} />
        {can(me, "selling.orders.create") && <Link to="/selling/orders/new" search={{ copy: o.id }} className="button secondary">{t("copy.action")}</Link>}
        {o.status === "Draft" && can(me, "selling.orders.submit") && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
        {open && o.percentDelivered < 100 && has("stock") && can(me, "stock.entries.create") &&
          <button onClick={() => void navigate({ to: "/stock/entries/new", search: { purpose: "Issue", so: o.id } })}>{t("sell.deliver")}</button>}
        {o.status === "Submitted" && o.lines.some((l) => l.deliveredQty > 0) && has("stock") && can(me, "stock.entries.create") &&
          <button className="secondary" onClick={() => void navigate({ to: "/stock/entries/new", search: { purpose: "Receipt", so: o.id, ret: true } })}>{t("returns.goodsBack")}</button>}
        {o.status === "Submitted" && o.percentBilled > 0 && has("accounting") && can(me, "accounting.invoices.create") &&
          <Link to="/accounting/invoices" search={{ kind: "Sales" }} className="button secondary">{t("returns.creditNote")}</Link>}
        {open && o.percentBilled < 100 && has("accounting") && can(me, "accounting.invoices.create") &&
          <button className="secondary" onClick={() => void navigate({ to: "/accounting/invoices/new", search: { kind: "Sales", so: o.id } })}>{t("sell.bill")}</button>}
        {open && can(me, "selling.orders.submit") && <button className="secondary" onClick={() => act.mutate("close")} disabled={act.isPending}>{t("sell.close")}</button>}
        {o.state === "Closed" && can(me, "selling.orders.submit") && <button className="secondary" onClick={() => act.mutate("reopen")} disabled={act.isPending}>{t("sell.reopen")}</button>}
        <More>{o.status === "Submitted" && o.percentDelivered === 0 && o.percentBilled === 0 && can(me, "selling.orders.cancel") &&
          <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.order")}</button>}</More>
          {o?.id && <Link to="/print/sales-order/$id" params={{ id: o.id }} className="button secondary">{t("print.print")}</Link>}
      </>}
      messages={<>
        {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={o} link={(to, number) => <Link to="/selling/orders/$id" params={{ id: to }}>{number}</Link>} />
        {o.status === "Draft" && <MessageStrip tone="critical">{t("sell.draftHint")}</MessageStrip>}
        {o.status === "Draft" && <CreditWarning customerId={o.customerId} orderNet={o.netTotal} />}
      </>}
      sections={[
        { id: "lines", title: t("ui.lines"), content: (
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("cash.amount")}</th>
              <th className="num">{t("sell.delivered")}</th><th className="num">{t("sell.billed")}</th></tr></thead>
            <tbody>{o.lines.map((l) => (
              <tr key={l.itemId}>
                <td><span className="mono">{l.itemCode}</span> · {l.itemName}</td><td className="num"><Qty line={l} /></td><td className="num">{formatMoney(written(l, l.discountPercent).rate ?? 0)}
                  {l.discountPercent ? <div className="muted small">{formatMoney(l.unitRate ?? l.listRate)} − {l.discountPercent}%</div> : null}</td>
                <td className="num">{formatMoney(l.amount)}</td>
                <td className="num"><ObjectStatus tone={l.deliveredQty >= l.qty ? "positive" : "neutral"}>{l.deliveredQty}{l.unit ? ` ${l.uom}` : ""}</ObjectStatus></td>
                <td className="num"><ObjectStatus tone={l.billedQty >= l.qty ? "positive" : "neutral"}>{l.billedQty}{l.unit ? ` ${l.uom}` : ""}</ObjectStatus></td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={3}>{t("common.total")}</td><td className="num">{formatMoney(o.netTotal)}</td><td /><td /></tr></tfoot>
          </table>
        ) },
        ...(advances.data && (advances.data.length > 0 || (o.status === "Submitted" && can(me, "accounting.payments.create"))) ? [{ id: "advances", title: t("nav.customerAdvances"), content: (
          <>
            {advances.data.length ? <table className="table">
              <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th className="num">{t("cash.amount")}</th><th className="num">{t("adv.remaining")}</th></tr></thead>
              <tbody>{advances.data.filter((a) => a.status === "Submitted").map((a) => <tr key={a.id}><td className="mono">{a.number}</td><td>{formatDate(a.postingDate, me.calendar, am)}</td>
                <td className="num">{formatMoney(a.amount)}</td><td className="num">{formatMoney(a.remaining)}</td></tr>)}</tbody>
            </table> : <p className="muted">{t("adv.noneForOrder")}</p>}
            {o.status === "Submitted" && can(me, "accounting.payments.create") &&
              <a className="button secondary" href={`/accounting/advances?order=${encodeURIComponent(o.number ?? "")}&customer=${o.customerId}`}>{t("adv.receive")}</a>}
          </>
        ) }] : []),
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("inv.customer"), value: o.customerName },
            { label: t("attendance.date"), value: formatDate(o.orderDate, me.calendar, am) },
            { label: t("sell.deliveryDate"), value: formatDate(o.deliveryDate, me.calendar, am) },
            { label: t("acc.remark"), value: o.remark },
          ]} />
        ) },
        ...relatedSection(t, id, o.number),
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "SalesOrder")
      ]}
    />
  );
}
