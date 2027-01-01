import { useMemo, useState, type FormEvent } from "react";
import { stateSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useParties, useWarehouses } from "../../lib/queries";
import { can, rightsOn, type PurchaseOrderDto, type RouteDistanceDto, type TransportOrderDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";

const TONE: Record<string, Tone> = { Draft: "critical", OnTheRoad: "information", Delivered: "critical", Billed: "positive", Cancelled: "neutral" };

/** Transport orders: freight per quintal per kilometre, redirections on the road, delivery and the transporter's bill; route distances between our warehouses. */
export function Transport() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const parties = useParties();
  const warehouses = useWarehouses();
  const [stage, setStage] = useState("");
  const [creating, setCreating] = useState(false);
  // A new order, a draft edited (one whose sending failed), or a cancelled order amended under a new number.
  const [form, setForm] = useState<{ mode: "new" | "edit" | "amend"; source?: TransportOrderDto }>({ mode: "new" });
  const [routing, setRouting] = useState(false);
  const [openId, setOpenId] = useState<string | null>(null);
  const [step, setStep] = useState<"destination" | "deliver" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [draft, setDraft] = useState({ from: "", fromPlace: "", to: "", km: "", rate: "", quintals: "" });
  const may = rightsOn(me, "buying.transport");
  const list = useQuery({ queryKey: ["transport-orders", company?.id], queryFn: () => api<TransportOrderDto[]>(`/api/buying/transport/orders?companyId=${company!.id}`), enabled: !!company });
  const routes = useQuery({ queryKey: ["routes", company?.id], queryFn: () => api<RouteDistanceDto[]>(`/api/buying/transport/routes?companyId=${company!.id}`), enabled: !!company });
  const since = new Date(Date.now() - 120 * 86_400_000).toISOString().slice(0, 10);
  const orders = useQuery({
    queryKey: ["purchase-orders", company?.id, since], enabled: !!company && creating,
    queryFn: () => api<PurchaseOrderDto[]>(`/api/buying/purchase-orders?companyId=${company!.id}&from=${since}&to=${todayIso()}`),
  });
  const order = list.data?.find((x) => x.id === openId);
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ["transport-orders"] }); void queryClient.invalidateQueries({ queryKey: ["routes"] }); };
  const create = useMutation({
    mutationFn: async (body: object) => {
      const o = form.mode === "edit" ? await put<TransportOrderDto>(`/api/buying/transport/orders/${form.source!.id}`, body)
        : await post<TransportOrderDto>("/api/buying/transport/orders", form.mode === "amend" ? { ...body, amendedFromId: form.source!.id } : body);
      return post<TransportOrderDto>(`/api/buying/transport/orders/${o.id}/submit`);
    },
    onSuccess: (o) => { setCreating(false); refresh(); setNotice(t("transport.ordered", { number: o.number, amount: formatMoney(o.amount) })); setOpenId(o.id); },
  });
  const act = useMutation({
    mutationFn: ({ path, body }: { path: string; body?: object }) => post<TransportOrderDto>(`/api/buying/transport/orders/${openId}/${path}`, body ?? {}),
    onSuccess: (o, v) => {
      setStep(null); refresh();
      setNotice(v.path === "destination" ? t("transport.redirected", { number: o.number, to: code(o.toWarehouseId), amount: formatMoney(o.amount) })
        : v.path === "deliver" ? t("transport.delivered", { number: o.number, amount: formatMoney(o.amount) })
        : `${o.number}: ${t(`transport.stages.${o.stage}`)}`);
    },
  });
  const setRoute = useMutation({
    mutationFn: (body: object) => put<RouteDistanceDto[]>("/api/buying/transport/routes", body),
    onSuccess: () => { setRouting(false); refresh(); setNotice(t("transport.routeSaved")); },
  });
  const rows = useMemo(() => (list.data ?? []).filter((x) => !stage || x.stage === stage), [list.data, stage]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const code = (id?: string) => warehouses.data?.find((w) => w.id === id)?.code ?? "—";
  const stores = warehouses.data?.filter((w) => !w.isTransit) ?? [];
  const transporters = parties.data?.filter((p) => p.type !== "Customer") ?? [];
  const routeKm = (a?: string, b?: string) => routes.data?.find((r) => (r.fromWarehouseId === a && r.toWarehouseId === b) || (r.fromWarehouseId === b && r.toWarehouseId === a))?.distanceKm;
  const km = draft.km || String(routeKm(draft.from, draft.to) ?? "");
  const estimate = Number(draft.quintals) * Number(km) * Number(draft.rate);
  const from = (o: TransportOrderDto) => o.fromWarehouseId ? code(o.fromWarehouseId) : o.fromPlace;

  const startForm = (mode: "new" | "edit" | "amend", s?: TransportOrderDto) => {
    create.reset();
    setForm({ mode, source: s });
    setDraft(s ? { from: s.fromWarehouseId ?? "", fromPlace: s.fromPlace ?? "", to: s.toWarehouseId, km: String(s.distanceKm), rate: String(s.ratePerQuintalKm), quintals: s.quintals != null ? String(s.quintals) : "" }
      : { from: "", fromPlace: "", to: "", km: "", rate: "", quintals: "" });
    setOpenId(null);
    setCreating(true);
  };

  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, date: f.get("date"), transporterId: f.get("transporterId"), fromWarehouseId: draft.from || null, fromPlace: draft.from ? null : draft.fromPlace || null,
      toWarehouseId: draft.to, distanceKm: km ? Number(km) : null, ratePerQuintalKm: Number(draft.rate), quintals: draft.quintals ? Number(draft.quintals) : null,
      purchaseOrderId: f.get("purchaseOrderId") || null, dispatchReference: f.get("dispatchReference") || null, plateNumber: f.get("plateNumber") || null,
      driverName: f.get("driverName") || null, driverPhone: f.get("driverPhone") || null, remark: f.get("remark") || null,
    });
  };

  return (
    <>
      <ListReport
        title={t("nav.transport")}
        filters={<FilterBar><FilterField label={t("fields.status")}>
          <select value={stage} onChange={(e) => setStage(e.target.value)}><option value="">{t("ui.all")}</option>
            {Object.keys(TONE).map((s) => <option key={s} value={s}>{t(`transport.stages.${s}`)}</option>)}</select>
        </FilterField></FilterBar>}
        messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        tableTitle={t("nav.transport")}
        count={rows.length}
        toolbar={(may.edit || may.create) && <>
        {may.edit && <button className="secondary" onClick={() => setRouting(true)}>{t("transport.routes")}</button>}
        {may.create && <button onClick={() => startForm("new")}>{t("transport.newDestination")}</button>}
      </>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th>{t("transport.transporter")}</th><th>{t("transport.route")}</th>
              <th className="num">{t("transport.freight")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => { setStep(null); setOpenId(x.id); }} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}</td>
                <td data-label={t("attendance.date")} className="nowrap">{date(x.date)}</td>
                <td data-label={t("transport.transporter")}>{x.transporterName}{x.plateNumber && <div className="muted small mono">{x.plateNumber}</div>}</td>
                <td data-label={t("transport.route")}>{from(x)} → {code(x.toWarehouseId)}<div className="muted small">{x.distanceKm} km{x.quintals ? ` · ${x.quintals} qt` : ""}</div></td>
                <td data-label={t("transport.freight")} className="num nowrap">{x.amount ? formatMoney(x.amount) : t("transport.onArrival")}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.stage] ?? "neutral"}>{t(`transport.stages.${x.stage}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={creating} wide title={form.source ? t(`lifecycle.${form.mode}Title`, { number: form.source.number ?? "" }) : t("transport.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="transport-new" disabled={create.isPending}>{t("transport.order")}</button>
          <button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="transport-new" className="dialog-form" onSubmit={onCreate} key={`${form.mode}-${form.source?.id ?? "new"}`}>
          {form.source && <FormModeNote mode={form.mode} number={form.source.number} status={form.source.status} />}
          <label>{t("transport.transporter")}<span className="required" aria-hidden>*</span><select name="transporterId" required defaultValue={form.source?.transporterId ?? ""}><option value="" disabled>—</option>
            {transporters.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={form.source?.date ?? todayIso()} max={todayIso()} required /></label>
          <label>{t("transport.from")}<span className="required" aria-hidden>*</span>
            <select value={draft.from} onChange={(e) => setDraft({ ...draft, from: e.target.value, km: "" })}>
              <option value="">{t("transport.otherPlace")}</option>{stores.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>
          {!draft.from && <label>{t("transport.place")}<span className="required" aria-hidden>*</span>
            <input value={draft.fromPlace} required maxLength={200} placeholder={t("transport.placeHint")} onChange={(e) => setDraft({ ...draft, fromPlace: e.target.value })} /></label>}
          <label>{t("transport.to")}<span className="required" aria-hidden>*</span>
            <select value={draft.to} required onChange={(e) => setDraft({ ...draft, to: e.target.value, km: "" })}>
              <option value="">—</option>{stores.filter((w) => w.id !== draft.from).map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>
          <label>{t("transport.distance")}<span className="required" aria-hidden>*</span>
            <input type="number" min="0.1" step="0.1" required value={km} onChange={(e) => setDraft({ ...draft, km: e.target.value })} /></label>
          {draft.from && draft.to && routeKm(draft.from, draft.to) != null && !draft.km && <p className="muted small">{t("transport.fromRoutes")}</p>}
          <label>{t("transport.rate")}<span className="required" aria-hidden>*</span>
            <input type="number" min="0.0001" step="0.0001" required value={draft.rate} onChange={(e) => setDraft({ ...draft, rate: e.target.value })} /></label>
          <label>{t("transport.quintals")}<input type="number" min="0.01" step="0.01" value={draft.quintals} placeholder={t("transport.weighedOnArrival")}
            onChange={(e) => setDraft({ ...draft, quintals: e.target.value })} /></label>
          <MessageStrip tone="information">{estimate > 0 ? t("transport.estimate", { amount: formatMoney(estimate), quintals: draft.quintals, km, rate: draft.rate })
            : t("transport.pricingHint")}</MessageStrip>
          <label>{t("buy.order")}<select name="purchaseOrderId" defaultValue={form.source?.purchaseOrderId ?? ""}><option value="">{t("transport.noOrder")}</option>
            {orders.data?.filter((o) => o.status === "Submitted").map((o) => <option key={o.id} value={o.id}>{o.number} · {o.supplierName}</option>)}</select></label>
          <label>{t("transport.dispatch")}<input name="dispatchReference" maxLength={60} placeholder="STE-2019-…" defaultValue={form.source?.dispatchReference ?? ""} /></label>
          <label>{t("transport.plate")}<input name="plateNumber" maxLength={30} placeholder="3-A24517" defaultValue={form.source?.plateNumber ?? ""} /></label>
          <label>{t("transport.driver")}<input name="driverName" maxLength={140} defaultValue={form.source?.driverName ?? ""} /></label>
          <label>{t("transport.driverPhone")}<input name="driverPhone" maxLength={30} placeholder="+251 9…" defaultValue={form.source?.driverPhone ?? ""} /></label>
          <label>{t("acc.remark")}<input name="remark" maxLength={300} defaultValue={form.source?.remark ?? ""} /></label>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={order ? stateSteps(t, [t("status.Draft"), t("steps.onTheRoad"), t("steps.delivered"), t("steps.billed")], order.stage, { Draft: 0, OnTheRoad: 1, Delivered: 2, Billed: 3, Cancelled: 1 }, { Cancelled: "status.Cancelled" }) : undefined} open={!!order} wide title={order ? `${order.number} · ${order.transporterName}` : ""} onClose={() => { setOpenId(null); setStep(null); }}
        footer={order && <>
          {!step && <LifecycleActions doc={order} canWrite={may.create} open={(mode) => startForm(mode, order)}
            deletePath={`/api/buying/transport/orders/${order.id}`} onDeleted={() => { setOpenId(null); refresh(); }} />}
          {!step && <Link to="/print/transport-order/$id" params={{ id: order.id }} className="button secondary">{t("print.waybillButton")}</Link>}
          {order.stage === "OnTheRoad" && may.edit && !step && <>
            <button onClick={() => setStep("deliver")}>{t("transport.recordDelivery")}</button>
            <button className="secondary" onClick={() => setStep("destination")}>{t("transport.changeDestination")}</button></>}
          {(order.stage === "Delivered" || (order.stage === "Billed" && order.billStatus === "Cancelled")) && may.edit && !step && can(me, "accounting.invoices.edit") &&
            <button onClick={() => void navigate({ to: "/accounting/invoices/new", search: { kind: "Purchase", transport: order.id } })}>{t("transport.bill")}</button>}
          {["OnTheRoad", "Delivered"].includes(order.stage) && may.cancel && !step &&
            <button className="danger" disabled={act.isPending} data-confirm={t("transport.confirmCancel", { number: order.number })}
              onClick={() => act.mutate({ path: "cancel" })}>{t("transport.cancel")}</button>}
          {step && <button type="submit" form="transport-step" disabled={act.isPending}>{t("common.save")}</button>}
          {step && <button className="secondary" onClick={() => setStep(null)}>{t("common.back")}</button>}
          {!step && <button className="secondary" onClick={() => setOpenId(null)}>{t("common.close")}</button>}
        </>}>
        {order && <>
          {!step && <>
            <AmendmentNotes doc={order} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
            <Fields items={[
              { label: t("fields.status"), value: <ObjectStatus tone={TONE[order.stage] ?? "neutral"}>{t(`transport.stages.${order.stage}`)}</ObjectStatus> },
              { label: t("transport.route"), value: `${from(order)} → ${code(order.toWarehouseId)} · ${order.distanceKm} km` },
              { label: t("transport.pricing"), value: order.quintals ? t("transport.pricingValue", { quintals: order.quintals, km: order.distanceKm, rate: order.ratePerQuintalKm })
                : t("transport.ratePending", { rate: order.ratePerQuintalKm }) },
              { label: t("transport.freight"), value: order.amount ? formatMoney(order.amount) : t("transport.onArrival") },
              { label: t("transport.truck"), value: [order.plateNumber, order.driverName, order.driverPhone].filter(Boolean).join(" · ") || "—" },
              { label: t("buy.order"), value: order.purchaseOrderId && <Link to="/buying/orders/$id" params={{ id: order.purchaseOrderId }}>{order.purchaseOrderNumber}</Link>,
                hidden: !order.purchaseOrderId },
              { label: t("transport.dispatch"), value: order.dispatchReference, hidden: !order.dispatchReference },
              { label: t("transport.deliveredOn"), value: order.deliveredOn && date(order.deliveredOn), hidden: !order.deliveredOn },
              { label: t("transport.bill"), value: order.invoiceId && <><Link to="/accounting/invoices/$id" params={{ id: order.invoiceId }}>{order.invoiceNumber ?? t("status.Draft")}</Link>
                {order.billStatus && <> · {t(`status.${order.billStatus}`)}</>}</>, hidden: !order.invoiceId },
              { label: t("transport.billAccount"), value: <span className="mono">{order.billAccountCode}</span> },
              { label: t("acc.remark"), value: order.remark, hidden: !order.remark },
            ]} />
            {order.stage === "Delivered" && <MessageStrip tone="information">{t(order.purchaseOrderId ? "transport.billInbound" : "transport.billHint")}</MessageStrip>}
            {order.billStatus === "Cancelled" && <MessageStrip tone="critical">{t("transport.billCancelled")}</MessageStrip>}
            {order.changes.length > 0 && <>
              <h3 className="step-title">{t("transport.changes")}</h3>
              <table className="table responsive">
                <thead><tr><th>{t("transport.when")}</th><th>{t("transport.to")}</th><th className="num">{t("transport.freight")}</th><th>{t("transport.reason")}</th></tr></thead>
                <tbody>{order.changes.map((c, i) => (
                  <tr key={i}>
                    <td data-label={t("transport.when")} className="nowrap">{date(c.changedAt.slice(0, 10))}<div className="muted small">{c.changedBy}</div></td>
                    <td data-label={t("transport.to")} className="mono">{code(c.oldWarehouseId)} → {code(c.newWarehouseId)}<div className="muted small">{c.oldDistanceKm} → {c.newDistanceKm} km</div></td>
                    <td data-label={t("transport.freight")} className="num nowrap">{formatMoney(c.oldAmount)} → {formatMoney(c.newAmount)}</td>
                    <td data-label={t("transport.reason")}>{c.reason}</td>
                  </tr>
                ))}</tbody>
              </table>
            </>}
          </>}
          {step === "destination" && (
            <form id="transport-step" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
              e.preventDefault();
              const f = new FormData(e.currentTarget);
              act.mutate({ path: "destination", body: { warehouseId: f.get("warehouseId"), distanceKm: f.get("distanceKm") ? Number(f.get("distanceKm")) : null, reason: f.get("reason") } });
            }}>
              <h3 className="step-title">{t("transport.changeDestination")}</h3>
              <label>{t("transport.newDestination")}<select name="warehouseId" required defaultValue=""><option value="" disabled>—</option>
                {stores.filter((w) => w.id !== order.toWarehouseId && w.id !== order.fromWarehouseId).map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>
              <label>{t("transport.distance")}<input type="number" name="distanceKm" min="0.1" step="0.1" placeholder={t("transport.fromRoutesPlaceholder")} /></label>
              <label>{t("transport.reason")}<span className="required" aria-hidden>*</span><input name="reason" required maxLength={300} /></label>
            </form>
          )}
          {step === "deliver" && (
            <form id="transport-step" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
              e.preventDefault();
              const f = new FormData(e.currentTarget);
              act.mutate({ path: "deliver", body: { date: f.get("date"), quintals: f.get("quintals") ? Number(f.get("quintals")) : null,
                deliveredQtys: order.lines.length ? order.lines.map((_, i) => Number(f.get(`qty${i}`))) : null } });
            }}>
              <h3 className="step-title">{t("transport.recordDelivery")}</h3>
              <label>{t("transport.deliveredOn")}<DateField name="date" defaultValue={todayIso()} min={order.date} max={todayIso()} required /></label>
              <label>{t("transport.quintals")}{!order.quintals && <span className="required" aria-hidden>*</span>}
                <input type="number" name="quintals" min="0.01" step="0.01" required={!order.quintals} defaultValue={order.quintals ?? ""} /></label>
              {order.lines.map((l, i) => <label key={l.itemId}>{l.itemCode} ({t("transport.loaded", { qty: l.qty, uom: l.uom })})
                <input type="number" name={`qty${i}`} min={0} step="0.001" defaultValue={l.qty} required /></label>)}
            </form>
          )}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <Dialog open={routing} title={t("transport.routes")} onClose={() => setRouting(false)}
        footer={<><button type="submit" form="route-form" disabled={setRoute.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setRouting(false)}>{t("common.close")}</button></>}>
        {routes.data?.length ? (
          <table className="table">
            <thead><tr><th>{t("transport.route")}</th><th className="num">km</th></tr></thead>
            <tbody>{routes.data.map((r) => <tr key={r.id}><td className="mono">{code(r.fromWarehouseId)} ↔ {code(r.toWarehouseId)}</td><td className="num">{r.distanceKm}</td></tr>)}</tbody>
          </table>
        ) : <p className="muted">{t("transport.noRoutes")}</p>}
        <form id="route-form" className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          setRoute.mutate({ companyId: company.id, fromWarehouseId: f.get("from"), toWarehouseId: f.get("to"), distanceKm: f.get("km") ? Number(f.get("km")) : null });
        }}>
          <h3 className="step-title">{t("transport.setRoute")}</h3>
          <label>{t("transport.from")}<select name="from" required defaultValue=""><option value="" disabled>—</option>{stores.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>
          <label>{t("transport.to")}<select name="to" required defaultValue=""><option value="" disabled>—</option>{stores.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>
          <label>{t("transport.distance")}<input type="number" name="km" min="0.1" step="0.1" placeholder={t("transport.removeRoute")} /></label>
          {setRoute.isError && <MessageStrip tone="negative">{setRoute.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
