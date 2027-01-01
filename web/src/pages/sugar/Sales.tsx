import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { FileText, Printer, Receipt, Trash2, Truck } from "lucide-react";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatAmount, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars, submitOrKeepDraft, documentSteps } from "../../lib/lifecycle";
import { useBankAccounts, useParties, useWarehouses } from "../../lib/queries";
import { can, rightsOn } from "../../lib/types";
import { DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useStepFlow, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { DateField } from "../../app/DateField";
import { Voucher } from "../vouchers/Vouchers";
import {
  BUYER_CHANNELS, DOC_TONE, PAYMENT_METHODS, REGIONS, fieldsOf, plain, tonnes, useSugarSetup, type BuyerChannel, type GatePassDto, type LoadingOrderDto,
  type SaleTermsDto, type SalePaymentMethod, type SugarAllocationDto, type SugarSalesReportDto,
} from "./shared";

const invalidate = (queryClient: ReturnType<typeof useQueryClient>) => {
  for (const key of ["sugar-allocations", "sugar-allocation", "sugar-orders", "sugar-order", "sugar-passes", "sugar-pass", "sugar-terms", "sugar-sales-report"]) {
    void queryClient.invalidateQueries({ queryKey: [key] });
  }
};

const qty = (value: number, unitKg: number) => `${plain(value, 3)} ${unitKg === 50 ? "×50 kg" : unitKg === 1000 ? "t" : `×${plain(unitKg)} kg`}`;

function useAllocations(from?: string, to?: string) {
  const { company } = useSession();
  return useQuery({
    queryKey: ["sugar-allocations", company?.id, from ?? "", to ?? ""],
    queryFn: () => api<SugarAllocationDto[]>(`/api/sugar/allocations?companyId=${company!.id}${from ? `&from=${from}` : ""}${to ? `&to=${to}` : ""}`),
    enabled: !!company,
  });
}

// ---------------------------------------------------------------- allocations

/** Sugar allocations: what each buyer may take in a period, at the price set, and how much of it is ordered and loaded. */
export function AllocationList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const allocations = useAllocations();
  const rows = allocations.data ?? [];
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);

  return (
    <ListReport
      title={t("nav.allocations")}
      tableTitle={t("nav.allocations")}
      count={rows.length}
      toolbar={can(me, "sugar.sales.create") && <button onClick={() => void navigate({ to: "/sugar/allocations/new" })}>{t("sugar.newAllocation")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("sugar.period")}</th><th className="num">{t("sugar.buyers")}</th><th className="num">{t("sugar.allocatedT")}</th>
            <th className="num">{t("sugar.orderedT")}</th><th className="num">{t("sugar.loadedT")}</th><th className="num">{t("fields.amount")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((a) => {
            const t50 = (q: number) => q * (a.lines[0]?.unitKg ?? 0) / 1000;
            return (
              <tr key={a.id} className="navigable" onClick={() => void navigate({ to: "/sugar/allocations/$id", params: { id: a.id } })}>
                <td data-label={t("fields.number")}><Link to="/sugar/allocations/$id" params={{ id: a.id }} className="row-link" onClick={(e) => e.stopPropagation()}>
                  <span className="mono strong-link">{a.number ?? t("status.Draft")}</span></Link><div className="muted small">{a.title}</div></td>
                <td data-label={t("sugar.period")}>{date(a.periodFrom)} – {date(a.periodTo)}</td>
                <td data-label={t("sugar.buyers")} className="num">{new Set(a.lines.map((l) => l.buyerId)).size}</td>
                <td data-label={t("sugar.allocatedT")} className="num">{plain(a.tonnes, 3)}</td>
                <td data-label={t("sugar.orderedT")} className="num">{plain(t50(a.ordered), 3)}</td>
                <td data-label={t("sugar.loadedT")} className="num">{plain(t50(a.loaded), 3)}</td>
                <td data-label={t("fields.amount")} className="num">{formatMoney(a.amount)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[a.status]}>{t(`status.${a.status}`)}</ObjectStatus></td>
              </tr>
            );
          })}</tbody>
        </table>
      ) : <div className="empty">{allocations.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type AllocRow = { key: number; buyerId: string; channel: BuyerChannel; region: string; productId: string; warehouseId: string; qty: string; price: string };
let nextKey = 1;

export function AllocationForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("allocation-form");
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/allocations/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-allocation", sourceId], queryFn: () => api<SugarAllocationDto>(`/api/sugar/allocations/${sourceId}`), enabled: !!sourceId });
  const setup = useSugarSetup();
  const parties = useParties();
  const warehouses = useWarehouses();
  const s = source.data;
  const [rows, setRows] = useState<AllocRow[] | null>(null);
  const save = useMutation({
    mutationFn: (body: object) => (mode === "edit" ? put<SugarAllocationDto>(`/api/sugar/allocations/${sourceId}`, body)
      : post<SugarAllocationDto>("/api/sugar/allocations", mode === "amend" ? { ...body, amendedFromId: sourceId } : body)),
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/allocations/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;

  const customers = (parties.data ?? []).filter((p) => p.type === "Customer");
  const products = (setup.data?.products ?? []).filter((p) => p.isActive);
  const lines = rows ?? (s?.lines ?? []).map((l) => ({ key: nextKey++, buyerId: l.buyerId, channel: l.channel, region: l.region, productId: l.productId,
    warehouseId: l.warehouseId ?? "", qty: String(l.qty), price: String(l.price) }));
  const shown = lines.length ? lines : [{ key: 0, buyerId: "", channel: "Trading" as BuyerChannel, region: "", productId: products[0]?.id ?? "", warehouseId: "", qty: "", price: "" }];
  const setLine = (key: number, change: Partial<AllocRow>) => setRows(shown.map((x) => (x.key === key ? { ...x, ...change } : x)));
  const total = shown.reduce((a, x) => a + (Number(x.qty) || 0) * (Number(x.price) || 0), 0);
  const tonnesTotal = shown.reduce((a, x) => a + (Number(x.qty) || 0) * (products.find((p) => p.id === x.productId)?.unitKg ?? 0) / 1000, 0);
  const stockOn = !!setup.data?.stockInstalled;

  return (
    <DynamicPage
      title={mode === "edit" && s ? t("sugar.editAllocation", { number: s.number ?? t("status.Draft") }) : t("sugar.newAllocation")}
      breadcrumb={<Link to="/sugar/allocations">{t("nav.allocations")}</Link>}
      footer={flow.footer({ onCancel: () => void (keeps && sourceId ? navigate({ to: "/sugar/allocations/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/allocations" })), before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <><button type="submit" form="allocation-form" disabled={save.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {flow.stepper}
      <form id="allocation-form" key={s?.id ?? "new"} onSubmit={(e) => {
        e.preventDefault();
        const f = fieldsOf(e.currentTarget);
        save.mutate({
          companyId: company.id, periodFrom: f.periodFrom, periodTo: f.periodTo, title: f.title, remark: f.remark ?? null,
          lines: shown.filter((x) => x.buyerId && x.productId).map((x) => ({ buyerId: x.buyerId, channel: x.channel, region: x.region, productId: x.productId,
            warehouseId: x.warehouseId || null, qty: Number(x.qty), price: Number(x.price) })),
        });
      }}>
        <section className="object-section">
          <h2>{t("sugar.period")}</h2>
          <div className="form-columns">
            <label>{t("sugar.periodFrom")}<span className="required" aria-hidden>*</span><DateField name="periodFrom" required defaultValue={s && keeps ? s.periodFrom : ""} /></label>
            <label>{t("sugar.periodToLabel")}<span className="required" aria-hidden>*</span><DateField name="periodTo" required defaultValue={s && keeps ? s.periodTo : ""} /></label>
            <label>{t("sugar.allocationTitle")}<span className="required" aria-hidden>*</span><input name="title" required maxLength={80} defaultValue={s?.title ?? ""} placeholder="Tahsas 2019" /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("sugar.buyers")}</h2>
          {!customers.length && <MessageStrip tone="critical">{t("sugar.noCustomers")}</MessageStrip>}
          <datalist id="regions">{REGIONS.map((r) => <option key={r} value={r} />)}</datalist>
          <table className="table lines allocation-lines">
            <thead><tr><th>{t("sugar.buyer")}</th><th>{t("sugar.channel")}</th><th>{t("sugar.region")}</th><th>{t("sugar.product")}</th>{stockOn && <th>{t("sugar.warehouse")}</th>}
              <th className="num">{t("sugar.qty")}</th><th className="num">{t("sugar.pricePerUnit")}</th><th className="num">{t("fields.amount")}</th><th /></tr></thead>
            <tbody>{shown.map((x) => (
              <tr key={x.key}>
                <td><select value={x.buyerId} onChange={(e) => setLine(x.key, { buyerId: e.target.value })} aria-label={t("sugar.buyer")} required>
                  <option value="">—</option>{customers.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select></td>
                <td><select value={x.channel} onChange={(e) => setLine(x.key, { channel: e.target.value as BuyerChannel })} aria-label={t("sugar.channel")}>
                  {BUYER_CHANNELS.map((c) => <option key={c} value={c}>{t(`sugar.channels.${c}`)}</option>)}</select></td>
                <td><input list="regions" value={x.region} maxLength={80} onChange={(e) => setLine(x.key, { region: e.target.value })} aria-label={t("sugar.region")} required /></td>
                <td><select value={x.productId} onChange={(e) => setLine(x.key, { productId: e.target.value })} aria-label={t("sugar.product")} required>
                  <option value="">—</option>{products.map((p) => <option key={p.id} value={p.id} title={p.name}>{p.code}</option>)}</select></td>
                {stockOn && <td><select value={x.warehouseId} onChange={(e) => setLine(x.key, { warehouseId: e.target.value })} aria-label={t("sugar.warehouse")}>
                  <option value="">{t("sugar.productStore")}</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code}</option>)}</select></td>}
                <td className="num"><input type="number" min="0.001" step="0.001" value={x.qty} onChange={(e) => setLine(x.key, { qty: e.target.value })} aria-label={t("sugar.qty")} required /></td>
                <td className="num"><input type="number" min="0" step="0.0001" value={x.price} onChange={(e) => setLine(x.key, { price: e.target.value })} aria-label={t("sugar.pricePerUnit")} required /></td>
                <td className="num">{formatAmount((Number(x.qty) || 0) * (Number(x.price) || 0))}</td>
                <td><button type="button" className="icon-button" onClick={() => setRows(shown.filter((y) => y.key !== x.key))} aria-label={t("ui.remove")}><Trash2 size={16} /></button></td>
              </tr>
            ))}</tbody>
            <tfoot><tr className="strong"><td colSpan={stockOn ? 5 : 4}>{t("common.total")} · {plain(tonnesTotal, 3)} t</td><td /><td /><td className="num">{formatAmount(total)}</td><td /></tr></tfoot>
          </table>
          <button type="button" className="secondary" onClick={() => setRows([...shown, { key: nextKey++, buyerId: "", channel: "Trading", region: "",
            productId: products[0]?.id ?? "", warehouseId: "", qty: "", price: shown[shown.length - 1]?.price ?? "" }])}>{t("sugar.addBuyer")}</button>
          <p className="muted small">{t("sugar.allocationHint")}</p>
        </section>
      </form>
    </DynamicPage>
  );
}

export function AllocationDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/allocations/$id" });
  const allocation = useQuery({ queryKey: ["sugar-allocation", id], queryFn: () => api<SugarAllocationDto>(`/api/sugar/allocations/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<SugarAllocationDto>(`/api/sugar/allocations/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-allocation", id], x); invalidate(queryClient); } });
  if (allocation.isPending) return <PageLoading />;
  if (allocation.isError) return <MessageStrip tone="negative">{allocation.error.message}</MessageStrip>;
  const a = allocation.data;
  const may = rightsOn(me, "sugar.sales");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const open = a.status === "Submitted" && may.create;

  return (
    <ObjectPage
      steps={documentSteps(t, a.status)}
      breadcrumb={<Link to="/sugar/allocations">{t("nav.allocations")}</Link>}
      title={a.number ?? t("status.Draft")}
      subtitle={`${a.title} · ${date(a.periodFrom)} – ${date(a.periodTo)}`}
      status={<ObjectStatus tone={DOC_TONE[a.status]}>{t(`status.${a.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("sugar.allocatedT"), value: tonnes(a.tonnes) },
        { label: t("fields.amount"), value: formatMoney(a.amount) },
        { label: t("sugar.ordered"), value: plain(a.ordered, 3) },
        { label: t("sugar.loaded"), value: plain(a.loaded, 3) },
        { label: t("sugar.balance"), value: plain(a.balance, 3) },
      ]}
      quickActions={[
        ...(open ? [{ key: "order", label: t("sugar.newLoadingOrder"), icon: FileText, tone: "blue" as const,
          link: (className: string, content: React.ReactNode) => <Link to="/sugar/loading-orders/new" search={{ allocation: a.id }} className={className}>{content}</Link> }] : []),
        { key: "orders", label: t("nav.loadingOrders"), icon: Receipt, tone: "purple",
          link: (className, content) => <Link to="/sugar/loading-orders" search={{ allocation: a.id }} className={className}>{content}</Link> },
      ]}
      actions={<>
        {a.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("fleet.submit")}</button>}
        <LifecycleActions doc={a} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/allocations/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/allocations/${id}`} onDeleted={() => void navigate({ to: "/sugar/allocations" }).then(() => invalidate(queryClient))} />
        <More>
          {a.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("sugar.confirmCancelAllocation")} onClick={() => act.mutate("cancel")}
            disabled={act.isPending}>{t("sugar.cancelAllocation")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={a} link={(to, number) => <Link to="/sugar/allocations/$id" params={{ id: to }}>{number}</Link>} />
        {a.status === "Draft" && <MessageStrip tone="information">{t("sugar.draftAllocationNote")}</MessageStrip>}
      </>}
      sections={[
        { id: "buyers", title: t("sugar.buyers"), content: (
          <table className="table responsive">
            <thead><tr><th>{t("sugar.buyer")}</th><th>{t("sugar.region")}</th><th>{t("sugar.product")}</th><th className="num">{t("sugar.allocated")}</th>
              <th className="num">{t("sugar.pricePerUnit")}</th><th className="num">{t("sugar.ordered")}</th><th className="num">{t("sugar.loaded")}</th><th className="num">{t("sugar.balance")}</th><th /></tr></thead>
            <tbody>{a.lines.map((l) => (
              <tr key={l.id}>
                <td data-label={t("sugar.buyer")}>{l.buyerName}<div className="muted small">{t(`sugar.channels.${l.channel}`)}{l.buyerTin ? ` · ${l.buyerTin}` : ""}</div></td>
                <td data-label={t("sugar.region")}>{l.region}</td>
                <td data-label={t("sugar.product")}>{l.productCode}</td>
                <td data-label={t("sugar.allocated")} className="num">{qty(l.qty, l.unitKg)}<div className="muted small">{tonnes(l.tonnes)}</div></td>
                <td data-label={t("sugar.pricePerUnit")} className="num">{formatAmount(l.price)}</td>
                <td data-label={t("sugar.ordered")} className="num">{plain(l.ordered, 3)}</td>
                <td data-label={t("sugar.loaded")} className="num">{plain(l.loaded, 3)}</td>
                <td data-label={t("sugar.balance")} className={`num${l.balance <= 0 ? " muted" : " strong"}`}>{plain(l.balance, 3)}</td>
                <td>{open && l.balance > 0 && <Link to="/sugar/loading-orders/new" search={{ allocation: a.id, line: l.id }}>{t("sugar.order")}</Link>}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr className="strong"><td colSpan={3}>{t("common.total")}</td><td className="num">{plain(a.qty, 3)}</td><td /><td className="num">{plain(a.ordered, 3)}</td>
              <td className="num">{plain(a.loaded, 3)}</td><td className="num">{plain(a.balance, 3)}</td><td /></tr></tfoot>
          </table>
        ) },
        ...(a.remark ? [{ id: "remark", title: t("fleet.remark"), content: <p>{a.remark}</p> }] : []),
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "SugarAllocation"),
      ]}
    />
  );
}

// ---------------------------------------------------------------- loading orders

export function LoadingOrderList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const search = useSearch({ from: "/sugar/loading-orders" });
  const [status, setStatus] = useState("");
  const orders = useQuery({
    queryKey: ["sugar-orders", company?.id, search.allocation ?? ""],
    queryFn: () => api<LoadingOrderDto[]>(`/api/sugar/loading-orders?companyId=${company!.id}${search.allocation ? `&allocationId=${search.allocation}` : ""}`),
    enabled: !!company,
  });
  const rows = useMemo(() => (orders.data ?? []).filter((o) => !status || (status === "toLoad" ? o.status === "Submitted" && o.remaining > 0 : o.status === status)), [orders.data, status]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.loadingOrders")}
      filters={
        <FilterBar>
          <FilterField label={t("fields.status")}>
            <select value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="toLoad">{t("sugar.toLoad")}</option>
              <option value="Draft">{t("status.Draft")}</option><option value="Submitted">{t("status.Submitted")}</option><option value="Cancelled">{t("status.Cancelled")}</option>
            </select>
          </FilterField>
          {search.allocation && <FilterField label={t("sugar.allocation")}><Link to="/sugar/loading-orders">{t("sugar.allAllocations")}</Link></FilterField>}
        </FilterBar>
      }
      tableTitle={t("nav.loadingOrders")}
      count={rows.length}
      toolbar={can(me, "sugar.sales.create") && <button onClick={() => void navigate({ to: "/sugar/loading-orders/new", search: { allocation: search.allocation } })}>{t("sugar.newLoadingOrder")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.buyer")}</th><th>{t("sugar.product")}</th><th className="num">{t("sugar.qty")}</th>
            <th className="num">{t("sugar.loaded")}</th><th className="num">{t("common.total")}</th><th>{t("sugar.invoice")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((o) => (
            <tr key={o.id} className="navigable" onClick={() => void navigate({ to: "/sugar/loading-orders/$id", params: { id: o.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/loading-orders/$id" params={{ id: o.id }} className="row-link" onClick={(e) => e.stopPropagation()}>
                <span className="mono strong-link">{o.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(o.date, me.calendar, am)}</td>
              <td data-label={t("sugar.buyer")}>{o.buyerName}<div className="muted small">{o.region}</div></td>
              <td data-label={t("sugar.product")}>{o.productCode}</td>
              <td data-label={t("sugar.qty")} className="num">{plain(o.qty, 3)}</td>
              <td data-label={t("sugar.loaded")} className="num">{plain(o.loaded, 3)}</td>
              <td data-label={t("common.total")} className="num">{formatMoney(o.total)}</td>
              <td data-label={t("sugar.invoice")} className="mono">{o.invoiceNumber ?? ""}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[o.status]}>{t(`status.${o.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{orders.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** A loading order: the allocation line, the quantity, what it comes to, and the buyer's payment, which must match it before it is submitted. */
export function LoadingOrderForm() {
  const { t, i18n } = useTranslation();
  const flow = useStepFlow("order-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/loading-orders/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-order", sourceId], queryFn: () => api<LoadingOrderDto>(`/api/sugar/loading-orders/${sourceId}`), enabled: !!sourceId });
  const allocations = useAllocations();
  const banks = useBankAccounts();
  const s = source.data;
  const [allocationId, setAllocationId] = useState<string | null>(null);
  const [lineId, setLineId] = useState<string | null>(null);
  const [amount, setAmount] = useState<string | null>(null);
  const [qtyText, setQty] = useState<string | null>(null);
  const [withheld, setWithheld] = useState<string | null>(null);
  const [method, setMethod] = useState<SalePaymentMethod | null>(null);
  const aid = allocationId ?? s?.allocationId ?? search.allocation ?? "";
  const allocation = allocations.data?.find((a) => a.id === aid);
  const lid = lineId ?? s?.allocationLineId ?? search.line ?? (allocation?.lines.length === 1 ? allocation.lines[0]?.id ?? "" : "");
  const line = allocation?.lines.find((l) => l.id === lid);
  const q = Number(qtyText ?? (s ? s.qty : "")) || 0;
  const terms = useQuery({
    queryKey: ["sugar-terms", aid, lid, q, mode === "edit" ? sourceId : ""],
    queryFn: () => api<SaleTermsDto>(`/api/sugar/loading-orders/terms?companyId=${company!.id}&allocationId=${aid}&lineId=${lid}&qty=${q}${mode === "edit" && sourceId ? `&excludingId=${sourceId}` : ""}`),
    enabled: !!company && !!aid && !!lid,
  });
  const mayPost = can(me, "sugar.sales.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<LoadingOrderDto>(`/api/sugar/loading-orders/${sourceId}`, body)
        : await post<LoadingOrderDto>("/api/sugar/loading-orders", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<LoadingOrderDto>(`/api/sugar/loading-orders/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/loading-orders/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/loading-orders/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;

  const usable = (allocations.data ?? []).filter((a) => a.status === "Submitted" && (a.balance > 0 || a.id === aid));
  const tm = terms.data;
  const w = Number(withheld ?? (s ? s.payment.withheld : tm?.suggestedWithheld ?? 0)) || 0;
  const payable = tm ? tm.total - w : 0;
  const pay = s?.payment;
  const m = method ?? pay?.method ?? "Cpo";
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");

  const submit = (postIt: boolean) => {
    const form = document.getElementById("order-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({ submit: postIt, body: {
      companyId: company.id, allocationId: aid, allocationLineId: lid, date: f.date, qty: q, truckPlate: f.truckPlate ?? null, driver: f.driver ?? null, remark: f.remark ?? null,
      payment: { method: m, reference: f.reference ?? null, bank: f.bank ?? null, paidOn: f.paidOn ?? null, amount: Number(amount ?? pay?.amount ?? 0),
        depositAccount: f.depositAccount ?? null, withheld: w, withholdingReceipt: w > 0 ? f.withholdingReceipt ?? null : null },
    } });
  };

  return (
    <DynamicPage
      title={mode === "edit" && s ? t("sugar.editLoadingOrder", { number: s.number ?? t("status.Draft") }) : t("sugar.newLoadingOrder")}
      breadcrumb={<Link to="/sugar/loading-orders">{t("nav.loadingOrders")}</Link>}
      footer={flow.footer({ onCancel: () => void (keeps && sourceId ? navigate({ to: "/sugar/loading-orders/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/loading-orders" })), before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={save.isPending}>{t("fleet.saveAndSubmit")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={save.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {allocations.data && !usable.length && <MessageStrip tone="critical">{t("sugar.noOpenAllocation")} <Link to="/sugar/allocations">{t("nav.allocations")}</Link></MessageStrip>}
      {flow.stepper}
      <form id="order-form" key={s?.id ?? "new"} onSubmit={(e) => { e.preventDefault(); submit(mayPost); }}>
        <section className="object-section">
          <h2>{t("sugar.order")}</h2>
          <div className="form-columns">
            <label>{t("sugar.allocation")}<span className="required" aria-hidden>*</span>
              <select required value={aid} onChange={(e) => { setAllocationId(e.target.value); setLineId(""); }}>
                <option value="">—</option>{usable.map((a) => <option key={a.id} value={a.id}>{a.number} · {a.title}</option>)}</select></label>
            <label>{t("sugar.buyer")}<span className="required" aria-hidden>*</span>
              <select required value={lid} onChange={(e) => setLineId(e.target.value)}>
                <option value="">—</option>{allocation?.lines.map((l) => <option key={l.id} value={l.id}>{l.buyerName} · {l.region} · {l.productCode} ({plain(l.balance, 3)})</option>)}</select></label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={s && keeps ? s.date : todayIso()} /></label>
            <label>{t("sugar.qty")}<span className="required" aria-hidden>*</span>
              <input type="number" min="0.001" step="0.001" required max={tm?.available} value={qtyText ?? (s ? s.qty : "")} onChange={(e) => setQty(e.target.value)} /></label>
            <label>{t("sugar.truckPlate")}<input name="truckPlate" maxLength={20} defaultValue={s?.truckPlate ?? ""} placeholder="3-A12345" /></label>
            <label>{t("sugar.driver")}<input name="driver" maxLength={140} defaultValue={s?.driver ?? ""} /></label>
          </div>
          {allocation && line && <p className="muted small">{t("sugar.lineNote", { period: `${date(allocation.periodFrom)} – ${date(allocation.periodTo)}`,
            available: plain(tm?.available ?? line.balance, 3), price: formatAmount(line.price) })}</p>}
        </section>
        {tm && (
          <section className="object-section">
            <h2>{t("sugar.comesTo")}</h2>
            <table className="table totals-table">
              <tbody>
                <tr><td>{t("sugar.netBeforeVat")}</td><td className="num">{formatAmount(tm.net)}</td></tr>
                <tr><td>{t("sugar.vatAt", { rate: plain(tm.vatPercent) })}</td><td className="num">{formatAmount(tm.vat)}</td></tr>
                <tr className="strong"><td>{t("common.total")}</td><td className="num">{formatAmount(tm.total)}</td></tr>
                {w > 0 && <tr><td>{t("sugar.lessWithheld")}</td><td className="num">−{formatAmount(w)}</td></tr>}
                <tr className="strong"><td>{t("sugar.toPay")}</td><td className="num">{formatAmount(payable)}</td></tr>
              </tbody>
            </table>
          </section>
        )}
        <section className="object-section">
          <h2>{t("sugar.payment")}</h2>
          <div className="form-columns">
            <label>{t("sugar.paymentMethod")}<select value={m} onChange={(e) => setMethod(e.target.value as SalePaymentMethod)}>
              {PAYMENT_METHODS.map((x) => <option key={x} value={x}>{t(`sugar.methodsPay.${x}`)}</option>)}</select></label>
            <label>{t(`sugar.paymentRef.${m}`)}<input name="reference" maxLength={60} defaultValue={pay?.reference ?? ""} /></label>
            {m !== "Cash" && <label>{t("sugar.bank")}<input name="bank" maxLength={80} defaultValue={pay?.bank ?? ""} placeholder="CBE" /></label>}
            <label>{t("sugar.paidOn")}<DateField name="paidOn" defaultValue={pay?.paidOn ?? ""} /></label>
            <label>{t("sugar.amountPaid")}
              <span className="input-with-button">
                <input type="number" min="0" step="0.01" value={amount ?? (pay ? pay.amount || "" : "")} onChange={(e) => setAmount(e.target.value)} />
                {tm && <button type="button" className="secondary" onClick={() => setAmount(payable.toFixed(2))}>{t("sugar.fillToPay")}</button>}
              </span></label>
            <label>{t("sugar.depositAccount")}<input name="depositAccount" list="deposit-accounts" maxLength={20} defaultValue={pay?.depositAccount ?? (m === "Cash" ? "1110" : "1120")} />
              <datalist id="deposit-accounts">{banks.data?.map((b) => <option key={b.id} value={b.ledgerAccountCode}>{b.name}</option>)}</datalist></label>
            <label>{t("sugar.withheldByBuyer")}<input type="number" min="0" step="0.01" value={withheld ?? (s ? s.payment.withheld || "" : tm?.suggestedWithheld || "")}
              onChange={(e) => setWithheld(e.target.value)} /></label>
            {w > 0 && <label>{t("sugar.withholdingReceipt")}<span className="required" aria-hidden>*</span><input name="withholdingReceipt" required maxLength={60} defaultValue={pay?.withholdingReceipt ?? ""} /></label>}
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
          {tm && <p className="muted small">{tm.suggestedWithheld > 0 ? t("sugar.withholdingHint", { rate: plain(tm.withholdingRatePercent), threshold: formatAmount(tm.withholdingThreshold) })
            : t("sugar.noWithholdingHint")}</p>}
        </section>
      </form>
    </DynamicPage>
  );
}

export function LoadingOrderDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/loading-orders/$id" });
  const order = useQuery({ queryKey: ["sugar-order", id], queryFn: () => api<LoadingOrderDto>(`/api/sugar/loading-orders/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<LoadingOrderDto>(`/api/sugar/loading-orders/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-order", id], x); invalidate(queryClient); } });
  if (order.isPending) return <PageLoading />;
  if (order.isError) return <MessageStrip tone="negative">{order.error.message}</MessageStrip>;
  const o = order.data;
  const may = rightsOn(me, "sugar.sales");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const p = o.payment;
  const canLoad = o.status === "Submitted" && o.remaining > 0 && can(me, "sugar.gate-passes.create");

  return (
    <ObjectPage
      steps={documentSteps(t, o.status)}
      breadcrumb={<Link to="/sugar/loading-orders">{t("nav.loadingOrders")}</Link>}
      title={o.number ?? t("status.Draft")}
      subtitle={`${o.buyerName} · ${o.region} · ${date(o.date)}`}
      status={<ObjectStatus tone={DOC_TONE[o.status]}>{t(`status.${o.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("sugar.qty"), value: qty(o.qty, o.unitKg) },
        { label: t("sugar.tonnesShort"), value: tonnes(o.tonnes) },
        { label: t("common.total"), value: formatMoney(o.total) },
        { label: t("sugar.loaded"), value: plain(o.loaded, 3) },
        { label: t("sugar.remaining"), value: plain(o.remaining, 3), tone: o.status === "Submitted" && o.remaining > 0 ? "critical" : undefined },
      ]}
      quickActions={[
        ...(canLoad ? [{ key: "pass", label: t("sugar.newGatePass"), icon: Truck, tone: "green" as const,
          link: (className: string, content: React.ReactNode) => <Link to="/sugar/gate-passes/new" search={{ order: o.id }} className={className}>{content}</Link> }] : []),
        { key: "allocation", label: o.allocationNumber, icon: FileText, tone: "purple",
          link: (className, content) => <Link to="/sugar/allocations/$id" params={{ id: o.allocationId }} className={className}>{content}</Link> },
      ]}
      actions={<>
        {o.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("sugar.checkPaymentSubmit")}</button>}
        <LifecycleActions doc={o} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/loading-orders/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/loading-orders/${id}`} onDeleted={() => void navigate({ to: "/sugar/loading-orders" }).then(() => invalidate(queryClient))} />
        <More>
          {o.status === "Submitted" && may.cancel && o.loaded === 0 && <button className="secondary" data-confirm={t("sugar.confirmCancelOrder")} onClick={() => act.mutate("cancel")}
            disabled={act.isPending}>{t("sugar.cancelOrder")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={o} link={(to, number) => <Link to="/sugar/loading-orders/$id" params={{ id: to }}>{number}</Link>} />
        {o.status === "Draft" && !o.isPaid && <MessageStrip tone="critical">{t("sugar.unpaidNote", { amount: formatMoney(o.payable) })}</MessageStrip>}
        {o.status === "Submitted" && o.remaining === 0 && <MessageStrip tone="positive">{t("sugar.fullyLoaded")}</MessageStrip>}
        {o.status === "Cancelled" && <MessageStrip tone="information">{t("sugar.refundNote", { amount: formatMoney(o.payment.amount), note: o.creditNoteNumber ?? "…" })}</MessageStrip>}
      </>}
      sections={[
        { id: "order", title: t("sugar.order"), content: (
          <Fields items={[
            { label: t("sugar.allocation"), value: <Link to="/sugar/allocations/$id" params={{ id: o.allocationId }}>{o.allocationNumber}</Link> },
            { label: t("sugar.buyer"), value: `${o.buyerName}${o.buyerTin ? ` · TIN ${o.buyerTin}` : ""}` },
            { label: t("sugar.channel"), value: t(`sugar.channels.${o.channel}`) },
            { label: t("sugar.product"), value: `${o.productCode} · ${o.productName}` },
            { label: t("sugar.pricePerUnit"), value: formatAmount(o.price) },
            { label: t("sugar.truckPlate"), value: o.truckPlate, hidden: !o.truckPlate },
            { label: t("sugar.driver"), value: o.driver, hidden: !o.driver },
            { label: t("fleet.remark"), value: o.remark, hidden: !o.remark },
          ]} />
        ) },
        { id: "payment", title: t("sugar.payment"), content: (
          <>
            <table className="table totals-table">
              <tbody>
                <tr><td>{t("sugar.netBeforeVat")}</td><td className="num">{formatAmount(o.net)}</td></tr>
                <tr><td>{t("sugar.vatAt", { rate: plain(o.vatPercent) })}</td><td className="num">{formatAmount(o.vat)}</td></tr>
                <tr className="strong"><td>{t("common.total")}</td><td className="num">{formatAmount(o.total)}</td></tr>
                {p.withheld > 0 && <tr><td>{t("sugar.lessWithheld")} · {p.withholdingReceipt}</td><td className="num">−{formatAmount(p.withheld)}</td></tr>}
                <tr className="strong"><td>{t("sugar.toPay")}</td><td className="num">{formatAmount(o.payable)}</td></tr>
                <tr><td>{t("sugar.amountPaid")}</td><td className={`num${o.isPaid ? "" : " error"}`}>{formatAmount(p.amount)}</td></tr>
              </tbody>
            </table>
            <Fields items={[
              { label: t("sugar.paymentMethod"), value: `${t(`sugar.methodsPay.${p.method}`)} ${p.reference ?? ""}${p.bank ? ` · ${p.bank}` : ""}` },
              { label: t("sugar.paidOn"), value: p.paidOn ? date(p.paidOn) : "—" },
              { label: t("sugar.depositAccount"), value: p.depositAccount ?? "—" },
              { label: t("sugar.invoice"), value: o.invoiceNumber ?? (o.status === "Submitted" ? t("sugar.invoicePending") : "—") },
              { label: t("sugar.creditNote"), value: o.creditNoteNumber, hidden: !o.creditNoteNumber },
            ]} />
          </>
        ) },
        { id: "loading", title: t("sugar.loading"), content: o.gatePasses.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.truckPlate")}</th><th>{t("sugar.driver")}</th><th className="num">{t("sugar.qty")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{o.gatePasses.map((g) => (
              <tr key={g.id}><td data-label={t("fields.number")}><Link to="/sugar/gate-passes/$id" params={{ id: g.id }}>{g.number ?? t("status.Draft")}</Link></td>
                <td data-label={t("fleet.date")}>{date(g.date)}</td><td data-label={t("sugar.truckPlate")} className="mono">{g.truckPlate}</td><td data-label={t("sugar.driver")}>{g.driver}</td>
                <td data-label={t("sugar.qty")} className="num">{plain(g.qty, 3)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[g.status]}>{t(`status.${g.status}`)}</ObjectStatus></td></tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("sugar.nothingLoaded")}</div> },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "LoadingOrder"),
      ]}
    />
  );
}

// ---------------------------------------------------------------- gate passes

export function GatePassList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const passes = useQuery({ queryKey: ["sugar-passes", company?.id], queryFn: () => api<GatePassDto[]>(`/api/sugar/gate-passes?companyId=${company!.id}`), enabled: !!company });
  const rows = passes.data ?? [];
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.gatePasses")}
      tableTitle={t("nav.gatePasses")}
      count={rows.length}
      toolbar={can(me, "sugar.gate-passes.create") && <button onClick={() => void navigate({ to: "/sugar/gate-passes/new", search: {} })}>{t("sugar.newGatePass")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("sugar.loadingOrder")}</th><th>{t("sugar.buyer")}</th><th>{t("sugar.truckPlate")}</th>
            <th className="num">{t("sugar.qty")}</th><th className="num">{t("sugar.tonnesShort")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((g) => (
            <tr key={g.id} className="navigable" onClick={() => void navigate({ to: "/sugar/gate-passes/$id", params: { id: g.id } })}>
              <td data-label={t("fields.number")}><Link to="/sugar/gate-passes/$id" params={{ id: g.id }} className="row-link" onClick={(e) => e.stopPropagation()}>
                <span className="mono strong-link">{g.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("fleet.date")}>{formatDate(g.date, me.calendar, am)}</td>
              <td data-label={t("sugar.loadingOrder")} className="mono">{g.loadingOrderNumber}</td>
              <td data-label={t("sugar.buyer")}>{g.buyerName}</td>
              <td data-label={t("sugar.truckPlate")} className="mono">{g.truckPlate}{g.trailer ? ` + ${g.trailer}` : ""}<div className="muted small">{g.driver}</div></td>
              <td data-label={t("sugar.qty")} className="num">{plain(g.qty, 3)}</td>
              <td data-label={t("sugar.tonnesShort")} className="num">{plain(g.tonnes, 3)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={DOC_TONE[g.status]}>{t(`status.${g.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{passes.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

export function GatePassForm() {
  const { t } = useTranslation();
  const flow = useStepFlow("pass-form");
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/sugar/gate-passes/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["sugar-pass", sourceId], queryFn: () => api<GatePassDto>(`/api/sugar/gate-passes/${sourceId}`), enabled: !!sourceId });
  const orders = useQuery({ queryKey: ["sugar-orders", company?.id, ""], queryFn: () => api<LoadingOrderDto[]>(`/api/sugar/loading-orders?companyId=${company!.id}`), enabled: !!company });
  const s = source.data;
  const [orderId, setOrderId] = useState<string | null>(null);
  const oid = orderId ?? s?.loadingOrderId ?? search.order ?? "";
  const order = orders.data?.find((o) => o.id === oid);
  const mayPost = can(me, "sugar.gate-passes.submit");
  const save = useMutation({
    mutationFn: async ({ body, submit }: { body: object; submit: boolean }) => {
      const draft = mode === "edit" ? await put<GatePassDto>(`/api/sugar/gate-passes/${sourceId}`, body)
        : await post<GatePassDto>("/api/sugar/gate-passes", mode === "amend" ? { ...body, amendedFromId: sourceId } : body);
      return submit ? submitOrKeepDraft(mode, () => post<GatePassDto>(`/api/sugar/gate-passes/${draft.id}/submit`),
        () => { invalidate(queryClient); void navigate({ to: "/sugar/gate-passes/new", search: { edit: draft.id }, replace: true }); }) : draft;
    },
    onSuccess: (x) => { invalidate(queryClient); void navigate({ to: "/sugar/gate-passes/$id", params: { id: x.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const open = (orders.data ?? []).filter((o) => o.status === "Submitted" && (o.remaining > 0 || o.id === oid));

  const submit = (postIt: boolean) => {
    const form = document.getElementById("pass-form") as HTMLFormElement;
    if (!form.reportValidity()) return;
    const f = fieldsOf(form);
    save.mutate({ submit: postIt, body: {
      companyId: company.id, loadingOrderId: oid, date: f.date, qty: Number(f.qty), truckPlate: f.truckPlate, trailer: f.trailer ?? null, driver: f.driver,
      driverLicence: f.driverLicence ?? null, checkedBy: f.checkedBy ?? null, remark: f.remark ?? null,
    } });
  };

  return (
    <DynamicPage
      title={mode === "edit" && s ? t("sugar.editGatePass", { number: s.number ?? t("status.Draft") }) : t("sugar.newGatePass")}
      breadcrumb={<Link to="/sugar/gate-passes">{t("nav.gatePasses")}</Link>}
      footer={flow.footer({ onCancel: () => void (keeps && sourceId ? navigate({ to: "/sugar/gate-passes/$id", params: { id: sourceId } }) : navigate({ to: "/sugar/gate-passes" })), before: <>{save.isError && <span className="error">{save.error.message}</span>}</>, finish: <>{mayPost && <button onClick={() => submit(true)} disabled={save.isPending}>{t("sugar.letOut")}</button>}
        <button className={mayPost ? "secondary" : undefined} onClick={() => submit(false)} disabled={save.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("inv.saveDraft")}</button></> })}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      {orders.data && !open.length && <MessageStrip tone="critical">{t("sugar.noOrderToLoad")}</MessageStrip>}
      {flow.stepper}
      <form id="pass-form" key={`${s?.id ?? "new"}-${oid}`} onSubmit={(e) => { e.preventDefault(); submit(mayPost); }}>
        <section className="object-section">
          <h2>{t("sugar.loadingOrder")}</h2>
          <div className="form-columns">
            <label>{t("sugar.loadingOrder")}<span className="required" aria-hidden>*</span>
              <select required value={oid} onChange={(e) => setOrderId(e.target.value)}>
                <option value="">—</option>{open.map((o) => <option key={o.id} value={o.id}>{o.number} · {o.buyerName} · {plain(o.remaining, 3)} {t("sugar.left")}</option>)}</select></label>
            <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={s && keeps ? s.date : todayIso()} /></label>
            <label>{t("sugar.qtyLoaded")}<span className="required" aria-hidden>*</span>
              <input type="number" name="qty" min="0.001" step="0.001" max={order?.remaining} required defaultValue={s?.qty ?? order?.remaining ?? ""} /></label>
          </div>
          {order && <p className="muted small">{t("sugar.orderNote", { buyer: order.buyerName, product: `${order.productCode} · ${order.productName}`, qty: plain(order.qty, 3),
            loaded: plain(order.loaded, 3), left: plain(order.remaining, 3) })}</p>}
        </section>
        <section className="object-section">
          <h2>{t("sugar.truck")}</h2>
          <div className="form-columns">
            <label>{t("sugar.truckPlate")}<span className="required" aria-hidden>*</span><input name="truckPlate" required maxLength={20} defaultValue={s?.truckPlate ?? order?.truckPlate ?? ""} placeholder="3-A12345" /></label>
            <label>{t("sugar.trailer")}<input name="trailer" maxLength={20} defaultValue={s?.trailer ?? ""} /></label>
            <label>{t("sugar.driver")}<span className="required" aria-hidden>*</span><input name="driver" required maxLength={140} defaultValue={s?.driver ?? order?.driver ?? ""} /></label>
            <label>{t("sugar.driverLicence")}<input name="driverLicence" maxLength={40} defaultValue={s?.driverLicence ?? ""} /></label>
            <label>{t("sugar.checkedBy")}<input name="checkedBy" maxLength={140} defaultValue={s?.checkedBy ?? ""} /></label>
            <label className="wide">{t("fleet.remark")}<input name="remark" maxLength={300} defaultValue={s?.remark ?? ""} /></label>
          </div>
        </section>
      </form>
    </DynamicPage>
  );
}

export function GatePassDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/sugar/gate-passes/$id" });
  const pass = useQuery({ queryKey: ["sugar-pass", id], queryFn: () => api<GatePassDto>(`/api/sugar/gate-passes/${id}`) });
  const act = useMutation({ mutationFn: (action: "submit" | "cancel") => post<GatePassDto>(`/api/sugar/gate-passes/${id}/${action}`),
    onSuccess: (x) => { queryClient.setQueryData(["sugar-pass", id], x); invalidate(queryClient); } });
  if (pass.isPending) return <PageLoading />;
  if (pass.isError) return <MessageStrip tone="negative">{pass.error.message}</MessageStrip>;
  const g = pass.data;
  const may = rightsOn(me, "sugar.gate-passes");
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");

  return (
    <ObjectPage
      steps={documentSteps(t, g.status)}
      breadcrumb={<Link to="/sugar/gate-passes">{t("nav.gatePasses")}</Link>}
      title={g.number ?? t("status.Draft")}
      subtitle={`${g.truckPlate} · ${g.buyerName} · ${date(g.date)}`}
      status={<ObjectStatus tone={DOC_TONE[g.status]}>{t(`status.${g.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("sugar.qtyLoaded"), value: qty(g.qty, g.unitKg) },
        { label: t("sugar.tonnesShort"), value: tonnes(g.tonnes) },
        { label: t("sugar.orderLoaded"), value: `${plain(g.orderLoaded, 3)} / ${plain(g.orderQty, 3)}` },
      ]}
      quickActions={[
        { key: "print", label: t("sugar.printGatePass"), icon: Printer, tone: "blue",
          link: (className, content) => <Link to="/print/gate-pass/$id" params={{ id: g.id }} className={className}>{content}</Link> },
        { key: "order", label: g.loadingOrderNumber, icon: FileText, tone: "purple",
          link: (className, content) => <Link to="/sugar/loading-orders/$id" params={{ id: g.loadingOrderId }} className={className}>{content}</Link> },
      ]}
      actions={<>
        {g.status === "Draft" && may.submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("sugar.letOut")}</button>}
        <LifecycleActions doc={g} canWrite={may.create} open={(mode) => void navigate({ to: "/sugar/gate-passes/new", search: { [mode]: id } })}
          deletePath={`/api/sugar/gate-passes/${id}`} onDeleted={() => void navigate({ to: "/sugar/gate-passes" }).then(() => invalidate(queryClient))} />
        <More>
          {g.status === "Submitted" && may.cancel && <button className="secondary" data-confirm={t("sugar.confirmCancelPass")} onClick={() => act.mutate("cancel")}
            disabled={act.isPending}>{t("sugar.cancelGatePass")}</button>}
        </More>
      </>}
      messages={<>
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        <AmendmentNotes doc={g} link={(to, number) => <Link to="/sugar/gate-passes/$id" params={{ id: to }}>{number}</Link>} />
      </>}
      sections={[
        { id: "truck", title: t("sugar.truck"), content: (
          <Fields items={[
            { label: t("sugar.loadingOrder"), value: <Link to="/sugar/loading-orders/$id" params={{ id: g.loadingOrderId }}>{g.loadingOrderNumber}</Link> },
            { label: t("sugar.buyer"), value: g.buyerName },
            { label: t("sugar.product"), value: `${g.productCode} · ${g.productName}` },
            { label: t("sugar.truckPlate"), value: `${g.truckPlate}${g.trailer ? ` + ${g.trailer}` : ""}` },
            { label: t("sugar.driver"), value: `${g.driver}${g.driverLicence ? ` · ${g.driverLicence}` : ""}` },
            { label: t("sugar.checkedBy"), value: g.checkedBy, hidden: !g.checkedBy },
            { label: t("sugar.stockOut"), value: g.stockEntryId ? <Link to="/stock/entries/$id" params={{ id: g.stockEntryId }}>{g.stockEntryNumber}</Link> : "—" },
            { label: t("fleet.remark"), value: g.remark, hidden: !g.remark },
          ]} />
        ) },
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "GatePass"),
      ]}
    />
  );
}

/** The gate pass on paper, for the guard: the truck, the driver and the bags, signed at the store and at the gate. */
export function PrintGatePass() {
  const { t, i18n } = useTranslation();
  const { id } = useParams({ from: "/print/gate-pass/$id" });
  const pass = useQuery({ queryKey: ["sugar-pass", id], queryFn: () => api<GatePassDto>(`/api/sugar/gate-passes/${id}`) });
  if (!pass.data) return pass.error ? <MessageStrip tone="negative">{pass.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const g = pass.data;
  const date = (iso: string) => formatDate(iso, "Both", i18n.language === "am").replace("\n", " ");
  return (
    <Voucher back={<Link to="/sugar/gate-passes/$id" params={{ id }} className="back">← {g.number ?? t("status.Draft")}</Link>} model={{
      title: t("sugar.gatePassTitle"), subtitle: t("sugar.gatePassTitleAm"), number: g.number ?? undefined, date: g.date, status: g.status, total: 0, lines: [],
      party: { label: t("sugar.buyer"), name: g.buyerName },
      fields: [
        { label: t("sugar.loadingOrder"), value: g.loadingOrderNumber },
        { label: t("sugar.truckPlate"), value: `${g.truckPlate}${g.trailer ? ` + ${g.trailer}` : ""}` },
        { label: t("sugar.driver"), value: `${g.driver}${g.driverLicence ? ` · ${g.driverLicence}` : ""}` },
        { label: t("fleet.date"), value: date(g.date) },
      ],
      body: (
        <table className="table">
          <thead><tr><th>{t("sugar.product")}</th><th className="num">{t("sugar.qty")}</th><th className="num">{t("sugar.tonnesShort")}</th></tr></thead>
          <tbody><tr><td>{g.productCode} · {g.productName}</td><td className="num strong">{plain(g.qty, 3)}</td><td className="num">{plain(g.tonnes, 3)}</td></tr></tbody>
        </table>
      ),
      note: t("sugar.gatePassNote", { loaded: plain(g.orderLoaded, 3), qty: plain(g.orderQty, 3) }),
      signatures: [t("sugar.storekeeper"), t("sugar.driver"), t("sugar.gateGuard")],
    }} />
  );
}

// ---------------------------------------------------------------- report

/** Sugar sold in a period by buyer, region and channel, against what was allocated. */
export function SugarSalesReport() {
  const { t } = useTranslation();
  const { company } = useSession();
  const today = todayIso();
  const [from, setFrom] = useState(`${today.slice(0, 8)}01`);
  const [to, setTo] = useState(today);
  const report = useQuery({
    queryKey: ["sugar-sales-report", company?.id, from, to],
    queryFn: () => api<SugarSalesReportDto>(`/api/sugar/reports/sugar-sales?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!from && !!to,
  });
  const r = report.data;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const most = Math.max(1, ...(r?.byRegion.map((x) => x.tonnes) ?? [1]));

  return (
    <DynamicPage title={t("nav.sugarSales")}>
      <FilterBar>
        <FilterField label={t("periods.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("periods.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>
      {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
      {r && <>
        <div className="kpis card season-kpis">
          {([[t("sugar.soldT"), tonnes(r.tonnes)], [t("sugar.netBeforeVat"), formatMoney(r.net)], [t("sugar.vat"), formatMoney(r.vat)], [t("sugar.loadedT"), tonnes(r.loadedTonnes)]] as const).map(([label, value]) => (
            <div className="kpi" key={label}><div className="kpi-label">{label}</div><div className="kpi-value">{value}</div></div>
          ))}
        </div>
        <section className="card">
          <h2>{t("sugar.byBuyer")}</h2>
          {r.rows.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("sugar.buyer")}</th><th>{t("sugar.region")}</th><th>{t("sugar.product")}</th><th className="num">{t("sugar.allocated")}</th><th className="num">{t("sugar.ordered")}</th>
                <th className="num">{t("sugar.loaded")}</th><th className="num">{t("sugar.tonnesShort")}</th><th className="num">{t("sugar.netBeforeVat")}</th></tr></thead>
              <tbody>{r.rows.map((x) => (
                <tr key={`${x.buyerId}-${x.productCode}-${x.region}`}>
                  <td data-label={t("sugar.buyer")}>{x.buyerName}<div className="muted small">{t(`sugar.channels.${x.channel}`)}</div></td>
                  <td data-label={t("sugar.region")}>{x.region}</td><td data-label={t("sugar.product")}>{x.productCode}</td>
                  <td data-label={t("sugar.allocated")} className="num">{plain(x.allocated, 3)}</td>
                  <td data-label={t("sugar.ordered")} className="num">{plain(x.qty, 3)}{x.allocated > 0 && <div className="muted small">{plain(x.qty / x.allocated * 100, 0)} %</div>}</td>
                  <td data-label={t("sugar.loaded")} className="num">{plain(x.loaded, 3)}</td>
                  <td data-label={t("sugar.tonnesShort")} className="num">{plain(x.tonnes, 3)}</td>
                  <td data-label={t("sugar.netBeforeVat")} className="num">{formatAmount(x.net)}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("common.empty")}</div>}
        </section>
        <div className="two-columns">
          <section className="card">
            <h2>{t("sugar.byRegion")}</h2>
            <table className="table"><tbody>{r.byRegion.map((x) => (
              <tr key={x.key}><td>{x.key}</td><td className="num">{tonnes(x.tonnes)}</td><td style={{ width: "40%" }}><div className="bar"><span style={{ width: `${x.tonnes / most * 100}%` }} /></div></td></tr>
            ))}</tbody></table>
          </section>
          <section className="card">
            <h2>{t("sugar.byChannel")}</h2>
            <table className="table"><tbody>{r.byChannel.map((x) => (
              <tr key={x.key}><td>{t(`sugar.channels.${x.key}`)}</td><td className="num">{tonnes(x.tonnes)}</td><td className="num">{formatMoney(x.net)}</td></tr>
            ))}</tbody></table>
          </section>
        </div>
      </>}
    </DynamicPage>
  );
}
