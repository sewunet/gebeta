import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { rightsOn, type MaintenanceDepartmentDto, type MaintenancePlanDto, type MaintenanceRequestDto, type WorkstationDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";

/** Preventive maintenance: plans by days or running hours (from job cards), the due ones first; raise their requests in one click. */
export function MaintenancePlans() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<MaintenancePlanDto | "new" | null>(null);
  const plans = useQuery({ queryKey: ["maintenance-plans", company?.id], queryFn: () => api<MaintenancePlanDto[]>(`/api/manufacturing/maintenance-plans?companyId=${company!.id}`), enabled: !!company });
  const stations = useQuery({ queryKey: ["workstations", company?.id], queryFn: () => api<WorkstationDto[]>(`/api/manufacturing/workstations?companyId=${company!.id}`), enabled: !!company && !!editing });
  const departments = useQuery({ queryKey: ["maintenance-departments", company?.id], queryFn: () => api<MaintenanceDepartmentDto[]>(`/api/manufacturing/maintenance-departments?companyId=${company!.id}`),
    enabled: !!company && !!editing });
  const refresh = () => { void queryClient.invalidateQueries({ queryKey: ["maintenance-plans"] }); void queryClient.invalidateQueries({ queryKey: ["maintenance"] }); };
  const raise = useMutation({
    mutationFn: (planId?: string) => post<MaintenanceRequestDto[]>(`/api/manufacturing/maintenance-plans/raise?companyId=${company!.id}${planId ? `&planId=${planId}` : ""}`),
    onSuccess: refresh,
  });
  const save = useMutation({
    mutationFn: (body: object) => (editing && editing !== "new" ? put<MaintenancePlanDto>(`/api/manufacturing/maintenance-plans/${editing.id}`, body)
      : post<MaintenancePlanDto>("/api/manufacturing/maintenance-plans", body)),
    onSuccess: () => { setEditing(null); refresh(); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const may = rightsOn(me, "manufacturing.maintenance");
  const due = (plans.data ?? []).filter((p) => p.due);
  const current = editing && editing !== "new" ? editing : null;
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const num = (k: string) => (f.get(k) ? Number(f.get(k)) : null);
    save.mutate({ companyId: company.id, name: f.get("name"), workstationId: f.get("workstationId") || null, equipment: f.get("equipment") || null,
      departmentId: f.get("departmentId") || null, type: f.get("type"), priority: f.get("priority"), work: f.get("work"), everyDays: num("everyDays"),
      everyRunningHours: num("everyRunningHours"), startDate: f.get("startDate"), isActive: current ? f.get("isActive") === "on" : true });
  };

  return (
    <ListReport title={t("nav.maintenancePlans")} tableTitle={t("nav.maintenancePlans")} count={plans.data?.length}
      toolbar={(may.edit || may.create) && <>
        {may.edit && <button onClick={() => raise.mutate(undefined)} disabled={raise.isPending || due.length === 0}>{t("mp.raiseDue", { count: due.length })}</button>}
        {may.create && <button className="secondary" onClick={() => setEditing("new")}>{t("mp.new")}</button>}
      </>}
      messages={<>
        {raise.isError && <MessageStrip tone="negative">{raise.error.message}</MessageStrip>}
        {raise.data && raise.data.length > 0 && (
          <MessageStrip tone="positive" onClose={() => raise.reset()}>{t("mp.raised")}{" "}
            {raise.data.map((r, i) => <span key={r.id}>{i > 0 && ", "}<Link to="/manufacturing/maintenance/$id" params={{ id: r.id }}>{r.number}</Link></span>)}</MessageStrip>
        )}
      </>}>
      {plans.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.name")}</th><th>{t("repair.equipment")}</th><th>{t("mp.every")}</th><th>{t("mp.progress")}</th><th>{t("mp.next")}</th><th>{t("fields.status")}</th><th /></tr></thead>
          <tbody>{plans.data.map((p) => (
            <tr key={p.id} className={may.edit ? "navigable" : undefined} onClick={() => may.edit && setEditing(p)}>
              <td data-label={t("fields.name")} className="strong-link">{p.name}<span className="muted small"> · {t(`repair.type.${p.type}`)}</span></td>
              <td data-label={t("repair.equipment")}>{p.equipment}{p.departmentName && <span className="muted"> · {p.departmentName}</span>}</td>
              <td data-label={t("mp.every")}>{[p.everyDays && t("mp.days", { count: p.everyDays }), p.everyRunningHours && t("mp.hours", { count: p.everyRunningHours })].filter(Boolean).join(" / ")}</td>
              <td data-label={t("mp.progress")}>
                <span className="progress" aria-label={`${Math.round(p.progress * 100)}%`}><span style={{ width: `${Math.min(100, p.progress * 100)}%` }} className={p.progress >= 1 ? "over" : ""} /></span>
                {p.everyRunningHours ? <span className="muted small"> {t("mp.ran", { hours: p.runningHoursSince })}</span> : null}
              </td>
              <td data-label={t("mp.next")}>{p.nextDate ? formatDate(p.nextDate, me.calendar, am) : "—"}</td>
              <td data-label={t("fields.status")}>
                {!p.isActive ? <ObjectStatus tone="neutral">{t("recurring.paused")}</ObjectStatus>
                  : p.openRequestId ? <Link to="/manufacturing/maintenance/$id" params={{ id: p.openRequestId }} onClick={(e) => e.stopPropagation()}>{p.openRequestNumber}</Link>
                  : p.due ? <ObjectStatus tone="negative">{t("mp.due")}</ObjectStatus> : <ObjectStatus tone="positive">{t("mp.ok")}</ObjectStatus>}
              </td>
              <td>{may.edit && p.isActive && !p.openRequestId &&
                <button className="secondary" onClick={(e) => { e.stopPropagation(); raise.mutate(p.id); }} disabled={raise.isPending}>{t("mp.raiseNow")}</button>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{plans.isPending ? t("common.loading") : t("mp.none")}</div>}

      <Dialog open={!!editing} title={current?.name ?? t("mp.new")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="plan-form" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        <form id="plan-form" className="dialog-form" onSubmit={onSave} key={current?.id ?? "new"}>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} defaultValue={current?.name ?? ""} placeholder={t("mp.nameHint")} /></label>
          <label>{t("mfg.workstation")}
            <select name="workstationId" defaultValue={current?.workstationId ?? ""}><option value="">—</option>{stations.data?.map((w) => <option key={w.id} value={w.id}>{w.code} · {w.name}</option>)}</select>
          </label>
          <label>{t("repair.equipment")}<input name="equipment" maxLength={140} defaultValue={current?.workstationId ? "" : current?.equipment ?? ""} placeholder={t("repair.equipmentHint")} /></label>
          <label>{t("repair.department")}
            <select name="departmentId" defaultValue={current?.departmentId ?? ""}><option value="">—</option>{departments.data?.filter((d) => d.isActive).map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}</select>
          </label>
          <label>{t("fields.type")}
            <select name="type" defaultValue={current?.type ?? "Preventive"}>{(["Preventive", "Overhaul", "Improvement"] as const).map((k) => <option key={k} value={k}>{t(`repair.type.${k}`)}</option>)}</select>
          </label>
          <label>{t("repair.priority")}
            <select name="priority" defaultValue={current?.priority ?? "Normal"}>{(["Low", "Normal", "High", "Urgent"] as const).map((k) => <option key={k} value={k}>{t(`repair.priorityKind.${k}`)}</option>)}</select>
          </label>
          <label>{t("mp.work")}<span className="required" aria-hidden>*</span><textarea name="work" required rows={3} maxLength={2000} defaultValue={current?.work ?? ""} /></label>
          <label>{t("mp.everyDays")}<input name="everyDays" type="number" min={1} max={3650} defaultValue={current?.everyDays ?? ""} /></label>
          <label>{t("mp.everyHours")}<input name="everyRunningHours" type="number" min={1} step="any" defaultValue={current?.everyRunningHours ?? ""} /></label>
          <p className="muted small">{t("mp.intervalHint")}</p>
          <label>{t("mp.start")}<DateField name="startDate" required defaultValue={current?.startDate ?? todayIso()} /></label>
          {current && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current.isActive} /> {t("recurring.active")}</label>}
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}
