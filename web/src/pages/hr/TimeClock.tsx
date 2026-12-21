import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { ethiopianMonthOf, formatDate, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type AttendanceDaysDto, type AttendancePolicyDto, type PunchImportDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

const TONE: Record<string, Tone> = { Present: "positive", Late: "critical", HalfDay: "critical", MissingPunch: "negative", Absent: "negative", OnLeave: "information",
  RestDay: "neutral", Holiday: "neutral" };
const time = (iso?: string | null) => (iso ? iso.slice(11, 16) : "—");

/** Punches from fingerprint devices and by hand, read into days against the company's working time; absences recorded for payroll. */
export function TimeClock() {
  const { t, i18n } = useTranslation();
  const { me, company, modules } = useSession();
  const navigate = useNavigate();
  const toOvertime = can(me, "payroll.overtime.create") && modules.some((m) => m.id === "payroll");
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const am = i18n.language === "am";
  const month = ethiopianMonthOf(todayIso());
  const [from, setFrom] = useState(month.from);
  const [to, setTo] = useState(todayIso());
  const [dialog, setDialog] = useState<"import" | "punch" | "policy" | "process" | null>(null);
  const [person, setPerson] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [imported, setImported] = useState<PunchImportDto | null>(null);
  const [onlyIssues, setOnlyIssues] = useState(false);
  const may = rightsOn(me, "hr.attendance");
  const days = useQuery({ queryKey: ["attendance-days", company?.id, from, to], queryFn: () => api<AttendanceDaysDto>(`/api/hr/attendance-days?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!from && !!to });
  const detail = useQuery({ queryKey: ["attendance-days", company?.id, from, to, person],
    queryFn: () => api<AttendanceDaysDto>(`/api/hr/attendance-days?companyId=${company!.id}&from=${from}&to=${to}&employeeId=${person}`), enabled: !!company && !!person });
  const policy = useQuery({ queryKey: ["attendance-policy", company?.id], queryFn: () => api<AttendancePolicyDto>(`/api/hr/attendance-policy?companyId=${company!.id}`), enabled: !!company });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["attendance-days"] });
  const importLog = useMutation({ mutationFn: (body: object) => post<PunchImportDto>("/api/hr/checkins/import", body),
    onSuccess: (r) => { setImported(r); refresh(); } });
  const punch = useMutation({ mutationFn: (body: object) => post<number>("/api/hr/checkins", body),
    onSuccess: (n) => { setDialog(null); setNotice(t("clock.punched", { count: n })); refresh(); } });
  const removePunch = useMutation({ mutationFn: (id: string) => api(`/api/hr/checkins/${id}`, { method: "DELETE" }), onSuccess: refresh });
  const savePolicy = useMutation({ mutationFn: (body: object) => put<AttendancePolicyDto>("/api/hr/attendance-policy", body),
    onSuccess: () => { setDialog(null); void queryClient.invalidateQueries({ queryKey: ["attendance-policy"] }); refresh(); } });
  const process = useMutation({ mutationFn: () => post<{ absences: number; halfDays: number; alreadyRecorded: number; missingPunches: number; to: string }>("/api/hr/attendance-days/process",
    { companyId: company!.id, from, to }),
    onSuccess: (r) => { setDialog(null); setNotice(t("clock.processed", { absences: r.absences, halfDays: r.halfDays, kept: r.alreadyRecorded, missing: r.missingPunches })); } });
  const rows = useMemo(() => (days.data?.summary ?? []).filter((s) => !onlyIssues || s.absences + s.missingPunches + s.halfDays + s.daysLate > 0), [days.data, onlyIssues]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const who = days.data?.summary.find((s) => s.employeeId === person);

  const onImport = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const file = f.get("file") as File | null;
    const text = file && file.size ? await file.text() : String(f.get("text") ?? "");
    importLog.mutate({ companyId: company.id, text, device: f.get("device") || null });
  };
  const onPunch = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    punch.mutate({ companyId: company.id, employeeIds: f.getAll("employeeIds"), time: f.get("time"), direction: f.get("direction"), reason: f.get("reason") });
  };
  const onPolicy = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    savePolicy.mutate({ companyId: company.id, startTime: f.get("startTime"), graceMinutes: Number(f.get("graceMinutes")), weekdayHours: Number(f.get("weekdayHours")),
      saturdayHours: Number(f.get("saturdayHours")), breakMinutes: Number(f.get("breakMinutes")) });
  };
  const footer = (form: string, busy: boolean, label: string) => <><button type="submit" form={form} disabled={busy}>{label}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>;

  return (
    <>
      <ListReport title={t("nav.timeClock")}
        filters={<FilterBar>
          <FilterField label={t("leave.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("leave.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          <FilterField label={t("clock.show")}><label className="check"><input type="checkbox" checked={onlyIssues} onChange={(e) => setOnlyIssues(e.target.checked)} /> {t("clock.onlyIssues")}</label></FilterField>
        </FilterBar>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {days.isError && <MessageStrip tone="negative">{days.error.message}</MessageStrip>}
          {policy.data && <p className="muted small">{t("clock.policyLine", { start: policy.data.startTime.slice(0, 5), grace: policy.data.graceMinutes, weekday: policy.data.weekdayHours,
            saturday: policy.data.saturdayHours, week: policy.data.weeklyHours, lunch: policy.data.breakMinutes })}</p>}
        </>}
        tableTitle={t("clock.summary")} count={rows.length}
        toolbar={(may.create || may.edit || toOvertime) && <>
          {toOvertime && <button className="secondary" title={t("clock.toOvertimeHint")}
            onClick={() => void navigate({ to: "/payroll/overtime/new", search: { from, to, source: "Attendance" } })}>{t("clock.toOvertime")}</button>}
          {may.create && <>
        <button onClick={() => { importLog.reset(); setImported(null); setDialog("import"); }}>{t("clock.import")}</button>
          <button className="secondary" onClick={() => { punch.reset(); setDialog("punch"); }}>{t("clock.punch")}</button></>}
        {may.edit && <>
          <button className="secondary" onClick={() => { process.reset(); setDialog("process"); }}>{t("clock.process")}</button>
          <button className="secondary" onClick={() => { savePolicy.reset(); setDialog("policy"); }}>{t("clock.policy")}</button>
          </>}
        </>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th className="num">{t("clock.present")}</th><th className="num">{t("clock.late")}</th>
              <th className="num">{t("clock.halfDays")}</th><th className="num">{t("clock.absent")}</th><th className="num">{t("clock.missing")}</th><th className="num">{t("clock.hours")}</th>
              <th className="num">{t("clock.extra")}</th><th className="num">{t("clock.restDay")}</th></tr></thead>
            <tbody>{rows.map((s) => (
              <tr key={s.employeeId} className="navigable" tabIndex={0} onClick={() => setPerson(s.employeeId)} onKeyDown={(e) => { if (e.key === "Enter") setPerson(s.employeeId); }}>
                <td data-label={t("fields.number")} className="mono">{s.employeeNumber}</td>
                <td data-label={t("fields.employee")}>{s.employeeName}</td>
                <td data-label={t("clock.present")} className="num">{s.daysPresent}</td>
                <td data-label={t("clock.late")} className="num">{s.daysLate ? <>{s.daysLate} <span className="muted small">({s.lateMinutes}′)</span></> : 0}</td>
                <td data-label={t("clock.halfDays")} className="num">{s.halfDays}</td>
                <td data-label={t("clock.absent")} className={`num ${s.absences ? "neg" : ""}`}>{s.absences}</td>
                <td data-label={t("clock.missing")} className={`num ${s.missingPunches ? "neg" : ""}`}>{s.missingPunches}</td>
                <td data-label={t("clock.hours")} className="num">{s.hours.toFixed(1)}</td>
                <td data-label={t("clock.extra")} className="num">{s.extraHours ? s.extraHours.toFixed(2) : "—"}</td>
                <td data-label={t("clock.restDay")} className="num">{s.restDayHours ? s.restDayHours.toFixed(2) : "—"}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{days.isPending ? t("common.loading") : t("clock.none")}</div>}
      </ListReport>

      <Dialog open={!!person} wide title={who ? `${who.employeeNumber} · ${who.employeeName}` : ""} onClose={() => setPerson(null)}
        footer={<button className="secondary" onClick={() => setPerson(null)}>{t("common.close")}</button>}>
        {detail.data && <>
          <table className="table responsive">
            <thead><tr><th>{t("attendance.date")}</th><th>{t("clock.in")}</th><th>{t("clock.out")}</th><th className="num">{t("clock.hours")}</th><th className="num">{t("clock.late")}</th>
              <th className="num">{t("clock.extra")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{detail.data.days.map((d) => (
              <tr key={d.date}>
                <td data-label={t("attendance.date")}>{date(d.date)}</td>
                <td data-label={t("clock.in")}>{time(d.firstIn)}</td>
                <td data-label={t("clock.out")}>{time(d.lastOut)}</td>
                <td data-label={t("clock.hours")} className="num">{d.hours || "—"}</td>
                <td data-label={t("clock.late")} className="num">{d.lateMinutes ? `${d.lateMinutes}′` : ""}</td>
                <td data-label={t("clock.extra")} className="num">{d.extraHours ? <>{d.extraHours} <span className="muted small">{t(`clock.kinds.${d.extraKind}`)}</span></> : ""}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[d.status] ?? "neutral"}>{t(`clock.states.${d.status}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
          <h4>{t("clock.punches")}</h4>
          <table className="table">
            <thead><tr><th>{t("clock.time")}</th><th>{t("clock.direction")}</th><th>{t("clock.source")}</th><th /></tr></thead>
            <tbody>{detail.data.punches.map((p) => (
              <tr key={p.id}>
                <td>{date(p.time.slice(0, 10))} {time(p.time)}</td>
                <td>{t(`clock.directions.${p.direction}`)}</td>
                <td>{p.source === "Device" ? (p.device ?? t("clock.device")) : <>{t("clock.byHand")} <span className="muted small">· {p.reason}</span></>}</td>
                <td className="actions">{may.delete && p.source === "Manual" && <button className="link-button" data-confirm={t("clock.confirmRemove")} onClick={() => removePunch.mutate(p.id)}>{t("ui.remove")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        </>}
      </Dialog>

      <Dialog open={dialog === "import"} wide title={t("clock.import")} onClose={() => setDialog(null)}
        footer={imported ? <button onClick={() => setDialog(null)}>{t("common.close")}</button> : footer("import-form", importLog.isPending, t("clock.importButton"))}>
        {imported ? <>
          <MessageStrip tone={imported.unmatchedPunches || imported.problemCount ? "critical" : "positive"}>
            {t("clock.importResult", { imported: imported.imported, duplicates: imported.duplicates, from: date(imported.from), to: date(imported.to) })}</MessageStrip>
          {imported.unmatched.length > 0 && <><h4>{t("clock.unmatched", { count: imported.unmatchedPunches })}</h4>
            <p className="small">{imported.unmatched.map((u) => `${u.badge} (${u.punches})`).join(", ")}</p></>}
          {imported.problems.length > 0 && <><h4>{t("clock.problems", { count: imported.problemCount })}</h4>
            <ul className="small">{imported.problems.map((p) => <li key={p.line}>{t("clock.line", { line: p.line })}: {p.problem}</li>)}</ul></>}
        </> : (
          <form id="import-form" className="dialog-form" onSubmit={(e) => void onImport(e)}>
            <p className="muted small">{t("clock.importHint")}</p>
            <label>{t("clock.file")}<input type="file" name="file" accept=".dat,.txt,.csv" /></label>
            <label>{t("clock.orPaste")}<textarea name="text" rows={5} className="mono" placeholder={"42\t2026-11-23 07:58:10\t1\t0\t1\t0\nEMP-00042,2026-11-23 17:02,OUT"} /></label>
            <label>{t("clock.deviceName")}<input name="device" maxLength={60} placeholder="Gate 1" /></label>
            {importLog.isError && <MessageStrip tone="negative">{importLog.error.message}</MessageStrip>}
          </form>
        )}
      </Dialog>

      <Dialog open={dialog === "punch"} title={t("clock.punch")} onClose={() => setDialog(null)} footer={footer("punch-form", punch.isPending, t("common.save"))}>
        <form id="punch-form" className="dialog-form" onSubmit={onPunch}>
          <p className="muted small">{t("clock.punchHint")}</p>
          <label>{t("clock.employees")}<span className="required" aria-hidden>*</span><SearchSelect name="employeeIds" multiple required size={8}>
            {employees.data?.filter((e) => e.status === "Active").map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect></label>
          <div className="form-columns">
            <label>{t("clock.time")}<span className="required" aria-hidden>*</span><input type="datetime-local" name="time" required /></label>
            <label>{t("clock.direction")}<select name="direction">{["In", "Out"].map((d) => <option key={d} value={d}>{t(`clock.directions.${d}`)}</option>)}</select></label>
          </div>
          <label>{t("clock.reason")}<span className="required" aria-hidden>*</span><input name="reason" maxLength={300} required /></label>
          {punch.isError && <MessageStrip tone="negative">{punch.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={dialog === "policy"} title={t("clock.policy")} onClose={() => setDialog(null)} footer={footer("policy-form", savePolicy.isPending, t("common.save"))}>
        {policy.data && <form id="policy-form" className="dialog-form" onSubmit={onPolicy}>
          <p className="muted small">{t("clock.policyHint")}</p>
          <div className="form-columns">
            <label>{t("clock.startTime")}<input type="time" name="startTime" defaultValue={policy.data.startTime.slice(0, 5)} required /></label>
            <label>{t("clock.grace")}<input type="number" name="graceMinutes" min={0} max={120} defaultValue={policy.data.graceMinutes} required /></label>
            <label>{t("clock.weekdayHours")}<input type="number" name="weekdayHours" min={1} max={8} step="0.25" defaultValue={policy.data.weekdayHours} required /></label>
            <label>{t("clock.saturdayHours")}<input type="number" name="saturdayHours" min={0} max={8} step="0.25" defaultValue={policy.data.saturdayHours} required /></label>
            <label>{t("clock.break")}<input type="number" name="breakMinutes" min={0} max={180} defaultValue={policy.data.breakMinutes} required /></label>
          </div>
          {savePolicy.isError && <MessageStrip tone="negative">{savePolicy.error.message}</MessageStrip>}
        </form>}
      </Dialog>

      <Dialog open={dialog === "process"} title={t("clock.process")} onClose={() => setDialog(null)}
        footer={<><button onClick={() => process.mutate()} disabled={process.isPending}>{t("clock.process")}</button><button className="secondary" onClick={() => setDialog(null)}>{t("common.cancel")}</button></>}>
        <p>{t("clock.processHint", { from: date(from), to: date(to) })}</p>
        {process.isError && <MessageStrip tone="negative">{process.error.message}</MessageStrip>}
      </Dialog>
    </>
  );
}
