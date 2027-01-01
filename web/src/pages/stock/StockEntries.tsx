import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { Qty, UnitChoice } from "../../app/Units";
import { BatchEntry, LineBatches } from "../../app/Batches";
import { LineSerials, SerialEntry } from "../../app/Serials";
import { toBatchInput, type BatchRow } from "../../lib/batches";
import { rateFor, rest, sizeOf, written } from "../../lib/units";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type StockEntryDto } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, statusTone, useStepFlow, PageLoading } from "../../ui/fiori";
import { currentMonth, monthRange } from "../payroll/month";
import { useItems, useMaterialRequest, useParties, usePurchaseOrder, useSalesOrder, useWarehouses } from "../../lib/queries";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { relatedSection } from "../../app/related";
import { LandedCosts } from "./LandedCosts";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

const refreshKeys = ["stock-entries", "stock-entry", "stock-balance", "stock-ledger", "item-setting"];

/** List report of stock entries. */
export function StockEntries() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = monthRange(currentMonth());
  const [from, setFrom] = useState(month.start);
  const [to, setTo] = useState(month.end);
  const [purpose, setPurpose] = useState("");
  const [status, setStatus] = useState("");
  const [search, setSearch] = useState("");
  const entries = useQuery({
    queryKey: ["stock-entries", company?.id, from, to],
    queryFn: () => api<StockEntryDto[]>(`/api/stock/entries?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && from <= to,
  });
  const rows = useMemo(() => (entries.data ?? []).filter((e) => (!purpose || e.purpose === purpose) && (!status || e.status === status)
    && (!search.trim() || [e.number, e.remark, ...e.lines.map((l) => `${l.itemCode} ${l.itemName}`)].some((v) => v?.toLowerCase().includes(search.trim().toLowerCase())))),
  [entries.data, purpose, status, search]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.stockEntries")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("stock.entrySearchHint")} /></FilterField>
          <FilterField label={t("stock.purpose")}>
            <select value={purpose} onChange={(e) => setPurpose(e.target.value)}>
              <option value="">{t("ui.all")}</option>{(["Receipt", "Issue", "Transfer", "Reconciliation"] as const).map((p) => <option key={p} value={p}>{t(`stock.purposes.${p}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fields.status")}>
            <select value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">{t("ui.all")}</option>{["Draft", "Submitted", "Cancelled"].map((s) => <option key={s} value={s}>{t(`status.${s}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("periods.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("periods.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      tableTitle={t("nav.stockEntries")}
      count={rows.length}
      toolbar={can(me, "stock.entries.create") && (["Receipt", "Issue", "Transfer", "Reconciliation"] as const).map((p, i) => (
        <button key={p} className={i ? "secondary" : ""} onClick={() => void navigate({ to: "/stock/entries/new", search: { purpose: p } })}>{t(`stock.new.${p}`)}</button>
      ))}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("stock.purpose")}</th><th>{t("nav.items")}</th><th className="num">{t("stock.value")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((e) => (
            <tr key={e.id} className="navigable" onClick={() => void navigate({ to: "/stock/entries/$id", params: { id: e.id } })}>
              <td data-label={t("fields.number")}><Link to="/stock/entries/$id" params={{ id: e.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="mono strong-link">{e.number}</span></Link></td>
              <td data-label={t("attendance.date")}>{formatDate(e.postingDate, me.calendar, am)}</td>
              <td data-label={t("stock.purpose")}>{t(`stock.purposes.${e.purpose}`)}{e.isReturn && <span className="neg small"> · {t("returns.return")}</span>}{e.partyName && <div className="muted small">{e.partyName}</div>}</td>
              <td data-label={t("nav.items")}>{e.lines.map((l) => `${l.itemCode} × ${l.qty}`).join(", ")}{e.remark && <div className="muted small">{e.remark}</div>}</td>
              <td data-label={t("stock.value")} className="num">{e.status === "Draft" ? "" : formatMoney(e.totalValue)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(e.status)}>{t(`status.${e.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{entries.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Line = { itemId: string; unit: string; qty: string; rate: string; source: string; target: string; final?: string; batches?: BatchRow[]; serials?: string[] };

/** A new stock entry; Save posts it straight away (Save as draft keeps it for later). */
export function StockEntryCreate() {
  const { t } = useTranslation();
  const flow = useStepFlow("stock-entry");
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/stock/entries/new" });
  const { purpose, po, so, mr, ret } = search;
  // Editing a draft or amending a cancelled entry: its date, party, reference, account and lines (the page is opened with its purpose and return flag).
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["stock-entry", sourceId], queryFn: () => api<StockEntryDto>(`/api/stock/entries/${sourceId}`), enabled: !!sourceId });
  const s = source.data;
  const kept = keeps ? s : undefined;
  const request = useMaterialRequest(mr);
  const order = usePurchaseOrder(po);
  const salesOrder = useSalesOrder(so);
  const items = useItems();
  const warehouses = useWarehouses();
  const parties = useParties();
  const [partyId, setPartyId] = useState("");
  const stores = warehouses.data?.filter((w) => !w.isTransit) ?? [];
  const first = stores[0]?.id ?? "";
  const second = stores[1]?.id ?? "";
  const transit = new Set(warehouses.data?.filter((w) => w.isTransit).map((w) => w.id));
  const counting = purpose === "Reconciliation";
  const hasRate = purpose === "Receipt" || counting;
  const hasFrom = purpose === "Issue" || purpose === "Transfer";
  const hasTo = purpose !== "Issue";
  const empty = (): Line => ({ itemId: "", unit: "", qty: "", rate: "", source: hasFrom ? first : "", target: !hasTo ? "" : purpose === "Transfer" ? second : first });
  const [lines, setLines] = useState<Line[]>([]);
  const itemOf = (id: string) => items.data?.find((x) => x.id === id);
  const shown = lines.length ? lines : [empty()];
  useEffect(() => {
    if (!s || items.isLoading) return;
    setPartyId(s.partyId ?? "");
    setLines(s.lines.map((l) => ({
      itemId: l.itemId, ...rest(l, l.qty, itemOf(l.itemId)), source: l.sourceWarehouseId ?? "", target: l.targetWarehouseId ?? "", final: l.finalWarehouseId ?? undefined,
      batches: l.batches?.map((b) => ({ number: b.number, qty: String(b.qty), expiry: b.expiry ?? "", madeOn: b.madeOn ?? "" })),
      serials: l.serials ?? undefined,
    })));
  }, [s, items.data, items.isLoading]);
  useEffect(() => {
    // Receiving against a purchase order: its supplier, its number as the reference, and what is still to come.
    if (!order.data || items.isLoading || sourceId) return;
    if (ret && purpose === "Issue") {
      // Returning to the supplier: what was received, back out of the store it went into.
      setPartyId(order.data.supplierId);
      setLines(order.data.lines.filter((l) => l.receivedQty > 0).map((l) => ({ itemId: l.itemId, ...rest(l, l.receivedQty, itemOf(l.itemId)), rate: "", source: l.warehouseId ?? first, target: "" })));
      return;
    }
    if (purpose !== "Receipt") return;
    setPartyId(order.data.supplierId);
    setLines(order.data.lines.filter((l) => l.qty > l.receivedQty).map((l) => ({
      itemId: l.itemId, ...rest(l, l.qty - l.receivedQty, itemOf(l.itemId)), source: "", target: l.warehouseId ?? first,
    })));
  }, [order.data, items.data, items.isLoading, purpose, first]);
  useEffect(() => {
    // Delivering against a sales order: its customer, its number as the reference, and what is still to deliver.
    if (!salesOrder.data || items.isLoading || sourceId) return;
    if (ret && purpose === "Receipt") {
      // A customer's return: what was delivered, back into the store it came from, at the cost it went out at (worked out on saving).
      setPartyId(salesOrder.data.customerId);
      setLines(salesOrder.data.lines.filter((l) => l.deliveredQty > 0).map((l) => ({ itemId: l.itemId, ...rest(l, l.deliveredQty, itemOf(l.itemId)), rate: "", source: "", target: l.warehouseId ?? first })));
      return;
    }
    if (purpose !== "Issue") return;
    setPartyId(salesOrder.data.customerId);
    setLines(salesOrder.data.lines.filter((l) => l.qty > l.deliveredQty).map((l) => ({
      itemId: l.itemId, ...rest(l, l.qty - l.deliveredQty, itemOf(l.itemId)), rate: "", source: l.warehouseId ?? first, target: "",
    })));
  }, [salesOrder.data, items.data, items.isLoading, purpose, first]);
  useEffect(() => {
    // Issuing or moving against an approved material request: what is still left of it, from and to its warehouses.
    if (!request.data || request.data.type !== purpose || sourceId) return;
    const r = request.data;
    setLines(r.lines.filter((l) => l.remainingQty > 0).map((l) => ({
      itemId: l.itemId, unit: "", qty: String(l.remainingQty), rate: "", source: purpose === "Transfer" ? r.sourceWarehouseId ?? first : r.warehouseId, target: purpose === "Transfer" ? r.warehouseId : "",
    })));
  }, [request.data, purpose, first]);
  const reference = order.data?.number ?? salesOrder.data?.number ?? kept?.reference;
  const create = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<StockEntryDto>(`/api/stock/entries/${sourceId}`, body)
        : await post<StockEntryDto>("/api/stock/entries", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<StockEntryDto>(`/api/stock/entries/${draft.id}/submit`),
        () => { for (const k of refreshKeys) void queryClient.invalidateQueries({ queryKey: [k] }); void navigate({ to: "/stock/entries/new", search: { purpose, ret, edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (e) => { for (const k of refreshKeys) void queryClient.invalidateQueries({ queryKey: [k] }); void navigate({ to: "/stock/entries/$id", params: { id: e.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const stockItems = items.data?.filter((i) => i.isStockItem && i.isActive) ?? [];
  const setLine = (i: number, patch: Partial<Line>) => setLines(shown.map((l, j) => (j === i ? { ...l, ...patch } : l)));
  const total = shown.reduce((a, l) => a + Number(l.qty || 0) * Number(l.rate || 0), 0);
  const save = (submit: boolean) => (e?: FormEvent<HTMLFormElement>) => {
    e?.preventDefault();
    const form = document.getElementById("stock-entry") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = new FormData(form);
    create.mutate({
      submit,
      body: {
        companyId: company.id, purpose, postingDate: f.get("postingDate"), remark: f.get("remark") || null, counterAccountCode: f.get("counterAccountCode") || null,
        partyId: partyId || null, reference: f.get("reference") || null, materialRequestId: request.data?.type === purpose ? request.data.id : kept?.materialRequestId ?? null, isReturn: !!ret,
        writeOff: canWriteOff && f.get("writeOff") === "on",
        lines: shown.filter((l) => l.itemId && (counting ? l.qty !== "" : Number(l.qty) > 0)).map((l) => ({
          itemId: l.itemId, unit: l.unit || null, qty: Number(l.qty), rate: purpose === "Receipt" ? (ret && l.rate === "" ? null : Number(l.rate || 0)) : counting && l.rate !== "" ? Number(l.rate) : null,
          sourceWarehouseId: hasFrom ? l.source : null, targetWarehouseId: hasTo ? l.target : null,
          finalWarehouseId: purpose === "Transfer" && transit.has(l.target) ? l.final || null : null,
          batches: itemOf(l.itemId)?.tracksBatches ? toBatchInput(l.batches) : undefined,
          serials: itemOf(l.itemId)?.tracksSerials && l.serials?.length ? l.serials : undefined,
        })),
      },
    });
  };
  // Goods leave a transit warehouse only through a transfer receipt; only a transfer may send goods into one.
  const whSelect = (value: string, onChange: (v: string) => void, label: string, withTransit = false) => (
    <select aria-label={label} value={value} onChange={(e) => onChange(e.target.value)} required>
      <option value="">—</option>{(withTransit ? warehouses.data ?? [] : stores).map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}
    </select>
  );
  const dispatching = purpose === "Transfer" && shown.some((l) => transit.has(l.target));
  const canWriteOff = purpose === "Issue" && !partyId && !ret && !request.data;
  const columns = 2 + (hasRate ? 1 : 0) + (hasFrom ? 1 : 0) + (hasTo ? 1 : 0) + (dispatching ? 1 : 0) + 1;

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : ret ? t(purpose === "Receipt" ? "returns.fromCustomer" : "returns.toSupplier") : t(`stock.new.${purpose}`)}
      breadcrumb={<Link to="/stock/entries">{t("nav.stockEntries")}</Link>}
      footer={flow.footer({ onCancel: () => void (keeps && sourceId ? navigate({ to: "/stock/entries/$id", params: { id: sourceId } }) : navigate({ to: "/stock/entries" })), before: <>{create.isError && <span className="error">{create.error.message}</span>}</>, finish: <><button onClick={() => save(true)()} disabled={create.isPending}>{t("stock.saveAndPost")}</button>
        <button className="secondary" onClick={() => save(false)()} disabled={create.isPending}>{t("inv.saveDraft")}</button></> })}
    >
      {!warehouses.data?.length && !warehouses.isPending && <MessageStrip tone="critical">{t("stock.noWarehouses")}</MessageStrip>}
      {order.data && <MessageStrip tone="information">{t("buy.receivingAgainst", { number: order.data.number, supplier: order.data.supplierName })}</MessageStrip>}
      {request.data && <MessageStrip tone="information">{t("mr.fulfilling", { number: request.data.number, department: request.data.department })}</MessageStrip>}
      {salesOrder.data && <MessageStrip tone="information">{t("sell.deliveringAgainst", { number: salesOrder.data.number, customer: salesOrder.data.customerName })}</MessageStrip>}
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="stock-entry" onSubmit={save(true)} key={kept?.id ?? "new"}>
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("attendance.date")}<span className="required" aria-hidden>*</span><DateField name="postingDate" defaultValue={kept?.postingDate ?? todayIso()} max={todayIso()} required /></label>
            {(purpose === "Receipt" || purpose === "Issue") && <>
              <label>{t((purpose === "Receipt") !== !!ret ? "inv.supplier" : "inv.customer")}
                <SearchSelect value={partyId} onChange={(e) => setPartyId(e.target.value)}>
                  <option value="">{t("stock.noParty")}</option>
                  {parties.data?.filter((p) => p.type === "Both" || p.type === ((purpose === "Receipt") !== !!ret ? "Supplier" : "Customer")).map((p) => <option data-search={p.tin ?? undefined} key={p.id} value={p.id}>{p.name}</option>)}
                </SearchSelect>
              </label>
              <label>{t("inv.reference")}<input name="reference" key={reference ?? "none"} defaultValue={reference ?? ""} placeholder={purpose === "Receipt" ? "DN / GRN" : "SINV"} /></label>
            </>}
            {purpose !== "Transfer" && <label>{t("stock.counterAccount")}<input name="counterAccountCode" key={partyId ? "p" : "n"} defaultValue={kept?.counterAccountCode ?? ""}
              placeholder={partyId ? (purpose === "Receipt" ? "2150" : "5000") : "5100"} /></label>}
            <label>{t("acc.remark")}<input name="remark" defaultValue={kept?.remark ?? ""} /></label>
            {canWriteOff && <label className="check"><input type="checkbox" name="writeOff" defaultChecked={!!kept?.isWriteOff} /> {t("batch.writeOff")}</label>}
          </div>
        </section>
        <section className="object-section">
          <h2>{t("ui.lines")}</h2>
          <table className="table edit-table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t(counting ? "stock.countedQty" : "stock.qty")}</th>
              {hasRate && <th className="num">{t(counting ? "stock.countRate" : "inv.rate")}</th>}
              {hasFrom && <th>{t("stock.from")}</th>}{hasTo && <th>{t(counting ? "nav.warehouses" : "stock.to")}</th>}{dispatching && <th>{t("transit.goingTo")}</th>}<th /></tr></thead>
            <tbody>{shown.map((l, i) => { const it = itemOf(l.itemId); return [
              <tr key={i}>
                <td><select aria-label={t("nav.items")} value={l.itemId} onChange={(e) => setLine(i, { itemId: e.target.value, unit: (purpose === "Receipt" && itemOf(e.target.value)?.buyingUnit) || "" })} required={i === 0}>
                  <option value="">—</option>{stockItems.map((it) => <option key={it.id} value={it.id}>{it.code} · {it.name} ({it.uom})</option>)}
                </select></td>
                <td><input aria-label={t("stock.qty")} className="num" type="number" step="0.001" min="0" value={l.qty} required={counting && !!l.itemId} onChange={(e) => setLine(i, { qty: e.target.value })} />
                  <UnitChoice item={itemOf(l.itemId)} value={l.unit} qty={l.qty} onChange={(unit) => setLine(i, { unit, rate: rateFor(l.rate, sizeOf(itemOf(l.itemId), l.unit), sizeOf(itemOf(l.itemId), unit)) })} /></td>
                {hasRate && <td><input aria-label={t("inv.rate")} className="num" type="number" step="any" min="0" value={l.rate} placeholder={counting ? t("stock.currentRate") : ""}
                  onChange={(e) => setLine(i, { rate: e.target.value })} /></td>}
                {hasFrom && <td>{whSelect(l.source, (v) => setLine(i, { source: v }), t("stock.from"))}</td>}
                {hasTo && <td>{whSelect(l.target, (v) => setLine(i, { target: v }), t("stock.to"), purpose === "Transfer")}</td>}
                {dispatching && <td>{transit.has(l.target) ? whSelect(l.final ?? "", (v) => setLine(i, { final: v }), t("transit.goingTo")) : <span className="muted">—</span>}</td>}
                <td>{shown.length > 1 && <button type="button" className="link-button" aria-label={t("ui.remove")} onClick={() => setLines(shown.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>,
              it?.tracksBatches && <tr key={`${i}-b`} className="batch-line"><td colSpan={columns}>
                <BatchEntry item={it} purpose={purpose} warehouseId={hasFrom ? l.source : l.target} stockQty={Math.round(Number(l.qty || 0) * sizeOf(it, l.unit) * 1000) / 1000}
                  rows={l.batches ?? (purpose === "Receipt" || counting ? [] : undefined)} onChange={(batches) => setLine(i, { batches })} />
              </td></tr>,
              it?.tracksSerials && <tr key={`${i}-s`} className="batch-line"><td colSpan={columns}>
                <SerialEntry key={`${it.id}-${i}`} item={it} purpose={ret && purpose === "Receipt" ? "CustomerReturn" : purpose} warehouseId={hasFrom ? l.source : l.target}
                  qty={Math.round(Number(l.qty || 0) * sizeOf(it, l.unit) * 1000) / 1000} value={l.serials ?? []} onChange={(serials) => setLine(i, { serials })}
                  toParty={!!partyId} />
              </td></tr>,
            ]; })}</tbody>
            <tfoot><tr><td colSpan={(purpose === "Transfer" || counting ? 4 : 3) + (dispatching ? 1 : 0)}><button type="button" className="secondary" onClick={() => setLines([...shown, empty()])}>{t("acc.addLine")}</button></td>
              {purpose === "Receipt" ? <td className="num">{formatMoney(total)}</td> : <td />}</tr></tfoot>
          </table>
          {dispatching && <MessageStrip tone="information">{t("transit.dispatchHint")}</MessageStrip>}
          {ret && <MessageStrip tone="critical">{t(purpose === "Receipt" ? "returns.customerHint" : "returns.supplierHint")}</MessageStrip>}
          <MessageStrip tone="information">{t(counting ? "stock.countHint" : purpose === "Receipt" ? "stock.receiptHint" : "stock.rateHint")}
            {partyId && <> {t(purpose === "Receipt" ? "stock.receivedHint" : "stock.deliveredHint")}</>}</MessageStrip>
        </section>
      </form>
    </DynamicPage>
  );
}

/** Object page of one stock entry. */
export function StockEntryDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/stock/entries/$id" });
  const navigate = useNavigate();
  const [notice, setNotice] = useState<string | null>(null);
  const entry = useQuery({ queryKey: ["stock-entry", id], queryFn: () => api<StockEntryDto>(`/api/stock/entries/${id}`) });
  const act = useMutation({
    mutationFn: (action: "submit" | "cancel") => post<StockEntryDto>(`/api/stock/entries/${id}/${action}`),
    onSuccess: (e) => {
      queryClient.setQueryData(["stock-entry", id], e);
      for (const k of refreshKeys) void queryClient.invalidateQueries({ queryKey: [k] });
      setNotice(t(e.status === "Cancelled" ? "stock.cancelled" : "stock.posted", { number: e.number }));
    },
  });
  if (entry.isPending) return <PageLoading />;
  if (entry.isError) return <MessageStrip tone="negative">{entry.error.message}</MessageStrip>;
  const e = entry.data;
  const am = i18n.language === "am";

  return (
    <ObjectPage
      steps={documentSteps(t, e.status)}
      breadcrumb={<Link to="/stock/entries">{t("nav.stockEntries")}</Link>}
      title={e.number ?? t("status.Draft")}
      subtitle={<>{t(`stock.purposes.${e.purpose}`)}{e.isReturn && <> · {t("returns.return")}</>}{e.isWriteOff && <> · {t("batch.writtenOff")}</>}{e.partyName && <> · {e.partyName}</>}{e.remark && <> · {e.remark}</>}</>}
      status={<ObjectStatus tone={statusTone(e.status)}>{t(`status.${e.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("stock.value"), value: e.status === "Draft" ? "—" : formatMoney(e.totalValue) },
        { label: t("attendance.date"), value: formatDate(e.postingDate, me.calendar, am) },
        { label: t("ui.lines"), value: String(e.lines.length) },
      ]}
      actions={<>
        <LifecycleActions doc={e} canWrite={can(me, "stock.entries.create")}
          open={(mode) => void navigate({ to: "/stock/entries/new", search: { purpose: e.purpose, [mode]: e.id, ret: e.isReturn || undefined } })}
          deletePath={`/api/stock/entries/${e.id}`} onDeleted={() => { for (const k of refreshKeys) void queryClient.invalidateQueries({ queryKey: [k] }); void navigate({ to: "/stock/entries" }); }} />
        {e.status === "Draft" && can(me, "stock.entries.submit") && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("acc.post")}</button>}
        {e.viaTransit && e.status === "Submitted" && can(me, "stock.entries.create") &&
          <button onClick={() => void navigate({ to: "/stock/transit", search: { receive: e.id } })}>{t("transit.receive")}</button>}
        <More>{e.status === "Submitted" && !e.transferReceiptId && can(me, "stock.entries.cancel") &&
          <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.entry")}</button>}</More>
          {e?.id && <Link to="/print/stock-entry/$id" params={{ id: e.id }} className="button secondary">{t("print.print")}</Link>}
      </>}
      messages={<>
        {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={e} link={(to, number) => <Link to="/stock/entries/$id" params={{ id: to }}>{number}</Link>} />
        {e.status === "Draft" && <MessageStrip tone="critical">{t("stock.draftHint")}</MessageStrip>}
        {e.viaTransit && e.status === "Submitted" && <MessageStrip tone="information">{t("transit.dispatchedHint")}</MessageStrip>}
        {e.transferReceiptId && <MessageStrip tone="information">{t("transit.madeByReceipt", { reference: e.reference })}</MessageStrip>}
      </>}
      sections={[
        { id: "lines", title: t("ui.lines"), content: (
          <table className="table">
            <thead><tr><th>{t("nav.items")}</th><th className="num">{t(e.purpose === "Reconciliation" ? "stock.countedQty" : "stock.qty")}</th>
              {(e.purpose === "Issue" || e.purpose === "Transfer") && <th>{t("stock.from")}</th>}
              {e.purpose !== "Issue" && <th>{t(e.purpose === "Reconciliation" ? "nav.warehouses" : "stock.to")}</th>}{e.viaTransit && <th>{t("transit.goingTo")}</th>}<th className="num">{t("inv.rate")}</th><th className="num">{t("stock.value")}</th></tr></thead>
            <tbody>{e.lines.map((l, i) => (
              <tr key={i}>
                <td><span className="mono">{l.itemCode}</span> · {l.itemName}</td><td className="num"><Qty line={l} /><LineBatches batches={l.batches} uom={l.uom} /><LineSerials serials={l.serials} /></td>
                {(e.purpose === "Issue" || e.purpose === "Transfer") && <td className="mono">{l.sourceWarehouse}</td>}{e.purpose !== "Issue" && <td className="mono">{l.targetWarehouse}</td>}
                {e.viaTransit && <td className="mono">{l.finalWarehouse}</td>}
                <td className="num">{l.rate != null ? formatMoney(written(l).rate ?? l.rate) : e.purpose !== "Reconciliation" && l.value ? formatMoney(l.value / (l.unitQty ?? l.qty)) : "—"}</td>
                <td className="num">{e.status === "Draft" ? "" : formatMoney(l.value)}</td>
              </tr>
            ))}</tbody>
            {e.status !== "Draft" && <tfoot><tr><td colSpan={(e.purpose === "Transfer" ? 5 : 4) + (e.viaTransit ? 1 : 0)}>{t("common.total")}</td><td className="num">{formatMoney(e.totalValue)}</td></tr></tfoot>}
          </table>
        ) },
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("stock.purpose"), value: t(`stock.purposes.${e.purpose}`) },
            { label: t("attendance.date"), value: formatDate(e.postingDate, me.calendar, am) },
            { label: t(e.purpose === "Receipt" ? "inv.supplier" : "inv.customer"), value: e.partyName, hidden: !e.partyName },
            { label: t("inv.reference"), value: e.reference, hidden: !e.reference },
            { label: t("mr.request"), value: e.materialRequestId ? <Link to="/stock/material-requests/$id" params={{ id: e.materialRequestId }}>{e.materialRequestNumber}</Link> : null,
              hidden: !e.materialRequestId },
            { label: t("stock.counterAccount"), value: <span className="mono">{e.counterAccountCode}</span>, hidden: e.purpose === "Transfer" },
            { label: t("acc.remark"), value: e.remark },
          ]} />
        ) },
        ...(e.purpose === "Receipt" && e.status === "Submitted" && can(me, "stock.landedcosts.read")
          ? [{ id: "landed", title: t("landed.title"), content: <LandedCosts receipt={e} /> }] : []),
        ...relatedSection(t, id, e.number),
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "StockEntry")
      ]}
    />
  );
}
