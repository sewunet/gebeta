import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formSource, stateSteps } from "../../lib/lifecycle";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useWarehouses } from "../../lib/queries";
import { can, rightsOn, type BomDto, type EmployeeDto, type JobCardDto, type WorkOrderDto } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, type Tone, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

const stateTone: Record<WorkOrderDto["state"], Tone> = { Draft: "critical", NotStarted: "information", InProcess: "information", Completed: "positive", Stopped: "negative", Cancelled: "neutral" };
const cardTone: Record<JobCardDto["status"], Tone> = { Open: "information", InProgress: "critical", Completed: "positive", Cancelled: "neutral" };
const hours = (minutes: number) => `${Math.floor(minutes / 60)}:${String(Math.round(minutes % 60)).padStart(2, "0")}`;

/** Work orders, by planned start. */
export function WorkOrderList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [from, setFrom] = useState(`${todayIso().slice(0, 4)}-01-01`);
  const [to, setTo] = useState(`${todayIso().slice(0, 4)}-12-31`);
  const list = useQuery({
    queryKey: ["work-orders", company?.id, from, to],
    queryFn: () => api<WorkOrderDto[]>(`/api/manufacturing/work-orders?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  return (
    <ListReport title={t("nav.workOrders")} tableTitle={t("nav.workOrders")} count={list.data?.length}
      filters={<FilterBar>
        <FilterField label={t("wo.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("wo.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>}
      toolbar={can(me, "manufacturing.work-orders.create") && <button onClick={() => void navigate({ to: "/manufacturing/work-orders/new" })}>{t("wo.new")}</button>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("nav.items")}</th><th>{t("wo.plannedStart")}</th><th className="num">{t("wo.made")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.data.map((o) => (
            <tr key={o.id} className="navigable" onClick={() => void navigate({ to: "/manufacturing/work-orders/$id", params: { id: o.id } })}>
              <td data-label={t("fields.number")} className="mono strong-link"><Link to="/manufacturing/work-orders/$id" params={{ id: o.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{o.number}</Link><AmendmentTag doc={o} /></td>
              <td data-label={t("nav.items")}>{o.itemName}</td>
              <td data-label={t("wo.plannedStart")}>{formatDate(o.plannedStart, me.calendar, am)}</td>
              <td data-label={t("wo.made")} className="num">{o.producedQty} / {o.quantity} {o.uom}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={stateTone[o.state]}>{t(`wo.state.${o.state}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("wo.none")}</div>}
    </ListReport>
  );
}

/** A new work order: a submitted BOM, the quantity and the planned start. With ?edit= a draft changes (the BOM stays); with ?amend= a cancelled one is ordered again. */
export function WorkOrderCreate() {
  const { t } = useTranslation();
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { mode, sourceId } = formSource(useSearch({ from: "/manufacturing/work-orders/new" }));
  const source = useQuery({ queryKey: ["work-order", sourceId], queryFn: () => api<WorkOrderDto>(`/api/manufacturing/work-orders/${sourceId}`), enabled: !!sourceId });
  const boms = useQuery({ queryKey: ["boms", company?.id], queryFn: () => api<BomDto[]>(`/api/manufacturing/boms?companyId=${company!.id}`), enabled: !!company });
  const editing = mode === "edit" && !!source.data;
  const create = useMutation({
    mutationFn: (body: object) => editing ? put<WorkOrderDto>(`/api/manufacturing/work-orders/${sourceId}`, body) : post<WorkOrderDto>("/api/manufacturing/work-orders", body),
    onSuccess: (o) => {
      void queryClient.invalidateQueries({ queryKey: ["work-orders"] }); void queryClient.invalidateQueries({ queryKey: ["work-order"] });
      void navigate({ to: "/manufacturing/work-orders/$id", params: { id: o.id } });
    },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && source.isPending) return <PageLoading />;
  const was = source.data;
  const usable = (boms.data ?? []).filter((b) => b.status === "Submitted");
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({ companyId: company.id, bomId: editing ? was!.bomId : f.get("bomId"), quantity: Number(f.get("quantity")), plannedStart: f.get("plannedStart"),
      remark: f.get("remark") || null, amendedFromId: mode === "amend" ? sourceId : undefined });
  };
  return (
    <DynamicPage title={editing ? was!.number ?? t("wo.new") : t("wo.new")} breadcrumb={<Link to="/manufacturing/work-orders">{t("nav.workOrders")}</Link>}
      footer={<>
        {create.isError && <span className="error">{create.error.message}</span>}
        <button type="submit" form="wo-form" disabled={create.isPending}>{t("inv.saveDraft")}</button>
        <button className="secondary" onClick={() => void navigate({ to: "/manufacturing/work-orders" })}>{t("common.cancel")}</button>
      </>}>
      <FormModeNote mode={mode} number={was?.number} status={was?.status} />
      {source.isError && <MessageStrip tone="negative">{source.error.message}</MessageStrip>}
      <form id="wo-form" className="form-columns" onSubmit={onSubmit} key={`${was?.id ?? "new"}-${usable.length}`}>
        <label>{t("wo.bom")}<span className="required" aria-hidden>*</span>
          <select name="bomId" required disabled={editing}
            defaultValue={was && usable.some((b) => b.id === was.bomId) ? was.bomId : usable.find((b) => b.isDefault)?.id ?? ""}>
            <option value="" disabled>—</option>
            {usable.map((b) => <option key={b.id} value={b.id}>{b.name} · {b.itemName}{b.isDefault ? ` (${t("mfg.default")})` : ""}</option>)}
          </select>
        </label>
        <label>{t("mfg.quantity")}<span className="required" aria-hidden>*</span><input name="quantity" type="number" min={0.001} step="any" required defaultValue={was?.quantity} /></label>
        <label>{t("wo.plannedStart")}<DateField name="plannedStart" required defaultValue={was?.plannedStart ?? todayIso()} /></label>
        <label>{t("acc.remark")}<input name="remark" maxLength={500} defaultValue={was?.remark ?? ""} /></label>
      </form>
    </DynamicPage>
  );
}

/** Logs time on a job card: an employee (when the user may see them) or a name, the period, and what was finished. */
function LogTimeDialog({ card, onClose }: { card: JobCardDto | null; onClose: () => void }) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useQuery({
    queryKey: ["employees", company?.id], queryFn: () => api<EmployeeDto[]>(`/api/core/employees?companyId=${company!.id}`),
    enabled: !!company && !!card && can(me, "core.employees.read"),
  });
  const log = useMutation({
    mutationFn: (body: object) => post<JobCardDto>(`/api/manufacturing/job-cards/${card!.id}/time-logs`, body),
    onSuccess: () => { for (const key of ["work-order", "job-cards", "work-orders", "job-card"]) void queryClient.invalidateQueries({ queryKey: [key] }); onClose(); },
  });
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const offset = (v: FormDataEntryValue | null) => `${String(v)}:00+03:00`; // the factory's clock: Addis Ababa
    log.mutate({ employeeId: f.get("employeeId") || null, operator: f.get("operator") || null, from: offset(f.get("from")), to: offset(f.get("to")), completedQty: Number(f.get("completedQty") || 0) });
  };
  const now = new Date(Date.now() + 3 * 3600_000).toISOString().slice(0, 16);
  return (
    <Dialog open={!!card} title={card ? `${card.name} · ${card.operationName} (${card.workstationCode} #${card.machine})` : ""} onClose={onClose}
      footer={<><button type="submit" form="log-form" disabled={log.isPending}>{t("common.save")}</button><button className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      {card && (
        <form id="log-form" className="dialog-form" onSubmit={onSubmit} key={card.id}>
          {employees.data && (
            <label>{t("wo.employee")}
              <SearchSelect name="employeeId" defaultValue=""><option value="">—</option>{employees.data.map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect>
            </label>
          )}
          <label>{t("wo.operator")}<input name="operator" placeholder={t("wo.operatorHint")} /></label>
          <label>{t("wo.fromTime")}<input name="from" type="datetime-local" required defaultValue={now} /></label>
          <label>{t("wo.toTime")}<input name="to" type="datetime-local" required defaultValue={now} /></label>
          <label>{t("wo.completed", { left: card.forQty - card.completedQty })}<input name="completedQty" type="number" min={0} step="any" defaultValue={0} /></label>
          {log.isError && <MessageStrip tone="negative">{log.error.message}</MessageStrip>}
        </form>
      )}
    </Dialog>
  );
}

function JobCardTable({ cards, onLog, showOrder }: { cards: JobCardDto[]; onLog?: (c: JobCardDto) => void; showOrder?: boolean }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const complete = useMutation({
    mutationFn: (id: string) => post<JobCardDto>(`/api/manufacturing/job-cards/${id}/complete`),
    onSuccess: () => { for (const key of ["work-order", "job-cards", "job-card"]) void queryClient.invalidateQueries({ queryKey: [key] }); },
  });
  return (
    <>
      {complete.isError && <MessageStrip tone="negative">{complete.error.message}</MessageStrip>}
      <table className="table responsive">
        <thead><tr><th>{t("fields.number")}</th>{showOrder && <th>{t("nav.workOrders")}</th>}<th>{t("mfg.operations")}</th><th>{t("mfg.workstation")}</th>
          <th className="num">{t("stock.qty")}</th><th className="num">{t("wo.plannedTime")}</th><th className="num">{t("wo.actualTime")}</th><th>{t("fields.status")}</th><th /></tr></thead>
        <tbody>{cards.map((c) => (
          <tr key={c.id}>
            <td data-label={t("fields.number")}><Link to="/manufacturing/job-cards/$id" params={{ id: c.id }} className="mono strong-link">{c.name}</Link></td>
            {showOrder && <td data-label={t("nav.workOrders")}><Link to="/manufacturing/work-orders/$id" params={{ id: c.workOrderId }} className="mono">{c.workOrderName}</Link></td>}
            <td data-label={t("mfg.operations")}>{c.sequence} · {c.operationName}</td>
            <td data-label={t("mfg.workstation")} className="mono">{c.workstationCode} #{c.machine}</td>
            <td data-label={t("stock.qty")} className="num">{c.completedQty} / {c.forQty}</td>
            <td data-label={t("wo.plannedTime")} className="num">{hours(c.plannedMinutes)}</td>
            <td data-label={t("wo.actualTime")} className="num">{hours(c.actualMinutes)}</td>
            <td data-label={t("fields.status")}><ObjectStatus tone={cardTone[c.status]}>{t(`wo.card.${c.status}`)}</ObjectStatus></td>
            <td>{onLog && (c.status === "Open" || c.status === "InProgress") && <>
              <button className="secondary" onClick={() => onLog(c)}>{t("wo.logTime")}</button>
              {c.status === "InProgress" && <button className="secondary" onClick={() => complete.mutate(c.id)} disabled={complete.isPending}>{t("wo.complete")}</button>}
            </>}</td>
          </tr>
        ))}</tbody>
      </table>
    </>
  );
}

/** The shop floor: job cards still to do, with time logging. */
export function JobCards() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const [logging, setLogging] = useState<JobCardDto | null>(null);
  const cards = useQuery({ queryKey: ["job-cards", company?.id], queryFn: () => api<JobCardDto[]>(`/api/manufacturing/job-cards?companyId=${company!.id}`), enabled: !!company });
  if (!company) return <p>{t("common.noCompany")}</p>;
  return (
    <ListReport title={t("nav.jobCards")} tableTitle={t("wo.toDo")} count={cards.data?.length}>
      {cards.data?.length
        ? <JobCardTable cards={cards.data} showOrder onLog={can(me, "manufacturing.job-cards.log") ? setLogging : undefined} />
        : <div className="empty">{cards.isPending ? t("common.loading") : t("wo.noCards")}</div>}
      <LogTimeDialog card={logging} onClose={() => setLogging(null)} />
    </ListReport>
  );
}

/** One work order: plan against actual (materials, operations, cost), its job cards, and its actions. */
export function WorkOrderDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/manufacturing/work-orders/$id" });
  const navigate = useNavigate();
  const [logging, setLogging] = useState<JobCardDto | null>(null);
  const [dialog, setDialog] = useState<"production" | "materials" | "issue" | "receive" | null>(null);
  const warehouses = useWarehouses();
  const order = useQuery({ queryKey: ["work-order", id], queryFn: () => api<WorkOrderDto>(`/api/manufacturing/work-orders/${id}`) });
  const done = (o: WorkOrderDto) => { queryClient.setQueryData(["work-order", id], o); void queryClient.invalidateQueries({ queryKey: ["work-orders"] }); setDialog(null); };
  const act = useMutation({ mutationFn: (action: string) => post<WorkOrderDto>(`/api/manufacturing/work-orders/${id}/${action}`), onSuccess: done });
  const production = useMutation({ mutationFn: (qty: number) => post<WorkOrderDto>(`/api/manufacturing/work-orders/${id}/production`, { qty }), onSuccess: done });
  const materials = useMutation({ mutationFn: (lines: object[]) => put<WorkOrderDto>(`/api/manufacturing/work-orders/${id}/materials-used`, { lines }), onSuccess: done });
  const refreshStock = () => { for (const key of ["stock-balance", "stock-entries", "stock-ledger"]) void queryClient.invalidateQueries({ queryKey: [key] }); };
  const issue = useMutation({ mutationFn: (body: object) => post<WorkOrderDto>(`/api/manufacturing/work-orders/${id}/issue`, body), onSuccess: (o) => { done(o); refreshStock(); } });
  const receive = useMutation({ mutationFn: (body: object) => post<WorkOrderDto>(`/api/manufacturing/work-orders/${id}/receive`, body), onSuccess: (o) => { done(o); refreshStock(); } });
  if (order.isPending) return <PageLoading />;
  if (order.isError) return <MessageStrip tone="negative">{order.error.message}</MessageStrip>;
  const o = order.data;
  const am = i18n.language === "am";
  const submit = can(me, "manufacturing.work-orders.submit");
  const may = rightsOn(me, "manufacturing.work-orders");
  const running = o.state === "NotStarted" || o.state === "InProcess";
  const error = act.error ?? production.error ?? materials.error;
  const stocked = o.stockTracked;
  const warehouseSelect = (name: string) => (
    <select name={name} required defaultValue=""><option value="" disabled>—</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select>
  );

  return (
    <>
      <Dialog open={dialog === "production"} title={t("wo.recordProduction")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="prod-form" disabled={production.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="prod-form" className="dialog-form" onSubmit={(e) => { e.preventDefault(); production.mutate(Number(new FormData(e.currentTarget).get("qty"))); }}>
          <label>{t("wo.madeNow", { uom: o.uom, left: o.quantity - o.producedQty })}<input name="qty" type="number" min={0.001} step="any" required /></label>
          <p className="muted small">{t("wo.productionHint")}</p>
          {production.isError && <MessageStrip tone="negative">{production.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <Dialog open={dialog === "materials"} title={t("wo.materialsUsed")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="mat-form" disabled={materials.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="mat-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          materials.mutate(o.materials.map((m) => ({ itemId: m.itemId, usedQty: Number(f.get(m.itemId) || 0) })));
        }}>
          {o.materials.map((m) => <label key={m.itemId}>{m.itemCode} · {m.itemName} ({t("wo.required")} {m.requiredQty} {m.uom})
            <input name={m.itemId} type="number" min={0} step="any" defaultValue={m.usedQty} /></label>)}
          {materials.isError && <MessageStrip tone="negative">{materials.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <Dialog open={dialog === "issue"} title={t("wo.issue")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="issue-form" disabled={issue.isPending}>{t("wo.issue")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="issue-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          issue.mutate({ date: f.get("date"), lines: o.materials.map((m) => ({ itemId: m.itemId, qty: Number(f.get(m.itemId) || 0), warehouseId: f.get("warehouseId") })).filter((l) => l.qty > 0) });
        }}>
          <label>{t("attendance.date")}<DateField name="date" required defaultValue={todayIso()} /></label>
          <label>{t("wo.fromWarehouse")}{warehouseSelect("warehouseId")}</label>
          {o.materials.map((m) => <label key={m.itemId}>{m.itemCode} · {m.itemName} ({t("wo.stillToIssue", { qty: Math.max(0, m.requiredQty - m.usedQty), uom: m.uom })})
            <input name={m.itemId} type="number" min={0} step="any" defaultValue={Math.max(0, Math.round((m.requiredQty - m.usedQty) * 1000) / 1000)} /></label>)}
          <p className="muted small">{t("wo.issueHint")}</p>
          {issue.isError && <MessageStrip tone="negative">{issue.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <Dialog open={dialog === "receive"} title={t("wo.receive")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="receive-form" disabled={receive.isPending}>{t("wo.receive")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="receive-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          receive.mutate({ date: f.get("date"), qty: Number(f.get("qty")), warehouseId: f.get("warehouseId"), outputWarehouseId: f.get("outputWarehouseId") || null });
        }}>
          <label>{t("attendance.date")}<DateField name="date" required defaultValue={todayIso()} /></label>
          <label>{t("wo.madeNow", { uom: o.uom, left: o.quantity - o.producedQty })}<input name="qty" type="number" min={0.001} step="any" required defaultValue={o.quantity - o.producedQty} /></label>
          <label>{t("wo.intoWarehouse")}{warehouseSelect("warehouseId")}</label>
          {(o.outputs?.length ?? 0) > 0 && <label>{t("wo.outputWarehouse")}
            <select name="outputWarehouseId" defaultValue=""><option value="">{t("wo.sameWarehouse")}</option>{warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>}
          <p className="muted small">{t("wo.receiveHint")}</p>
          {receive.isError && <MessageStrip tone="negative">{receive.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <LogTimeDialog card={logging} onClose={() => setLogging(null)} />
      <ObjectPage
        steps={stateSteps(t, [t("status.Draft"), t("status.Submitted"), t("steps.started"), t("steps.completed")], o.state, { Draft: 0, NotStarted: 1, InProcess: 2, Completed: 3, Stopped: 2, Cancelled: 1 }, { Stopped: "wo.state.Stopped", Cancelled: "status.Cancelled" })}
        breadcrumb={<Link to="/manufacturing/work-orders">{t("nav.workOrders")}</Link>}
        title={o.number ?? t("status.Draft")}
        subtitle={<>{o.itemCode} · {o.itemName} · <Link to="/manufacturing/boms/$id" params={{ id: o.bomId }} className="mono">{o.bomName}</Link></>}
        status={<ObjectStatus tone={stateTone[o.state]}>{t(`wo.state.${o.state}`)}</ObjectStatus>}
        kpis={[
          { label: t("wo.made"), value: `${o.producedQty} / ${o.quantity} ${o.uom}` },
          { label: t("wo.plannedCost"), value: formatMoney(o.plannedCost) },
          { label: t("wo.operatingCost"), value: `${formatMoney(o.actualOperatingCost)} / ${formatMoney(o.plannedOperatingCost)}` },
          { label: t("wo.materialCost"), value: `${formatMoney(o.usedMaterialCost)} / ${formatMoney(o.plannedMaterialCost)}` },
        ]}
        actions={<>
          {o.state === "Draft" && submit && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
          <LifecycleActions doc={o} canWrite={o.status === "Draft" ? may.edit || may.create : may.create}
            open={(mode) => void navigate({ to: "/manufacturing/work-orders/new", search: { [mode]: o.id } })}
            deletePath={`/api/manufacturing/work-orders/${o.id}`}
            onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["work-orders"] }); void navigate({ to: "/manufacturing/work-orders" }); }} />
          {running && may.edit && stocked && <button onClick={() => setDialog("issue")}>{t("wo.issue")}</button>}
          {running && may.edit && stocked && <button onClick={() => setDialog("receive")}>{t("wo.receive")}</button>}
          {running && may.edit && !stocked && <button onClick={() => setDialog("production")}>{t("wo.recordProduction")}</button>}
          {running && may.edit && !stocked && <button className="secondary" onClick={() => setDialog("materials")}>{t("wo.materialsUsed")}</button>}
          {running && submit && <button className="secondary" onClick={() => act.mutate("stop")} disabled={act.isPending}>{t("wo.stop")}</button>}
          {o.state === "Stopped" && submit && <button className="secondary" onClick={() => act.mutate("resume")} disabled={act.isPending}>{t("wo.resume")}</button>}
          {(running || o.state === "Stopped") && submit && <button className="secondary" onClick={() => act.mutate("close")} disabled={act.isPending}>{t("wo.close")}</button>}
          <More>{o.state === "NotStarted" && submit && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.workOrder")}</button>}</More>
        </>}
        messages={<>
          {error && <MessageStrip tone="negative">{error.message}</MessageStrip>}
          {o.state === "Draft" && <MessageStrip tone="critical">{t("wo.draftHint")}</MessageStrip>}
          <AmendmentNotes doc={o} link={(to, number) => <Link to="/manufacturing/work-orders/$id" params={{ id: to }} className="mono">{number}</Link>} />
        </>}
        sections={[
          { id: "wip", title: t("wo.wip"), hidden: !stocked || (o.movements?.length ?? 0) === 0, content: (
            <>
              <Fields items={[
                { label: t("wo.issued"), value: formatMoney(o.issuedValue) },
                { label: t("wo.absorbed"), value: formatMoney(o.absorbedOperatingCost) },
                { label: t("wo.received"), value: formatMoney(o.receivedValue) },
                { label: t("wo.variance"), value: formatMoney(o.varianceValue) },
                { label: t("wo.wipBalance"), value: formatMoney(o.wipBalance) },
              ]} />
              <table className="table responsive">
                <thead><tr><th>{t("fields.type")}</th><th>{t("fields.number")}</th><th>{t("attendance.date")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
                <tbody>{o.movements?.map((m, i) => (
                  <tr key={i}>
                    <td data-label={t("fields.type")}>{t(`wo.movement.${m.kind}`)}</td>
                    <td data-label={t("fields.number")} className="mono">{m.stockEntryId ? <Link to="/stock/entries/$id" params={{ id: m.stockEntryId }}>{m.number}</Link> : m.number}</td>
                    <td data-label={t("attendance.date")}>{formatDate(m.date, me.calendar, am)}</td>
                    <td data-label={t("cash.amount")} className="num">{formatMoney(m.value)}</td>
                  </tr>
                ))}</tbody>
              </table>
            </>
          ) },
          { id: "cards", title: t("nav.jobCards"), hidden: o.jobCards.length === 0, content: (
            <JobCardTable cards={o.jobCards} onLog={can(me, "manufacturing.job-cards.log") ? setLogging : undefined} />
          ) },
          { id: "operations", title: t("mfg.operations"), hidden: o.operations.length === 0, content: (
            <table className="table responsive">
              <thead><tr><th className="num">#</th><th>{t("fields.name")}</th><th>{t("mfg.workstation")}</th><th className="num">{t("wo.plannedTime")}</th><th className="num">{t("wo.actualTime")}</th>
                <th className="num">{t("wo.plannedCost")}</th><th className="num">{t("wo.actualCost")}</th></tr></thead>
              <tbody>{o.operations.map((op) => (
                <tr key={op.sequence}><td className="num">{op.sequence}</td><td>{op.name}</td><td className="mono">{op.workstationCode} × {op.machines}</td>
                  <td className="num">{hours(op.plannedMinutes)}</td><td className="num">{hours(op.actualMinutes)}</td><td className="num">{formatMoney(op.plannedCost)}</td><td className="num">{formatMoney(op.actualCost)}</td></tr>
              ))}</tbody>
            </table>
          ) },
          { id: "materials", title: t("mfg.materials"), content: (
            <table className="table responsive">
              <thead><tr><th>{t("nav.items")}</th><th className="num">{t("wo.required")}</th><th className="num">{t("wo.used")}</th><th className="num">{t("inv.rate")}</th><th className="num">{t("wo.plannedCost")}</th><th className="num">{t("wo.actualCost")}</th></tr></thead>
              <tbody>{o.materials.map((m) => (
                <tr key={m.itemId}><td><span className="mono">{m.itemCode}</span> {m.itemName}</td><td className="num">{m.requiredQty} {m.uom}</td>
                  <td className={`num ${m.usedQty > m.requiredQty ? "neg" : ""}`}>{m.usedQty}</td><td className="num">{formatMoney(m.rate)}</td>
                  <td className="num">{formatMoney(m.plannedAmount)}</td><td className="num">{formatMoney(m.usedAmount)}</td></tr>
              ))}</tbody>
            </table>
          ) },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("wo.plannedStart"), value: formatDate(o.plannedStart, me.calendar, am) },
              { label: t("acc.remark"), value: o.remark },
            ]} />
          ) },
          ...historySection(t, me, id, "WorkOrder"),
        ]}
      />
    </>
  );
}

/** One job card: what it is for, its time logs (who, when, how many), and logging time or completing it. */
export function JobCardDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/manufacturing/job-cards/$id" });
  const [logging, setLogging] = useState(false);
  const card = useQuery({ queryKey: ["job-card", id], queryFn: () => api<JobCardDto>(`/api/manufacturing/job-cards/${id}`) });
  const complete = useMutation({
    mutationFn: () => post<JobCardDto>(`/api/manufacturing/job-cards/${id}/complete`),
    onSuccess: (c) => { queryClient.setQueryData(["job-card", id], c); for (const key of ["work-order", "job-cards"]) void queryClient.invalidateQueries({ queryKey: [key] }); },
  });
  if (card.isPending) return <PageLoading />;
  if (card.isError) return <MessageStrip tone="negative">{card.error.message}</MessageStrip>;
  const c = card.data;
  const am = i18n.language === "am";
  const open = c.status === "Open" || c.status === "InProgress";
  const time = (iso: string) => new Date(Date.parse(iso) + 3 * 3600_000).toISOString().slice(11, 16); // Addis Ababa
  const day = (iso: string) => formatDate(new Date(Date.parse(iso) + 3 * 3600_000).toISOString().slice(0, 10), me.calendar, am);

  return (
    <>
      <ObjectPage
        breadcrumb={<><Link to="/manufacturing/job-cards">{t("nav.jobCards")}</Link> / <Link to="/manufacturing/work-orders/$id" params={{ id: c.workOrderId }}>{c.workOrderName}</Link></>}
        title={c.name}
        subtitle={<>{c.sequence} · {c.operationName} · <span className="mono">{c.workstationCode} #{c.machine}</span></>}
        status={<ObjectStatus tone={cardTone[c.status]}>{t(`wo.card.${c.status}`)}</ObjectStatus>}
        kpis={[
          { label: t("stock.qty"), value: `${c.completedQty} / ${c.forQty}` },
          { label: t("wo.plannedTime"), value: hours(c.plannedMinutes) },
          { label: t("wo.actualTime"), value: hours(c.actualMinutes) },
        ]}
        actions={open && can(me, "manufacturing.job-cards.log") && <>
          <button onClick={() => setLogging(true)}>{t("wo.logTime")}</button>
          {c.status === "InProgress" && <button className="secondary" onClick={() => complete.mutate()} disabled={complete.isPending}>{t("wo.complete")}</button>}
        </>}
        messages={complete.isError && <MessageStrip tone="negative">{complete.error.message}</MessageStrip>}
        sections={[
          { id: "logs", title: t("wo.timeLogs"), content: c.timeLogs.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("wo.operator")}</th><th>{t("attendance.date")}</th><th>{t("wo.fromTime")}</th><th>{t("wo.toTime")}</th>
                <th className="num">{t("wo.actualTime")}</th><th className="num">{t("wo.completedShort")}</th></tr></thead>
              <tbody>{c.timeLogs.map((l, i) => (
                <tr key={i}>
                  <td data-label={t("wo.operator")}>{l.operator}</td>
                  <td data-label={t("attendance.date")}>{day(l.from)}</td>
                  <td data-label={t("wo.fromTime")} className="mono">{time(l.from)}</td>
                  <td data-label={t("wo.toTime")} className="mono">{time(l.to)}</td>
                  <td data-label={t("wo.actualTime")} className="num">{hours(l.minutes)}</td>
                  <td data-label={t("wo.completedShort")} className="num">{l.completedQty}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <p className="muted">{t("wo.noLogs")}</p> },
          ...historySection(t, me, id, "JobCard"),
        ]}
      />
      <LogTimeDialog card={logging ? c : null} onClose={() => setLogging(false)} />
    </>
  );
}
