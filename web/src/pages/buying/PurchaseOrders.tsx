import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Qty, UnitChoice } from "../../app/Units";
import { rateFor, rest, sizeOf, written } from "../../lib/units";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type PurchaseOrderDto } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, type Tone, useStepFlow, PageLoading } from "../../ui/fiori";
import { currentMonth, monthRange } from "../payroll/month";
import { useBlanketAgreement, useItems, useMaterialRequest, useParties, usePurchaseOrder, useWarehouses } from "../../lib/queries";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { relatedSection } from "../../app/related";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";
import { FormRule } from "../../app/FormCheck";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formSource, keepsParticulars, stateSteps } from "../../lib/lifecycle";
import { NewParty } from "../../app/NewParty";

const TONE: Record<PurchaseOrderDto["state"], Tone> = {
  Draft: "critical", ToReceiveAndBill: "information", ToReceive: "information", ToBill: "information", Completed: "positive", Closed: "neutral", Cancelled: "negative",
};

/** List report of purchase orders with their fulfilment. */
export function PurchaseOrders() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = monthRange(currentMonth());
  const [from, setFrom] = useState(month.start);
  const [to, setTo] = useState(month.end);
  const [state, setState] = useState("");
  const [search, setSearch] = useState("");
  const orders = useQuery({
    queryKey: ["purchase-orders", company?.id, from, to],
    queryFn: () => api<PurchaseOrderDto[]>(`/api/buying/purchase-orders?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && from <= to,
  });
  const [policyOpen, setPolicyOpen] = useState(false);
  const queryClient = useQueryClient();
  const policy = useQuery({ queryKey: ["approval-policy", company?.id], queryFn: () => api<{ threshold: number | null }>(`/api/buying/approval-policy?companyId=${company!.id}`), enabled: !!company });
  const savePolicy = useMutation({ mutationFn: (threshold: number | null) => put("/api/buying/approval-policy", { companyId: company!.id, threshold }),
    onSuccess: () => { setPolicyOpen(false); void queryClient.invalidateQueries({ queryKey: ["approval-policy"] }); } });
  const rows = useMemo(() => (orders.data ?? []).filter((o) => (!state || o.state === state || (state === "pending" && o.approval === "Pending") || (state === "open" && ["ToReceiveAndBill", "ToReceive", "ToBill"].includes(o.state)))
    && (!search.trim() || [o.number, o.supplierName, ...o.lines.map((l) => l.itemCode)].some((v) => v?.toLowerCase().includes(search.trim().toLowerCase())))), [orders.data, state, search]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.purchaseOrders")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("buy.searchHint")} /></FilterField>
          <FilterField label={t("fields.status")}>
            <select value={state} onChange={(e) => setState(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="open">{t("inv.open")}</option><option value="pending">{t("approval.pending")}</option>
              {(Object.keys(TONE) as PurchaseOrderDto["state"][]).map((s) => <option key={s} value={s}>{t(`buy.states.${s}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("periods.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("periods.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.purchaseOrders")}
      count={rows.length}
      toolbar={<>
        {can(me, "buying.orders.create") && <button onClick={() => void navigate({ to: "/buying/orders/new" })}>{t("buy.newOrder")}</button>}
        {can(me, "buying.orders.approve") && <button className="secondary" onClick={() => { savePolicy.reset(); setPolicyOpen(true); }}>{t("approval.rule")}</button>}
      </>}
      messages={policy.data?.threshold != null && <p className="muted small">{t("approval.ruleLine", { amount: formatMoney(policy.data.threshold) })}</p>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("inv.supplier")}</th><th>{t("buy.requiredBy")}</th>
            <th className="num">{t("inv.net")}</th><th className="num">{t("buy.received")}</th><th className="num">{t("buy.billed")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((o) => (
            <tr key={o.id} className="navigable" onClick={() => void navigate({ to: "/buying/orders/$id", params: { id: o.id } })}>
              <td data-label={t("fields.number")}><Link to="/buying/orders/$id" params={{ id: o.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{o.number}</span></Link></td>
              <td data-label={t("attendance.date")}>{formatDate(o.orderDate, me.calendar, am)}</td>
              <td data-label={t("inv.supplier")}>{o.supplierName}</td>
              <td data-label={t("buy.requiredBy")}>{formatDate(o.requiredBy, me.calendar, am)}</td>
              <td data-label={t("inv.net")} className="num">{formatMoney(o.netTotal)}</td>
              <td data-label={t("buy.received")} className="num">{o.status === "Draft" ? "" : `${o.percentReceived}%`}</td>
              <td data-label={t("buy.billed")} className="num">{o.status === "Draft" ? "" : `${o.percentBilled}%`}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={TONE[o.state]}>{t(`buy.states.${o.state}`)}</ObjectStatus>
                {o.approval === "Pending" && <div><ObjectStatus tone="critical">{t("approval.pending")}</ObjectStatus></div>}
                {o.approval === "Rejected" && o.status === "Draft" && <div><ObjectStatus tone="negative">{t("approval.rejected")}</ObjectStatus></div>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{orders.isPending ? t("common.loading") : t("common.empty")}</div>}
      <Dialog open={policyOpen} title={t("approval.rule")} onClose={() => setPolicyOpen(false)}
        footer={<><button type="submit" form="approval-rule" disabled={savePolicy.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setPolicyOpen(false)}>{t("common.cancel")}</button></>}>
        <form id="approval-rule" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const v = new FormData(e.currentTarget).get("threshold") as string; savePolicy.mutate(v ? Number(v) : null); }}>
          <p className="muted small">{t("approval.ruleHint")}</p>
          <label>{t("approval.threshold")}<input type="number" name="threshold" min={0} step="0.01" defaultValue={policy.data?.threshold ?? ""} /></label>
          {savePolicy.isError && <MessageStrip tone="negative">{savePolicy.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}

type Line = { itemId: string; unit: string; qty: string; rate: string; warehouseId: string };

/** A new purchase order. */
export function PurchaseOrderCreate() {
  const { t } = useTranslation();
  const flow = useStepFlow("po-create");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const parties = useParties();
  const items = useItems();
  const warehouses = useWarehouses();
  const search = useSearch({ from: "/buying/orders/new" });
  const { reorder, mr } = search;
  // Copying an order: same supplier, items, quantities, rates and warehouses; dated today, and not as a call-off of the agreement the original drew on.
  // Editing a draft or amending a cancelled order keeps its date, agreement, request and remark too.
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = usePurchaseOrder(sourceId);
  const s = source.data;
  const agreementId = search.agreement ?? (keeps ? s?.agreementId ?? undefined : undefined);
  const request = useMaterialRequest(mr);
  const agreement = useBlanketAgreement(agreementId);
  const [supplierId, setSupplierId] = useState("");
  const agreedSupplier = agreement.data?.supplierId ?? source.data?.supplierId;
  useEffect(() => { if (agreedSupplier) setSupplierId(agreedSupplier); }, [agreedSupplier]);
  const [adding, setAdding] = useState<string | null>(null); // the name typed for a supplier not there yet
  // From the reorder list: "itemId~qty~warehouseId" per line, comma separated; the buyer picks the supplier and enters the rates.
  const [lines, setLines] = useState<Line[]>(() => {
    const fromReorder = (reorder ?? "").split(",").map((p) => p.split("~")).filter((p) => p.length === 3 && p[0] && Number(p[1]) > 0)
      .map(([itemId, qty, warehouseId]): Line => ({ itemId: itemId!, unit: "", qty: qty!, rate: "", warehouseId: warehouseId ?? "" }));
    return fromReorder.length ? fromReorder : [{ itemId: "", unit: "", qty: "", rate: "", warehouseId: "" }];
  });
  // Calling off an agreement: its items come with their agreed rates; the buyer enters the quantities.
  const agreedId = agreement.data?.id;
  useEffect(() => {
    if (agreement.data && !keeps) setLines(agreement.data.lines.map((l) => ({ itemId: l.itemId, unit: "", qty: "", rate: String(l.rate), warehouseId: "" })));
  }, [agreedId]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    // Ordering for an approved purchase request: what is still to order, into its warehouse; the buyer picks the supplier and enters the rates.
    const r = request.data;
    if (r?.type === "Purchase") setLines(r.lines.filter((l) => l.remainingQty > 0).map((l) => ({ itemId: l.itemId, unit: "", qty: String(l.remainingQty), rate: "", warehouseId: r.warehouseId })));
  }, [request.data]);
  useEffect(() => {
    if (source.data && !items.isLoading) setLines(source.data.lines.map((l) => ({ itemId: l.itemId, ...rest(l, l.qty, items.data?.find((x) => x.id === l.itemId)), warehouseId: l.warehouseId ?? "" })));
  }, [source.data, items.data, items.isLoading]);
  const create = useMutation({
    mutationFn: (body: object) => (mode === "edit" ? put<PurchaseOrderDto>(`/api/buying/purchase-orders/${sourceId}`, body)
      : post<PurchaseOrderDto>("/api/buying/purchase-orders", mode === "amend" ? { ...body, amendedFromId: sourceId } : body)),
    onSuccess: (o) => { void queryClient.invalidateQueries({ queryKey: ["purchase-orders"] }); void navigate({ to: "/buying/orders/$id", params: { id: o.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const setLine = (i: number, patch: Partial<Line>) => setLines((ls) => ls.map((l, j) => (j === i ? { ...l, ...patch } : l)));
  const itemOf = (l: Line) => items.data?.find((x) => x.id === l.itemId);
  const total = lines.reduce((a, l) => a + Number(l.qty || 0) * Number(l.rate || 0), 0);
  const kept = keeps ? s : undefined;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, supplierId: f.get("supplierId"), orderDate: f.get("orderDate"), requiredBy: f.get("requiredBy") || null, remark: f.get("remark") || null, agreementId: agreementId ?? null,
      materialRequestNumber: request.data?.type === "Purchase" ? request.data.number : kept?.materialRequestNumber ?? null, rfqNumber: kept?.rfqNumber ?? null,
      lines: lines.filter((l) => l.itemId && Number(l.qty) > 0).map((l) => ({ itemId: l.itemId, unit: l.unit || null, qty: Number(l.qty), rate: Number(l.rate || 0), warehouseId: l.warehouseId || null })),
    });
  };

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("buy.newOrder")}
      breadcrumb={<Link to="/buying/orders">{t("nav.purchaseOrders")}</Link>}
      footer={flow.footer({ onCancel: () => void (keeps && sourceId ? navigate({ to: "/buying/orders/$id", params: { id: sourceId } }) : navigate({ to: "/buying/orders" })), before: <>{create.isError && <span className="error">{create.error.message}</span>}<span className="muted">{t("inv.net")} {formatMoney(total)}</span></>, finish: <><button type="submit" form="po-create" disabled={create.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="po-create" onSubmit={onSubmit} key={kept?.id ?? "new"}>
        <FormRule ok={total > 0} message={t("formCheck.lines")} />
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("inv.supplier")}<span className="required" aria-hidden>*</span>
              <SearchSelect name="supplierId" required value={supplierId} onChange={(e) => setSupplierId(e.target.value)}
                create={can(me, "core.parties.create") ? { label: t("pick.newSupplier"), onCreate: setAdding } : undefined}>
                <option value="" disabled>—</option>
                {parties.data?.filter((p) => p.type !== "Customer").map((p) => <option data-search={p.tin ?? undefined} key={p.id} value={p.id}>{p.name}</option>)}
              </SearchSelect>
            </label>
            <label>{t("attendance.date")}<span className="required" aria-hidden>*</span><DateField name="orderDate" defaultValue={kept?.orderDate ?? todayIso()} required /></label>
            <label>{t("buy.requiredBy")}<DateField name="requiredBy" defaultValue={kept?.requiredBy} /></label>
            <label>{t("acc.remark")}<input name="remark" defaultValue={kept?.remark ?? ""} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("ui.lines")}</h2>
          {source.data && mode === "copy" && !agreement.data && <MessageStrip tone="information">{t("copy.from", { number: source.data.number ?? "" })}</MessageStrip>}
          {reorder && !agreement.data && <MessageStrip tone="information">{t("stock.reorder.fromReorder")}</MessageStrip>}
          {request.data && <MessageStrip tone="information">{t("mr.ordering", { number: request.data.number, department: request.data.department })}</MessageStrip>}
          {agreement.data && <MessageStrip tone="information">{t("buy.agr.agreement")} {agreement.data.number}: {t("buy.agr.orderHint")}</MessageStrip>}
          <table className="table edit-table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th>{t("stock.to")}</th><th className="num">{t("cash.amount")}</th><th /></tr></thead>
            <tbody>{lines.map((l, i) => (
              <tr key={i}>
                <td><SearchSelect aria-label={t("nav.items")} value={l.itemId} onChange={(e) => setLine(i, { itemId: e.target.value, unit: items.data?.find((x) => x.id === e.target.value)?.buyingUnit ?? "" })} required={i === 0}>
                  <option value="">—</option>{items.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name} ({x.uom})</option>)}
                </SearchSelect></td>
                <td><input aria-label={t("stock.qty")} className="num" type="number" step="0.001" min="0" value={l.qty} onChange={(e) => setLine(i, { qty: e.target.value })} />
                  <UnitChoice item={itemOf(l)} value={l.unit} qty={l.qty} onChange={(unit) => setLine(i, { unit, rate: rateFor(l.rate, sizeOf(itemOf(l), l.unit), sizeOf(itemOf(l), unit)) })} /></td>
                <td><input aria-label={t("inv.rate")} className="num" type="number" step="any" min="0" value={l.rate} onChange={(e) => setLine(i, { rate: e.target.value })} /></td>
                <td><select aria-label={t("stock.to")} value={l.warehouseId} onChange={(e) => setLine(i, { warehouseId: e.target.value })}>
                  <option value="">—</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}
                </select></td>
                <td className="num">{formatMoney(Number(l.qty || 0) * Number(l.rate || 0))}</td>
                <td>{lines.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => setLines((ls) => ls.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={4}><button type="button" className="secondary" onClick={() => setLines((ls) => [...ls, { itemId: "", unit: "", qty: "", rate: "", warehouseId: "" }])}>{t("acc.addLine")}</button></td>
              <td className="num">{formatMoney(total)}</td><td /></tr></tfoot>
          </table>
        </section>
      </form>
      <NewParty open={adding !== null} name={adding ?? ""} type="Supplier" onClose={() => setAdding(null)} onSaved={(p) => { setAdding(null); setSupplierId(p.id); }} />
    </DynamicPage>
  );
}

/** Object page of a purchase order: fulfilment per line, and the actions that continue it in Stock and Accounting. */
export function PurchaseOrderDetail() {
  const { t, i18n } = useTranslation();
  const { me, modules } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/buying/orders/$id" });
  const [notice, setNotice] = useState<string | null>(null);
  const order = usePurchaseOrder(id);
  const [rejecting, setRejecting] = useState(false);
  const decide = useMutation({ mutationFn: ({ approve, reason }: { approve: boolean; reason?: string }) =>
    post<PurchaseOrderDto>(`/api/buying/purchase-orders/${id}/${approve ? "approve" : "reject"}`, approve ? undefined : { reason }),
    onSuccess: (o) => { setRejecting(false); queryClient.setQueryData(["purchase-order", id], o); void queryClient.invalidateQueries({ queryKey: ["purchase-orders"] }); } });
  const act = useMutation({
    mutationFn: (action: "submit" | "cancel" | "close" | "reopen") => post<PurchaseOrderDto>(`/api/buying/purchase-orders/${id}/${action}`),
    onSuccess: (o) => { queryClient.setQueryData(["purchase-order", id], o); void queryClient.invalidateQueries({ queryKey: ["purchase-orders"] }); setNotice(t(`buy.states.${o.state}`)); },
  });
  if (order.isPending) return <PageLoading />;
  if (order.isError) return <MessageStrip tone="negative">{order.error.message}</MessageStrip>;
  const o = order.data;
  const am = i18n.language === "am";
  const open = ["ToReceiveAndBill", "ToReceive", "ToBill"].includes(o.state);
  const has = (m: string) => modules.some((x) => x.id === m);

  return (
    <ObjectPage
      steps={stateSteps(t, [t("status.Draft"), t("status.Submitted"), t("steps.received"), t("steps.billed")], o.state, { Draft: 0, ToReceiveAndBill: 1, ToReceive: 1, ToBill: 2, Completed: 3, Closed: 3, Cancelled: 1 }, { Cancelled: "status.Cancelled" })}
      breadcrumb={<Link to="/buying/orders">{t("nav.purchaseOrders")}</Link>}
      title={o.number ?? t("status.Draft")}
      subtitle={o.supplierName}
      status={<ObjectStatus tone={TONE[o.state]}>{t(`buy.states.${o.state}`)}</ObjectStatus>}
      kpis={[
        { label: t("inv.net"), value: formatMoney(o.netTotal) },
        { label: t("buy.received"), value: `${o.percentReceived}%`, tone: o.percentReceived >= 100 ? "positive" : undefined },
        { label: t("buy.billed"), value: `${o.percentBilled}%`, tone: o.percentBilled >= 100 ? "positive" : undefined },
        { label: t("buy.requiredBy"), value: formatDate(o.requiredBy, me.calendar, am), tone: open && o.requiredBy < todayIso() && o.percentReceived < 100 ? "negative" : undefined },
      ]}
      actions={<>
        <LifecycleActions doc={o} canWrite={can(me, "buying.orders.create")} open={(mode) => void navigate({ to: "/buying/orders/new", search: { [mode]: o.id } })}
          deletePath={`/api/buying/purchase-orders/${o.id}`} onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["purchase-orders"] }); void navigate({ to: "/buying/orders" }); }} />
        {can(me, "buying.orders.create") && <Link to="/buying/orders/new" search={{ copy: o.id }} className="button secondary">{t("copy.action")}</Link>}
        {o.status === "Draft" && o.approval !== "Pending" && can(me, "buying.orders.submit") && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
        {o.approval === "Pending" && can(me, "buying.orders.approve") && <>
          <button onClick={() => decide.mutate({ approve: true })} disabled={decide.isPending}>{t("approval.approve")}</button>
          <button className="secondary" onClick={() => { decide.reset(); setRejecting(true); }}>{t("approval.reject")}</button></>}
        {open && o.percentReceived < 100 && has("stock") && can(me, "stock.entries.create") &&
          <button onClick={() => void navigate({ to: "/stock/entries/new", search: { purpose: "Receipt", po: o.id } })}>{t("buy.receive")}</button>}
        {o.status === "Submitted" && o.lines.some((l) => l.receivedQty > 0) && has("stock") && can(me, "stock.entries.create") &&
          <button className="secondary" onClick={() => void navigate({ to: "/stock/entries/new", search: { purpose: "Issue", po: o.id, ret: true } })}>{t("returns.toSupplierButton")}</button>}
        {o.status === "Submitted" && o.percentBilled > 0 && has("accounting") && can(me, "accounting.invoices.create") &&
          <Link to="/accounting/invoices" search={{ kind: "Purchase" }} className="button secondary">{t("returns.debitNote")}</Link>}
        {open && o.percentBilled < 100 && has("accounting") && can(me, "accounting.invoices.create") &&
          <button className="secondary" onClick={() => void navigate({ to: "/accounting/invoices/new", search: { kind: "Purchase", po: o.id } })}>{t("buy.bill")}</button>}
        {open && can(me, "buying.orders.submit") && <button className="secondary" onClick={() => act.mutate("close")} disabled={act.isPending}>{t("buy.close")}</button>}
        {o.state === "Closed" && can(me, "buying.orders.submit") && <button className="secondary" onClick={() => act.mutate("reopen")} disabled={act.isPending}>{t("buy.reopen")}</button>}
        <More>{o.status === "Submitted" && o.percentReceived === 0 && o.percentBilled === 0 && can(me, "buying.orders.cancel") &&
          <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.order")}</button>}</More>
          {o?.id && <Link to="/print/purchase-order/$id" params={{ id: o.id }} className="button secondary">{t("print.print")}</Link>}
      </>}
      messages={<>
        {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={o} link={(to, number) => <Link to="/buying/orders/$id" params={{ id: to }}>{number}</Link>} />
        {decide.isError && !rejecting && <MessageStrip tone="negative">{decide.error.message}</MessageStrip>}
        {o.approval === "Pending" && <MessageStrip tone="critical">{t("approval.waiting", { by: o.approvalRequestedBy })}</MessageStrip>}
        {o.approval === "Rejected" && o.status === "Draft" && <MessageStrip tone="negative">{t("approval.rejectedBy", { by: o.approvedBy, reason: o.rejectReason })}</MessageStrip>}
        {o.status === "Draft" && o.approval !== "Pending" && <MessageStrip tone="critical">{t("buy.draftHint")}</MessageStrip>}
        {o.billedBeyondReceived && <MessageStrip tone="negative">{t("match.orderException")}</MessageStrip>}
      </>}
      sections={[
        { id: "lines", title: t("ui.lines"), content: (
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("cash.amount")}</th>
              <th className="num">{t("buy.received")}</th><th className="num">{t("buy.billed")}</th></tr></thead>
            <tbody>{o.lines.map((l) => (
              <tr key={l.itemId}>
                <td><span className="mono">{l.itemCode}</span> · {l.itemName}</td><td className="num"><Qty line={l} /></td><td className="num">{formatMoney(written(l).rate ?? 0)}</td>
                <td className="num">{formatMoney(l.amount)}</td>
                <td className="num"><ObjectStatus tone={l.receivedQty >= l.qty ? "positive" : "neutral"}>{l.receivedQty}{l.unit ? ` ${l.uom}` : ""}</ObjectStatus></td>
                <td className="num"><ObjectStatus tone={l.billedQty >= l.qty ? "positive" : "neutral"}>{l.billedQty}{l.unit ? ` ${l.uom}` : ""}</ObjectStatus></td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={3}>{t("common.total")}</td><td className="num">{formatMoney(o.netTotal)}</td><td /><td /></tr></tfoot>
          </table>
        ) },
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("inv.supplier"), value: o.supplierName },
            { label: t("attendance.date"), value: formatDate(o.orderDate, me.calendar, am) },
            { label: t("buy.requiredBy"), value: formatDate(o.requiredBy, me.calendar, am) },
            { label: t("mr.request"), value: o.materialRequestNumber, hidden: !o.materialRequestNumber },
            { label: t("rfq.rfq"), value: o.rfqNumber, hidden: !o.rfqNumber },
            { label: t("approval.approvedBy"), value: o.approvedBy && o.approval === "Approved" ? `${o.approvedBy}${o.approvedAt ? ` · ${formatDate(o.approvedAt.slice(0, 10), me.calendar, am)}` : ""}` : null, hidden: o.approval !== "Approved" },
            { label: t("buy.agr.agreement"), value: o.agreementId ? <Link to="/buying/agreements/$id" params={{ id: o.agreementId }}>{o.agreementNumber}</Link> : null, hidden: !o.agreementId },
            { label: t("acc.remark"), value: o.remark },
          ]} />
        ) },
        ...relatedSection(t, id, o.number),
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "PurchaseOrder")
      ]}
      footer={<Dialog open={rejecting} title={t("approval.reject")} onClose={() => setRejecting(false)}
        footer={<><button type="submit" form="po-reject" disabled={decide.isPending}>{t("approval.reject")}</button><button className="secondary" onClick={() => setRejecting(false)}>{t("common.cancel")}</button></>}>
        <form id="po-reject" className="dialog-form" onSubmit={(e) => { e.preventDefault(); decide.mutate({ approve: false, reason: String(new FormData(e.currentTarget).get("reason") ?? "") }); }}>
          <label>{t("approval.reason")}<span className="required" aria-hidden>*</span><textarea name="reason" rows={2} maxLength={500} required /></label>
          {decide.isError && <MessageStrip tone="negative">{decide.error.message}</MessageStrip>}
        </form>
      </Dialog>}
    />
  );
}
