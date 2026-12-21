import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useItems, useWarehouses } from "../../lib/queries";
import { can, rightsOn, type EmployeeDto, type MaintenanceDepartmentDto, type MaintenanceRequestDto, type WorkstationDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, type Tone } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

const priorityTone: Record<MaintenanceRequestDto["priority"], Tone> = { Low: "neutral", Normal: "information", High: "critical", Urgent: "negative" };
const statusTone: Record<MaintenanceRequestDto["status"], Tone> = { Open: "critical", InProgress: "information", Completed: "positive", Cancelled: "neutral" };
/** The factory's clock: Addis Ababa (UTC+3), as a value for a datetime-local input. */
const addisNow = () => new Date(Date.now() + 3 * 3600_000).toISOString().slice(0, 16);
const addisTime = (iso: string) => new Date(new Date(iso).getTime() + 3 * 3600_000).toISOString().slice(0, 16).replace("T", " ");

function useDepartments() {
  const { company } = useSession();
  return useQuery({ queryKey: ["maintenance-departments", company?.id], queryFn: () => api<MaintenanceDepartmentDto[]>(`/api/manufacturing/maintenance-departments?companyId=${company!.id}`), enabled: !!company });
}

/** Maintenance requests: the open ones first (most urgent on top), or all in a period; raise a request; keep the departments. */
export function MaintenanceList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [openOnly, setOpenOnly] = useState(true);
  const [from, setFrom] = useState(`${todayIso().slice(0, 4)}-01-01`);
  const [to, setTo] = useState(todayIso());
  const [dialog, setDialog] = useState<"new" | "departments" | null>(null);
  const departments = useDepartments();
  const stations = useQuery({ queryKey: ["workstations", company?.id], queryFn: () => api<WorkstationDto[]>(`/api/manufacturing/workstations?companyId=${company!.id}`),
    enabled: !!company && can(me, "manufacturing.workstations.read") });
  const list = useQuery({
    queryKey: ["maintenance", company?.id, openOnly, from, to],
    queryFn: () => api<MaintenanceRequestDto[]>(`/api/manufacturing/maintenance?companyId=${company!.id}${openOnly ? "&openOnly=true" : `&from=${from}&to=${to}`}`),
    enabled: !!company,
  });
  const create = useMutation({
    mutationFn: (body: object) => post<MaintenanceRequestDto>("/api/manufacturing/maintenance", body),
    onSuccess: (r) => { void queryClient.invalidateQueries({ queryKey: ["maintenance"] }); void navigate({ to: "/manufacturing/maintenance/$id", params: { id: r.id } }); },
  });
  const addDepartment = useMutation({
    mutationFn: (body: object) => post<MaintenanceDepartmentDto>("/api/manufacturing/maintenance-departments", body),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["maintenance-departments"] }),
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, requestDate: f.get("requestDate"), type: f.get("type"), priority: f.get("priority"), workstationId: f.get("workstationId") || null,
      equipment: f.get("equipment") || null, departmentId: f.get("departmentId") || null, description: f.get("description"),
      downFrom: f.get("stopped") === "on" ? `${String(f.get("downFrom"))}:00+03:00` : null,
    });
  };

  return (
    <ListReport title={t("nav.maintenance")} tableTitle={openOnly ? t("repair.open") : t("repair.all")} count={list.data?.length}
      filters={<FilterBar>
        <FilterField label={t("repair.show")}>
          <select value={openOnly ? "open" : "all"} onChange={(e) => setOpenOnly(e.target.value === "open")}>
            <option value="open">{t("repair.open")}</option><option value="all">{t("repair.all")}</option>
          </select>
        </FilterField>
        {!openOnly && <FilterField label={t("wo.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>}
        {!openOnly && <FilterField label={t("wo.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>}
      </FilterBar>}
      toolbar={<>
        {can(me, "manufacturing.maintenance.request") && <button onClick={() => setDialog("new")}>{t("repair.raise")}</button>}
        {(can(me, "manufacturing.maintenance.edit") || can(me, "manufacturing.maintenance.create")) && <button className="secondary" onClick={() => setDialog("departments")}>{t("repair.departments")}</button>}
      </>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("repair.equipment")}</th><th>{t("fields.type")}</th><th>{t("repair.priority")}</th><th>{t("attendance.date")}</th>
            <th className="num">{t("repair.downtime")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.data.map((r) => (
            <tr key={r.id} className="navigable" onClick={() => void navigate({ to: "/manufacturing/maintenance/$id", params: { id: r.id } })}>
              <td data-label={t("fields.number")} className="mono strong-link"><Link to="/manufacturing/maintenance/$id" params={{ id: r.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{r.number}</Link></td>
              <td data-label={t("repair.equipment")}>{r.equipment}{r.departmentName && <span className="muted"> · {r.departmentName}</span>}</td>
              <td data-label={t("fields.type")}>{t(`repair.type.${r.type}`)}</td>
              <td data-label={t("repair.priority")}><ObjectStatus tone={priorityTone[r.priority]}>{t(`repair.priorityKind.${r.priority}`)}</ObjectStatus></td>
              <td data-label={t("attendance.date")}>{formatDate(r.requestDate, me.calendar, am)}</td>
              <td data-label={t("repair.downtime")} className="num">{r.downtimeHours != null ? `${r.downtimeHours} h` : r.downFrom && r.status !== "Completed" ? t("repair.stillDown") : "—"}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={statusTone[r.status]}>{t(`repair.status.${r.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("repair.none")}</div>}

      <Dialog open={dialog === "new"} title={t("repair.raise")} onClose={() => setDialog(null)}
        footer={<><button type="submit" form="mr-form" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <form id="mr-form" className="dialog-form" onSubmit={onCreate}>
          <label>{t("fields.type")}
            <select name="type" defaultValue="Breakdown">{(["Breakdown", "Preventive", "Overhaul", "Improvement"] as const).map((k) => <option key={k} value={k}>{t(`repair.type.${k}`)}</option>)}</select>
          </label>
          <label>{t("repair.priority")}
            <select name="priority" defaultValue="High">{(["Low", "Normal", "High", "Urgent"] as const).map((k) => <option key={k} value={k}>{t(`repair.priorityKind.${k}`)}</option>)}</select>
          </label>
          {stations.data && <label>{t("mfg.workstation")}
            <select name="workstationId" defaultValue=""><option value="">—</option>{stations.data.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select>
          </label>}
          <label>{t("repair.equipment")}<input name="equipment" maxLength={140} placeholder={t("repair.equipmentHint")} /></label>
          <label>{t("repair.department")}
            <select name="departmentId" defaultValue=""><option value="">—</option>{departments.data?.filter((d) => d.isActive).map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}</select>
          </label>
          <label>{t("repair.description")}<span className="required" aria-hidden>*</span><textarea name="description" required maxLength={2000} rows={3} /></label>
          <label>{t("attendance.date")}<DateField name="requestDate" required defaultValue={todayIso()} /></label>
          <label className="check"><input type="checkbox" name="stopped" /> {t("repair.machineStopped")}</label>
          <label>{t("repair.downFrom")}<input name="downFrom" type="datetime-local" defaultValue={addisNow()} /></label>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={dialog === "departments"} title={t("repair.departments")} onClose={() => setDialog(null)}>
        <ul className="plain-list">{departments.data?.map((d) => <DepartmentRow key={d.id} department={d} mayEdit={can(me, "manufacturing.maintenance.edit")} />)}</ul>
        {can(me, "manufacturing.maintenance.create") && <form className="inline-form" onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          addDepartment.mutate({ companyId: company.id, code: f.get("code"), name: f.get("name") }, { onSuccess: () => (e.target as HTMLFormElement).reset() });
        }}>
          <input name="code" required maxLength={20} placeholder={t("acc.code")} aria-label={t("acc.code")} />
          <input name="name" required maxLength={140} placeholder={t("repair.departmentNameHint")} aria-label={t("fields.name")} />
          <button type="submit" disabled={addDepartment.isPending}>{t("ui.add")}</button>
        </form>}
        {addDepartment.isError && <MessageStrip tone="negative">{addDepartment.error.message}</MessageStrip>}
      </Dialog>
    </ListReport>
  );
}

/** One request: the work, technicians' hours, spare parts (from stock), downtime, and complete or cancel. */
export function MaintenanceDetail() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/manufacturing/maintenance/$id" });
  const [dialog, setDialog] = useState<"labour" | "parts" | "complete" | null>(null);
  const items = useItems();
  const warehouses = useWarehouses();
  const employees = useQuery({ queryKey: ["employees", company?.id], queryFn: () => api<EmployeeDto[]>(`/api/core/employees?companyId=${company!.id}`),
    enabled: !!company && dialog === "labour" });
  const request = useQuery({ queryKey: ["maintenance-one", id], queryFn: () => api<MaintenanceRequestDto>(`/api/manufacturing/maintenance/${id}`) });
  const done = (r: MaintenanceRequestDto) => { queryClient.setQueryData(["maintenance-one", id], r); void queryClient.invalidateQueries({ queryKey: ["maintenance"] }); setDialog(null); };
  const act = useMutation({ mutationFn: ({ path, body }: { path: string; body?: object }) => post<MaintenanceRequestDto>(`/api/manufacturing/maintenance/${id}/${path}`, body), onSuccess: done });
  if (request.isPending) return <p className="muted">{t("common.loading")}</p>;
  if (request.isError) return <MessageStrip tone="negative">{request.error.message}</MessageStrip>;
  const r = request.data;
  const am = i18n.language === "am";
  const may = rightsOn(me, "manufacturing.maintenance");
  const live = r.status === "Open" || r.status === "InProgress";
  const footer = (form: string) => <><button type="submit" form={form} disabled={act.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>;

  return (
    <>
      <Dialog open={dialog === "labour"} title={t("repair.logHours")} onClose={() => setDialog(null)} footer={footer("labour-form")}>
        <form id="labour-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          act.mutate({ path: "labour", body: { employeeId: f.get("employeeId"), date: f.get("date"), hours: Number(f.get("hours")), note: f.get("note") || null } });
        }}>
          <label>{t("repair.technician")}<SearchSelect name="employeeId" required defaultValue=""><option value="" disabled>—</option>
            {employees.data?.map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect></label>
          <label>{t("attendance.date")}<DateField name="date" required defaultValue={todayIso()} /></label>
          <label>{t("repair.hours")}<input name="hours" type="number" min={0.25} max={24} step={0.25} required /></label>
          <label>{t("acc.remark")}<input name="note" maxLength={300} /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <Dialog open={dialog === "parts"} title={t("repair.useParts")} onClose={() => setDialog(null)} footer={footer("parts-form")}>
        <form id="parts-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          act.mutate({ path: "parts", body: { date: f.get("date"), warehouseId: f.get("warehouseId") || null, parts: [{ itemId: f.get("itemId"), qty: Number(f.get("qty")) }] } });
        }}>
          <label>{t("repair.part")}<SearchSelect name="itemId" required defaultValue=""><option value="" disabled>—</option>
            {items.data?.filter((i) => i.isActive).map((i) => <option key={i.id} value={i.id}>{i.code} · {i.name} ({i.uom})</option>)}</SearchSelect></label>
          <label>{t("stock.qty")}<input name="qty" type="number" min={0.001} step="any" required /></label>
          {r.stockTracked && <label>{t("wo.fromWarehouse")}<select name="warehouseId" required defaultValue=""><option value="" disabled>—</option>
            {warehouses.data?.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select></label>}
          <label>{t("attendance.date")}<DateField name="date" required defaultValue={todayIso()} /></label>
          <p className="muted small">{r.stockTracked ? t("repair.partsHint") : t("repair.partsNoStock")}</p>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <Dialog open={dialog === "complete"} title={t("wo.complete")} onClose={() => setDialog(null)} footer={footer("complete-form")}>
        <form id="complete-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          act.mutate({ path: "complete", body: { downTo: r.downFrom ? `${String(f.get("downTo"))}:00+03:00` : null, note: f.get("note") || null } });
        }}>
          {r.downFrom && <label>{t("repair.runningAgain")}<input name="downTo" type="datetime-local" required defaultValue={addisNow()} /></label>}
          <label>{t("repair.completionNote")}<textarea name="note" rows={3} maxLength={2000} /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <ObjectPage
        breadcrumb={<Link to="/manufacturing/maintenance">{t("nav.maintenance")}</Link>}
        title={r.number}
        subtitle={<>{r.equipment}{r.departmentName && <> · {r.departmentName}</>}</>}
        status={<><ObjectStatus tone={statusTone[r.status]}>{t(`repair.status.${r.status}`)}</ObjectStatus> <ObjectStatus tone={priorityTone[r.priority]}>{t(`repair.priorityKind.${r.priority}`)}</ObjectStatus></>}
        kpis={[
          { label: t("repair.downtime"), value: r.downtimeHours != null ? `${r.downtimeHours} h` : r.downFrom ? t("repair.stillDown") : "—", tone: r.downFrom && r.downtimeHours == null ? "negative" : undefined },
          { label: t("repair.labourHours"), value: `${r.labourHours} h` },
          { label: t("repair.partsValue"), value: formatMoney(r.partsValue) },
        ]}
        actions={live && (may.edit || may.cancel) && <>
        {may.edit && <><button onClick={() => setDialog("labour")}>{t("repair.logHours")}</button>
          <button className="secondary" onClick={() => setDialog("parts")}>{t("repair.useParts")}</button>
          <button className="secondary" onClick={() => setDialog("complete")}>{t("wo.complete")}</button></>}
        <More>{may.cancel && r.status === "Open" && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate({ path: "cancel" })} disabled={act.isPending}>{t("cancelDoc.request")}</button>}</More>
        </>}
        messages={act.isError && !dialog && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        sections={[
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("fields.type"), value: t(`repair.type.${r.type}`) },
              { label: t("repair.description"), value: r.description },
              { label: t("attendance.date"), value: formatDate(r.requestDate, me.calendar, am) },
              { label: t("repair.requestedBy"), value: r.requestedBy },
              { label: t("repair.downFrom"), value: r.downFrom ? addisTime(r.downFrom) : null, hidden: !r.downFrom },
              { label: t("repair.runningAgain"), value: r.downTo ? addisTime(r.downTo) : null, hidden: !r.downTo },
              { label: t("repair.completionNote"), value: r.completionNote, hidden: !r.completionNote },
            ]} />
          ) },
          { id: "labour", title: t("repair.technicians"), hidden: r.labour.length === 0, content: (
            <table className="table responsive">
              <thead><tr><th>{t("repair.technician")}</th><th>{t("attendance.date")}</th><th className="num">{t("repair.hours")}</th><th>{t("acc.remark")}</th></tr></thead>
              <tbody>{r.labour.map((l, i) => (
                <tr key={i}><td>{l.employeeName}</td><td>{formatDate(l.date, me.calendar, am)}</td><td className="num">{l.hours}</td><td>{l.note}</td></tr>
              ))}</tbody>
            </table>
          ) },
          { id: "parts", title: t("repair.parts"), hidden: r.parts.length === 0, content: (
            <table className="table responsive">
              <thead><tr><th>{t("repair.part")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("cash.amount")}</th><th>{t("repair.stockEntry")}</th></tr></thead>
              <tbody>{r.parts.map((p, i) => (
                <tr key={i}><td><span className="mono">{p.itemCode}</span> {p.itemName}</td><td className="num">{p.qty} {p.uom}</td><td className="num">{formatMoney(p.value)}</td>
                  <td className="mono">{p.stockEntryId ? <Link to="/stock/entries/$id" params={{ id: p.stockEntryId }}>{p.stockEntryNumber}</Link> : "—"}</td></tr>
              ))}</tbody>
            </table>
          ) },
          ...historySection(t, me, id, "MaintenanceRequest"),
        ]}
      />
    </>
  );
}


/** A department in the list: renamed, or made inactive (it then no longer appears on new requests). */
function DepartmentRow({ department: d, mayEdit }: { department: MaintenanceDepartmentDto; mayEdit: boolean }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const save = useMutation({
    mutationFn: (body: object) => put<MaintenanceDepartmentDto>(`/api/manufacturing/maintenance-departments/${d.id}`, body),
    onSuccess: () => { setEditing(false); void queryClient.invalidateQueries({ queryKey: ["maintenance-departments"] }); },
  });
  if (!editing) {
    return (
      <li className="row-between">
        <span><span className="mono">{d.code}</span> · {d.name}{!d.isActive && <span className="muted"> ({t("mfg.inactive")})</span>}</span>
        {mayEdit && <button type="button" className="secondary" onClick={() => setEditing(true)}>{t("ui.edit")}</button>}
      </li>
    );
  }

  return (
    <li>
      <form className="inline-form" onSubmit={(e) => {
        e.preventDefault();
        const f = new FormData(e.currentTarget);
        save.mutate({ code: f.get("code"), name: f.get("name"), isActive: f.get("isActive") === "on" });
      }}>
        <input name="code" required maxLength={20} defaultValue={d.code} aria-label={t("acc.code")} />
        <input name="name" required maxLength={140} defaultValue={d.name} aria-label={t("fields.name")} />
        <label className="check"><input type="checkbox" name="isActive" defaultChecked={d.isActive} /> {t("recurring.active")}</label>
        <button type="submit" disabled={save.isPending}>{t("common.save")}</button>
        <button type="button" className="secondary" onClick={() => setEditing(false)}>{t("common.cancel")}</button>
      </form>
      {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
    </li>
  );
}
