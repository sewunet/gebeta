import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import { can, type DriverDto, type EmployeeDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { daysTone, fieldsOf, useDrivers } from "./shared";

/** Drivers and their licences; a driver whose licence has expired cannot be sent on a trip. */
export function DriverList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const [active, setActive] = useState("yes");
  const [editing, setEditing] = useState<DriverDto | "new" | null>(null);
  const drivers = useDrivers();
  const mayEmployees = can(me, "core.employees.read");
  // Only someone who may see employees gets to link a driver to one; the list loads when the dialog opens.
  const employees = useQuery({ queryKey: ["employees", company?.id], queryFn: () => api<EmployeeDto[]>(`/api/core/employees?companyId=${company!.id}`),
    enabled: !!company && mayEmployees && editing !== null });
  const rows = useMemo(() => (drivers.data ?? []).filter((d) => (!active || d.isActive === (active === "yes"))
    && (!search.trim() || [d.name, d.licenceNumber, d.phone].some((x) => x?.toLowerCase().includes(search.trim().toLowerCase())))), [drivers.data, search, active]);
  const save = useMutation({
    mutationFn: (driver: object) => (editing && editing !== "new"
      ? put<DriverDto>(`/api/fleet/drivers/${editing.id}`, driver)
      : post<DriverDto>("/api/fleet/drivers", { companyId: company!.id, driver })),
    onSuccess: () => { void queryClient.invalidateQueries({ queryKey: ["fleet-drivers"] }); void queryClient.invalidateQueries({ queryKey: ["fleet-due"] }); setEditing(null); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const d = editing && editing !== "new" ? editing : null;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    const employee = employees.data?.find((x) => x.id === f.employeeId);
    save.mutate({
      employeeId: f.employeeId ?? null, name: f.name ?? (employee ? employee.fullName : ""), phone: f.phone ?? null, licenceNumber: f.licenceNumber,
      licenceGrade: f.licenceGrade ?? null, licenceExpiresOn: f.licenceExpiresOn, isActive: f.isActive !== "false",
    });
  };
  const mayEdit = can(me, "fleet.drivers.edit");

  return (
    <>
      <ListReport
        title={t("nav.drivers")}
        filters={
          <FilterBar>
            <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} /></FilterField>
            <FilterField label={t("fields.status")}>
              <select value={active} onChange={(e) => setActive(e.target.value)}>
                <option value="">{t("ui.all")}</option><option value="yes">{t("fleet.activeDriver")}</option><option value="no">{t("fleet.inactiveDriver")}</option>
              </select>
            </FilterField>
          </FilterBar>
        }
        tableTitle={t("nav.drivers")}
        count={rows.length}
        toolbar={can(me, "fleet.drivers.create") && <button onClick={() => setEditing("new")}>{t("fleet.newDriver")}</button>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.name")}</th><th>{t("fleet.phone")}</th><th>{t("fleet.licence")}</th><th>{t("fleet.grade")}</th><th>{t("fleet.licenceExpires")}</th><th /></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} className={mayEdit ? "navigable" : undefined} onClick={() => mayEdit && setEditing(r)}>
                <td data-label={t("fields.name")} className="strong">{r.name}{!r.isActive && <span className="muted small"> · {t("fleet.inactiveDriver")}</span>}</td>
                <td data-label={t("fleet.phone")}>{r.phone ?? "—"}</td>
                <td data-label={t("fleet.licence")} className="mono">{r.licenceNumber}</td>
                <td data-label={t("fleet.grade")}>{r.licenceGrade ?? "—"}</td>
                <td data-label={t("fleet.licenceExpires")}>{formatDate(r.licenceExpiresOn, me.calendar, am)}</td>
                <td><ObjectStatus tone={daysTone(r.daysLeft)}>{r.daysLeft < 0 ? t("fleet.expired") : t("fleet.daysLeft", { count: r.daysLeft })}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{drivers.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>
      <Dialog open={editing !== null} title={d ? d.name : t("fleet.newDriver")} onClose={() => setEditing(null)} footer={<>
        {save.isError && <span className="error">{save.error.message}</span>}
        <button type="submit" form="driver-form" disabled={save.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button>
      </>}>
        <form id="driver-form" onSubmit={onSubmit} className="form-columns" key={d?.id ?? String(editing)}>
          {mayEmployees && <label>{t("fleet.employee")}
            <select name="employeeId" defaultValue={d?.employeeId ?? ""}>
              <option value="">{t("fleet.notEmployee")}</option>{employees.data?.map((x) => <option key={x.id} value={x.id}>{x.fullName}</option>)}
            </select>
          </label>}
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required defaultValue={d?.name} /></label>
          <label>{t("fleet.phone")}<input name="phone" type="tel" defaultValue={d?.phone ?? ""} /></label>
          <label>{t("fleet.licence")}<span className="required" aria-hidden>*</span><input name="licenceNumber" required defaultValue={d?.licenceNumber} /></label>
          <label>{t("fleet.grade")}<input name="licenceGrade" defaultValue={d?.licenceGrade ?? ""} placeholder={t("fleet.gradeHint")} /></label>
          <label>{t("fleet.licenceExpires")}<span className="required" aria-hidden>*</span><DateField name="licenceExpiresOn" required defaultValue={d?.licenceExpiresOn} /></label>
          {d && <label>{t("fields.status")}
            <select name="isActive" defaultValue={String(d.isActive)}><option value="true">{t("fleet.activeDriver")}</option><option value="false">{t("fleet.inactiveDriver")}</option></select>
          </label>}
        </form>
      </Dialog>
    </>
  );
}
