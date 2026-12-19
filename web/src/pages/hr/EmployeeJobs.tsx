import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { can, type EmployeeJobDto } from "../../lib/types";
import { Dialog, MessageStrip } from "../../ui/fiori";
import { BranchOptions } from "./BranchOffices";
import { DateField } from "../../app/DateField";

/** An employee's job: designation, department and location from each date, the change that made it; and recording it on hiring or putting it right. */
export function EmployeeJobs({ employeeId, joined }: { employeeId: string; joined: string }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [adding, setAdding] = useState(false);
  const history = useQuery({ queryKey: ["jobs", employeeId], queryFn: () => api<EmployeeJobDto[]>(`/api/hr/employees/${employeeId}/jobs`) });
  const record = useMutation({
    mutationFn: (body: object) => post<EmployeeJobDto>(`/api/hr/employees/${employeeId}/jobs`, body),
    onSuccess: () => { setAdding(false); void queryClient.invalidateQueries({ queryKey: ["jobs", employeeId] }); },
  });
  const rows = history.data ?? [];
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    record.mutate({ fromDate: f.get("fromDate"), designation: f.get("designation"), department: f.get("department"), location: f.get("location") || null,
      reason: rows.length ? "Correction" : "Hire", remark: f.get("remark") || null });
  };
  return (
    <>
      {can(me, "hr.jobs.create") && (
        <div className="table-toolbar"><span /><button className="secondary" onClick={() => { record.reset(); setAdding(true); }}>{t(rows.length ? "jobs.correct" : "jobs.record")}</button></div>
      )}
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("structures.from")}</th><th>{t("jobs.designation")}</th><th>{t("jobs.department")}</th><th>{t("jobs.location")}</th><th>{t("jobs.reason")}</th></tr></thead>
          <tbody>{rows.map((j, i) => (
            <tr key={j.id} className={i > 0 ? "muted" : ""}>
              <td data-label={t("structures.from")}>{formatDate(j.fromDate, me.calendar, i18n.language === "am")}</td>
              <td data-label={t("jobs.designation")}>{j.designation}</td>
              <td data-label={t("jobs.department")}>{j.department}</td>
              <td data-label={t("jobs.location")}>{j.location ?? "—"}</td>
              <td data-label={t("jobs.reason")}>{t(`jobs.reasons.${j.reason}`)}{j.sourceNumber && <span className="mono muted small"> · {j.sourceNumber}</span>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{history.isPending ? t("common.loading") : t("jobs.none")}</div>}
      <Dialog open={adding} title={t(rows.length ? "jobs.correct" : "jobs.record")} onClose={() => setAdding(false)}
        footer={<><button type="submit" form="job-form" disabled={record.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setAdding(false)}>{t("common.cancel")}</button></>}>
        <form id="job-form" className="dialog-form" onSubmit={onSubmit}>
          <p className="muted small">{t(rows.length ? "jobs.correctHint" : "jobs.recordHint")}</p>
          <label>{t("structures.from")}<span className="required" aria-hidden>*</span><DateField name="fromDate" min={joined} defaultValue={rows[0]?.fromDate ?? joined ?? todayIso()} required /></label>
          <label>{t("jobs.designation")}<span className="required" aria-hidden>*</span><input name="designation" maxLength={140} required defaultValue={rows[0]?.designation} /></label>
          <label>{t("jobs.department")}<span className="required" aria-hidden>*</span><input name="department" maxLength={140} required defaultValue={rows[0]?.department} /></label>
          <label>{t("jobs.location")}<input list="branch-offices" name="location" maxLength={140} defaultValue={rows[0]?.location ?? ""} /><BranchOptions /></label>
          <label>{t("guarantees.remark")}<input name="remark" maxLength={500} /></label>
          {record.isError && <MessageStrip tone="negative">{record.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
