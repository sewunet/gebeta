import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { MONTHS_AM, MONTHS_EN, formatDate, toEthiopian, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type LeaveExpiryDto, type LeavePlanDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

const TONE: Record<string, Tone> = { Proposed: "critical", Approved: "positive", Rejected: "negative", Cancelled: "neutral" };
/** The Ethiopian fiscal year's months in order: Hamle, Nehase, Pagume, then Meskerem to Sene. */
const FY_MONTHS = [11, 12, 13, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

/** The fiscal year leave is being planned for: from Hamle (month 11) on, next year's. */
export function planningYear() {
  const e = toEthiopian(todayIso());
  return e.month >= 11 ? e.year + 1 : e.year;
}

/** The dialog to propose or change a plan: one or two parts. */
export function PlanDialog({ open, title, plan, busy, error, onSave, onClose, employeePicker }: {
  open: boolean; title: string; plan?: LeavePlanDto | null; busy: boolean; error?: string | null;
  onSave: (body: { employeeId?: string; parts: { from: string; to: string }[] }) => void; onClose: () => void; employeePicker?: React.ReactNode;
}) {
  const { t } = useTranslation();
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const parts = [1, 2].map((i) => ({ from: String(f.get(`from${i}`) ?? ""), to: String(f.get(`to${i}`) ?? "") })).filter((p) => p.from && p.to);
    onSave({ employeeId: (f.get("employeeId") as string) || undefined, parts });
  };
  return (
    <Dialog open={open} title={title} onClose={onClose}
      footer={<><button type="submit" form="plan-form" disabled={busy}>{t("common.save")}</button><button className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      <form id="plan-form" className="dialog-form" onSubmit={onSubmit} key={plan?.id ?? "new"}>
        <p className="muted small">{t("plans.hint")}</p>
        {employeePicker}
        {[1, 2].map((i) => (
          <div className="form-columns" key={i}>
            <label>{t("plans.partFrom", { n: i })}{i === 1 && <span className="required" aria-hidden>*</span>}<DateField name={`from${i}`} required={i === 1} defaultValue={plan?.parts[i - 1]?.from} /></label>
            <label>{t("plans.partTo", { n: i })}{i === 1 && <span className="required" aria-hidden>*</span>}<DateField name={`to${i}`} required={i === 1} defaultValue={plan?.parts[i - 1]?.to} /></label>
          </div>
        ))}
        {error && <MessageStrip tone="negative">{error}</MessageStrip>}
      </form>
    </Dialog>
  );
}

/** Annual leave plans of the fiscal year: who plans to be away when, approval, leave applied for from the plan; and leave postponed too long lapsing. */
export function LeavePlans() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const am = i18n.language === "am";
  const [year, setYear] = useState(planningYear());
  const [state, setState] = useState("");
  const [department, setDepartment] = useState("");
  const [editing, setEditing] = useState<LeavePlanDto | "new" | null>(null);
  const [rejecting, setRejecting] = useState<LeavePlanDto | null>(null);
  const [expiring, setExpiring] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.leave-plans");
  const lapseYear = toEthiopian(todayIso()).year - 3 + (toEthiopian(todayIso()).month >= 11 ? 1 : 0);
  const list = useQuery({ queryKey: ["leave-plans", company?.id, year], queryFn: () => api<LeavePlanDto[]>(`/api/hr/leave-plans?companyId=${company!.id}&fiscalYear=${year}`), enabled: !!company });
  const preview = useQuery({ queryKey: ["leave-expiry", company?.id, lapseYear], queryFn: () => api<LeaveExpiryDto>(`/api/hr/leave-expiry?companyId=${company!.id}&fiscalYear=${lapseYear}`),
    enabled: !!company && expiring });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["leave-plans"] });
  const save = useMutation({
    mutationFn: (body: { employeeId?: string; parts: { from: string; to: string }[] }) => editing === "new"
      ? post<LeavePlanDto>("/api/hr/leave-plans", { employeeId: body.employeeId, fiscalYear: year, parts: body.parts })
      : put<LeavePlanDto>(`/api/hr/leave-plans/${(editing as LeavePlanDto).id}`, { parts: body.parts }),
    onSuccess: () => { setEditing(null); refresh(); } });
  const act = useMutation({ mutationFn: ({ id, path, body }: { id: string; path: string; body?: object }) => post<LeavePlanDto>(`/api/hr/leave-plans/${id}/${path}`, body ?? {}),
    onSuccess: (p, vars) => { setRejecting(null); refresh(); if (vars.path.startsWith("parts/")) setNotice(t("plans.applied", { name: p.employeeName })); } });
  const expire = useMutation({ mutationFn: () => post<LeaveExpiryDto>("/api/hr/leave-expiry", { companyId: company!.id, fiscalYear: lapseYear }),
    onSuccess: (r) => { setExpiring(false); setNotice(t("plans.expired", { count: r.rows.length, days: r.totalDays, year: r.fiscalYear })); void queryClient.invalidateQueries({ queryKey: ["leave-expiry"] }); } });

  const departments = useMemo(() => [...new Set((list.data ?? []).map((p) => p.department).filter(Boolean) as string[])].sort(), [list.data]);
  const rows = useMemo(() => (list.data ?? []).filter((p) => (!state || p.status === state) && (!department || p.department === department)), [list.data, state, department]);
  /** Working days planned in each Ethiopian month (a part counts in the month it starts), so a department sees when it will be short. */
  const byMonth = useMemo(() => {
    const m = new Map<number, number>();
    rows.filter((p) => p.status !== "Cancelled" && p.status !== "Rejected").forEach((p) => p.parts.forEach((x) => { const k = toEthiopian(x.from).month; m.set(k, (m.get(k) ?? 0) + x.days); }));
    return m;
  }, [rows]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const months = am ? MONTHS_AM : MONTHS_EN;

  return (
    <>
      <ListReport title={t("nav.leavePlans")}
        filters={<FilterBar>
          <FilterField label={t("leave.fiscalYear")}><input type="number" value={year} onChange={(e) => setYear(Number(e.target.value))} style={{ width: 100 }} /></FilterField>
          <FilterField label={t("jobs.department")}><select value={department} onChange={(e) => setDepartment(e.target.value)}><option value="">{t("ui.all")}</option>
            {departments.map((d) => <option key={d}>{d}</option>)}</select></FilterField>
          <FilterField label={t("fields.status")}><select value={state} onChange={(e) => setState(e.target.value)}><option value="">{t("ui.all")}</option>
            {Object.keys(TONE).map((s) => <option key={s} value={s}>{t(`plans.states.${s}`)}</option>)}</select></FilterField>
        </FilterBar>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {byMonth.size > 0 && <div className="kpis kpis-gap" aria-label={t("plans.byMonth")}>{FY_MONTHS.filter((m) => byMonth.has(m)).map((m) => (
            <div key={m} className="kpi"><div className="kpi-label">{months[m - 1]}</div><div className="kpi-value">{byMonth.get(m)}</div><div className="muted small">{t("plans.daysPlanned")}</div></div>
          ))}</div>}
        </>}
        tableTitle={t("nav.leavePlans")} count={rows.length}
        toolbar={<>
          {may.create && <button onClick={() => { save.reset(); setEditing("new"); }}>{t("plans.propose")}</button>}
          {can(me, "hr.leave.allocate") && <button className="secondary" onClick={() => { expire.reset(); setExpiring(true); }}>{t("plans.lapse")}</button>}
        </>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.employee")}</th><th>{t("jobs.department")}</th><th>{t("plans.part1")}</th><th>{t("plans.part2")}</th><th className="num">{t("leave.days")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((p) => (
              <tr key={p.id}>
                <td data-label={t("fields.employee")}>{p.employeeName}</td>
                <td data-label={t("jobs.department")}>{p.department ?? "—"}</td>
                {[0, 1].map((i) => { const x = p.parts[i]; return (
                  <td key={i} data-label={t(i === 0 ? "plans.part1" : "plans.part2")}>{x ? <>
                    {date(x.from)} – {date(x.to)} <span className="muted small">· {x.days}</span>
                    {x.applicationId ? <div className="small positive">{t("plans.appliedFor")}</div>
                      : p.status === "Approved" && can(me, "hr.leave.apply") && <div><button className="link-button" onClick={() => act.mutate({ id: p.id, path: `parts/${i}/apply` })}>{t("plans.applyPart")}</button></div>}
                  </> : "—"}</td>); })}
                <td data-label={t("leave.days")} className="num">{p.totalDays}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[p.status] ?? "neutral"}>{t(`plans.states.${p.status}`)}</ObjectStatus>
                  {p.rejectReason && <div className="muted small">{p.rejectReason}</div>}</td>
                <td className="actions">
                  {may.approve && p.status === "Proposed" && <button className="link-button" onClick={() => act.mutate({ id: p.id, path: "approve" })}>{t("plans.approve")}</button>}
                  {may.approve && p.status === "Proposed" && <button className="link-button" onClick={() => { act.reset(); setRejecting(p); }}>{t("plans.reject")}</button>}
                  {may.edit && (p.status === "Proposed" || p.status === "Rejected") && <button className="link-button" onClick={() => { save.reset(); setEditing(p); }}>{t("ui.edit")}</button>}
                  {may.cancel && p.status !== "Cancelled" && !p.parts.some((x) => x.applicationId) &&
                    <button className="link-button" data-confirm={t("plans.confirmCancel")} onClick={() => act.mutate({ id: p.id, path: "cancel" })}>{t("cancelDoc.plan")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("plans.none")}</div>}
        {act.isError && !rejecting && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
      </ListReport>

      <PlanDialog open={editing !== null} title={editing === "new" ? t("plans.propose") : t("plans.change")} plan={editing === "new" ? null : editing}
        busy={save.isPending} error={save.isError ? save.error.message : null} onSave={(b) => save.mutate(b)} onClose={() => setEditing(null)}
        employeePicker={editing === "new" && <label>{t("fields.employee")}<span className="required" aria-hidden>*</span><SearchSelect name="employeeId" required defaultValue="">
          <option value="" disabled>—</option>{employees.data?.filter((e) => e.status === "Active").map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect></label>} />

      <Dialog open={!!rejecting} title={t("plans.reject")} onClose={() => setRejecting(null)}
        footer={<><button type="submit" form="plan-reject" disabled={act.isPending}>{t("plans.reject")}</button><button className="secondary" onClick={() => setRejecting(null)}>{t("common.cancel")}</button></>}>
        <form id="plan-reject" className="dialog-form" onSubmit={(e) => { e.preventDefault(); act.mutate({ id: rejecting!.id, path: "reject", body: { reason: new FormData(e.currentTarget).get("reason") } }); }}>
          <p className="small">{rejecting?.employeeName}</p>
          <label>{t("plans.rejectReason")}<span className="required" aria-hidden>*</span><textarea name="reason" rows={2} maxLength={500} required /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={expiring} wide title={t("plans.lapseTitle", { year: lapseYear })} onClose={() => setExpiring(false)}
        footer={<><button data-confirm={t("plans.confirmLapse")} disabled={expire.isPending || !preview.data?.rows.length} onClick={() => expire.mutate()}>{t("plans.lapse")}</button>
          <button className="secondary" onClick={() => setExpiring(false)}>{t("common.cancel")}</button></>}>
        <p className="muted small">{t("plans.lapseHint", { year: lapseYear, until: lapseYear + 2 })}</p>
        {preview.isError && <MessageStrip tone="negative">{preview.error.message}</MessageStrip>}
        {preview.data && (preview.data.rows.length ? (
          <table className="table">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th className="num">{t("plans.daysLapsing")}</th></tr></thead>
            <tbody>{preview.data.rows.map((r) => <tr key={r.employeeId}><td className="mono">{r.employeeNumber}</td><td>{r.employeeName}</td><td className="num">{r.days}</td></tr>)}</tbody>
            <tfoot><tr><th colSpan={2}>{t("vacancies.total")}</th><th className="num">{preview.data.totalDays}</th></tr></tfoot>
          </table>
        ) : <div className="empty">{t("plans.nothingLapses")}</div>)}
      </Dialog>
    </>
  );
}

/** Self-service: my annual leave plan for this year or next. */
export function MyLeavePlan() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const plans = useQuery({ queryKey: ["my-leave-plans"], queryFn: () => api<LeavePlanDto[]>("/api/hr/me/leave-plans"), retry: false });
  const year = planningYear();
  const propose = useMutation({ mutationFn: (parts: { from: string; to: string }[]) => post<LeavePlanDto>("/api/hr/me/leave-plans", { fiscalYear: year, parts }),
    onSuccess: () => { setOpen(false); void queryClient.invalidateQueries({ queryKey: ["my-leave-plans"] }); } });
  if (plans.isError) return null;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const hasPlan = plans.data?.some((p) => p.fiscalYear === year);
  return (
    <section className="table-card">
      <div className="table-toolbar"><h2>{t("plans.mine")}</h2>
        {!hasPlan && can(me, "hr.self.apply") && <button className="secondary" onClick={() => { propose.reset(); setOpen(true); }}>{t("plans.planYear", { year })}</button>}</div>
      {plans.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("leave.fiscalYear")}</th><th>{t("plans.part1")}</th><th>{t("plans.part2")}</th><th className="num">{t("leave.days")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{plans.data.map((p) => (
            <tr key={p.id}>
              <td data-label={t("leave.fiscalYear")}>{p.fiscalYear}</td>
              {[0, 1].map((i) => <td key={i} data-label={t(i === 0 ? "plans.part1" : "plans.part2")}>{p.parts[i] ? `${date(p.parts[i].from)} – ${date(p.parts[i].to)}` : "—"}</td>)}
              <td data-label={t("leave.days")} className="num">{p.totalDays}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={TONE[p.status] ?? "neutral"}>{t(`plans.states.${p.status}`)}</ObjectStatus>{p.rejectReason && <div className="muted small">{p.rejectReason}</div>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{plans.isPending ? t("common.loading") : t("plans.noneMine")}</div>}
      <PlanDialog open={open} title={t("plans.planYear", { year })} busy={propose.isPending} error={propose.isError ? propose.error.message : null}
        onSave={(b) => propose.mutate(b.parts)} onClose={() => setOpen(false)} />
    </section>
  );
}
