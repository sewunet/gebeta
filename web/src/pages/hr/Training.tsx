import { useMemo, useState, type FormEvent, type ReactNode } from "react";
import { stateSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { MONTHS_AM, MONTHS_EN, formatDate, formatMoney } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type EmployeeJobDto, type EmployeeTrainingDto, type TrainingCommitmentDto, type TrainingEventDto, type TrainingPlanDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone, PageLoading } from "../../ui/fiori";
import { planningYear } from "./LeavePlans";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

const TONE: Record<string, Tone> = { Draft: "critical", Approved: "positive", Cancelled: "neutral", Scheduled: "information", Completed: "positive", Pending: "critical",
  Rejected: "negative", Passed: "positive", Failed: "negative", Absent: "neutral" };
const FY_MONTHS = [11, 12, 13, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
const LEVELS = ["Short course", "Certificate", "Diploma", "Degree", "Masters", "PhD"];
type Tab = "plan" | "trainings" | "commitments";

/** Training: the annual plan, trainings delivered, and education commitments. */
export function Training() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { tab = "trainings" } = useSearch({ from: "/hr/training" });
  const setTab = (k: Tab) => void navigate({ to: "/hr/training", search: k === "trainings" ? {} : { tab: k }, replace: true });
  const tabs = (
    <div className="segmented" role="tablist" data-address="own">
      {(["plan", "trainings", "commitments"] as const).map((k) => <button key={k} role="tab" aria-selected={tab === k} className={tab === k ? "on" : ""} onClick={() => setTab(k)}>{t(`training.tabs.${k}`)}</button>)}
    </div>
  );
  return tab === "plan" ? <PlanTab tabs={tabs} /> : tab === "trainings" ? <TrainingsTab tabs={tabs} /> : <CommitmentsTab tabs={tabs} />;
}

function PlanTab({ tabs }: { tabs: ReactNode }) {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [year, setYear] = useState(planningYear());
  const [editing, setEditing] = useState<TrainingPlanDto | "new" | null>(null);
  const may = rightsOn(me, "hr.training");
  const months = i18n.language === "am" ? MONTHS_AM : MONTHS_EN;
  const list = useQuery({ queryKey: ["training-plans", company?.id, year], queryFn: () => api<TrainingPlanDto[]>(`/api/hr/training-plans?companyId=${company!.id}&fiscalYear=${year}`), enabled: !!company });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["training-plans"] });
  const save = useMutation({ mutationFn: (plan: object) => editing === "new" ? post("/api/hr/training-plans", { companyId: company!.id, fiscalYear: year, plan })
    : put(`/api/hr/training-plans/${(editing as TrainingPlanDto).id}`, plan), onSuccess: () => { setEditing(null); refresh(); } });
  const act = useMutation({ mutationFn: ({ id, action }: { id: string; action: string }) => post(`/api/hr/training-plans/${id}/${action}`), onSuccess: refresh });
  const rows = list.data ?? [];
  const live = rows.filter((p) => p.status !== "Cancelled");
  if (!company) return null;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ subject: f.get("subject"), kind: f.get("kind"), provider: f.get("provider") || null, location: f.get("location") || null, priority: f.get("priority"),
      skillGap: f.get("skillGap"), expectedOutcome: f.get("expectedOutcome"), plannedCost: Number(f.get("plannedCost")), femaleTrainees: Number(f.get("female")), maleTrainees: Number(f.get("male")),
      months: f.getAll("months").map(Number), departments: String(f.get("departments") ?? "").split(",").map((d) => d.trim()).filter(Boolean) });
  };
  const ed = editing === "new" ? null : editing;
  return (
    <>
      <ListReport title={t("nav.training")} actions={tabs}
        filters={<FilterBar><FilterField label={t("leave.fiscalYear")}><input type="number" value={year} onChange={(e) => setYear(Number(e.target.value))} style={{ width: 100 }} /></FilterField></FilterBar>}
        messages={live.length > 0 && <div className="kpis kpis-gap">
          <div className="kpi"><div className="kpi-label">{t("training.lines")}</div><div className="kpi-value">{live.length}</div></div>
          <div className="kpi"><div className="kpi-label">{t("training.trainees")}</div><div className="kpi-value">{live.reduce((a, p) => a + p.femaleTrainees + p.maleTrainees, 0)}</div>
            <div className="muted small">{t("training.bySex", { f: live.reduce((a, p) => a + p.femaleTrainees, 0), m: live.reduce((a, p) => a + p.maleTrainees, 0) })}</div></div>
          <div className="kpi"><div className="kpi-label">{t("training.plannedCost")}</div><div className="kpi-value">{formatMoney(live.reduce((a, p) => a + p.plannedCost, 0))}</div></div>
          <div className="kpi"><div className="kpi-label">{t("training.delivered")}</div><div className="kpi-value">{live.reduce((a, p) => a + p.trained, 0)}</div>
            <div className="muted small">{formatMoney(live.reduce((a, p) => a + p.actualCost, 0))}</div></div>
        </div>}
        tableTitle={t("training.tabs.plan")} count={rows.length}
        toolbar={may.create && <button onClick={() => { save.reset(); setEditing("new"); }}>{t("training.addLine")}</button>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("training.subject")}</th><th>{t("training.kind")}</th><th>{t("training.months")}</th><th>{t("training.priority")}</th><th className="num">{t("training.trainees")}</th>
              <th className="num">{t("training.plannedCost")}</th><th className="num">{t("training.delivered")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((p) => (
              <tr key={p.id}>
                <td data-label={t("training.subject")}>{p.subject}<div className="muted small">{p.departments.join(", ")}{p.provider && ` · ${p.provider}`}</div></td>
                <td data-label={t("training.kind")}>{t(`training.kinds.${p.kind}`)}</td>
                <td data-label={t("training.months")}>{FY_MONTHS.filter((m) => p.months.includes(m)).map((m) => months[m - 1]).join(", ")}</td>
                <td data-label={t("training.priority")}>{t(`training.priorities.${p.priority}`)}</td>
                <td data-label={t("training.trainees")} className="num">{p.femaleTrainees + p.maleTrainees} <span className="muted small">({t("training.fm", { f: p.femaleTrainees, m: p.maleTrainees })})</span></td>
                <td data-label={t("training.plannedCost")} className="num">{formatMoney(p.plannedCost)}</td>
                <td data-label={t("training.delivered")} className="num">{p.trainingsDelivered ? <>{p.trained} <span className="muted small">· {formatMoney(p.actualCost)}</span></> : "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[p.status] ?? "neutral"}>{t(`training.planStates.${p.status}`)}</ObjectStatus></td>
                <td className="actions">{p.status === "Draft" && <>
                  {may.approve && <button className="link-button" onClick={() => act.mutate({ id: p.id, action: "approve" })}>{t("plans.approve")}</button>}
                  {may.edit && <button className="link-button" onClick={() => { save.reset(); setEditing(p); }}>{t("ui.edit")}</button>}</>}
                  {may.cancel && p.status !== "Cancelled" && <button className="link-button" data-confirm={t("training.confirmCancelLine")} onClick={() => act.mutate({ id: p.id, action: "cancel" })}>{t("cancelDoc.nomination")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("training.noPlan")}</div>}
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
      </ListReport>
      <Dialog open={editing !== null} wide title={editing === "new" ? t("training.addLine") : t("ui.edit")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="plan-line" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        <form id="plan-line" className="dialog-form" onSubmit={onSubmit} key={ed?.id ?? "new"}>
          <div className="form-columns">
            <label>{t("training.subject")}<span className="required" aria-hidden>*</span><input name="subject" maxLength={200} required defaultValue={ed?.subject} /></label>
            <label>{t("training.kind")}<select name="kind" defaultValue={ed?.kind ?? "Internal"}>{["Internal", "External"].map((k) => <option key={k} value={k}>{t(`training.kinds.${k}`)}</option>)}</select></label>
            <label>{t("training.provider")}<input name="provider" maxLength={200} defaultValue={ed?.provider ?? ""} /></label>
            <label>{t("training.location")}<input name="location" maxLength={200} defaultValue={ed?.location ?? ""} /></label>
            <label>{t("training.priority")}<select name="priority" defaultValue={ed?.priority ?? "Medium"}>{["Low", "Medium", "High"].map((k) => <option key={k} value={k}>{t(`training.priorities.${k}`)}</option>)}</select></label>
            <label>{t("training.plannedCost")}<input type="number" name="plannedCost" min={0} step="0.01" defaultValue={ed?.plannedCost ?? 0} required /></label>
            <label>{t("training.female")}<input type="number" name="female" min={0} defaultValue={ed?.femaleTrainees ?? 0} required /></label>
            <label>{t("training.male")}<input type="number" name="male" min={0} defaultValue={ed?.maleTrainees ?? 0} required /></label>
          </div>
          <label>{t("training.departments")}<input name="departments" defaultValue={ed?.departments.join(", ")} placeholder="Quality control, Stores" /></label>
          <label>{t("training.skillGap")}<span className="required" aria-hidden>*</span><textarea name="skillGap" rows={2} maxLength={1000} required defaultValue={ed?.skillGap} /></label>
          <label>{t("training.expectedOutcome")}<span className="required" aria-hidden>*</span><textarea name="expectedOutcome" rows={2} maxLength={1000} required defaultValue={ed?.expectedOutcome} /></label>
          <fieldset className="checks"><legend>{t("training.months")}</legend>
            {FY_MONTHS.map((m) => <label key={m} className="check"><input type="checkbox" name="months" value={m} defaultChecked={ed?.months.includes(m)} /> {months[m - 1]}</label>)}</fieldset>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}

function TrainingsTab({ tabs }: { tabs: ReactNode }) {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [creating, setCreating] = useState(false);
  // Scheduling anew, changing a scheduled (draft) training, which keeps its number, or scheduling a cancelled one again under a new number.
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; e: TrainingEventDto } | null>(null);
  const was = basis?.e;
  const [openId, setOpenId] = useState<string | null>(null);
  const [state, setState] = useState("");
  const [recording, setRecording] = useState<string | null>(null);
  const [rating, setRating] = useState<{ employeeId: string; kind: "evaluation" | "impact" } | null>(null);
  const [trainee, setTrainee] = useState("");
  const may = rightsOn(me, "hr.training");
  const list = useQuery({ queryKey: ["trainings", company?.id], queryFn: () => api<TrainingEventDto[]>(`/api/hr/trainings?companyId=${company!.id}`), enabled: !!company });
  const plans = useQuery({ queryKey: ["training-plans", company?.id, planningYear()], queryFn: () => api<TrainingPlanDto[]>(`/api/hr/training-plans?companyId=${company!.id}&fiscalYear=${planningYear()}`),
    enabled: !!company && creating });
  const jobs = useQuery({ queryKey: ["current-jobs", company?.id], queryFn: () => api<EmployeeJobDto[]>(`/api/hr/jobs?companyId=${company!.id}`),
    enabled: !!company && creating && can(me, "hr.jobs.read") });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["trainings"] });
  const schedule = useMutation({ mutationFn: (body: object) => (basis?.mode === "edit" ? put<TrainingEventDto>(`/api/hr/trainings/${basis.e.id}`, body)
    : post<TrainingEventDto>("/api/hr/trainings", basis?.mode === "amend" ? { ...body, amendedFromId: basis.e.id } : body)), onSuccess: (e) => { setCreating(false); setOpenId(e.id); refresh(); } });
  const act = useMutation({ mutationFn: ({ path, body, method }: { path: string; body?: object; method?: string }) =>
    method === "PUT" ? put<TrainingEventDto>(`/api/hr/trainings/${openId}/${path}`, body ?? {}) : method === "DELETE" ? api<TrainingEventDto>(`/api/hr/trainings/${openId}/${path}`, { method: "DELETE" })
      : post<TrainingEventDto>(`/api/hr/trainings/${openId}/${path}`, body),
    onSuccess: () => { setRecording(null); setRating(null); setTrainee(""); refresh(); } });
  const rows = useMemo(() => (list.data ?? []).filter((e) => !state || e.state === state), [list.data, state]);
  const ev = list.data?.find((e) => e.id === openId) ?? null;
  if (!company) return null;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const departments = [...new Set((jobs.data ?? []).map((j) => j.department).filter(Boolean))].sort();
  const startForm = (from?: { mode: "edit" | "amend"; e: TrainingEventDto }) => { schedule.reset(); setBasis(from ?? null); setOpenId(null); setCreating(true); };
  const onSchedule = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    schedule.mutate({ companyId: company.id, title: f.get("title"), kind: f.get("kind"), planId: f.get("planId") || null, provider: f.get("provider") || null, location: f.get("location") || null,
      startDate: f.get("startDate"), endDate: f.get("endDate"), cost: Number(f.get("cost")), employeeIds: f.getAll("employeeIds"),
      departments: String(f.get("departments") ?? "").split(",").map((d) => d.trim()).filter(Boolean) });
  };
  const p = ev?.participants.find((x) => x.employeeId === recording);
  return (
    <>
      <ListReport title={t("nav.training")} actions={tabs}
        filters={<FilterBar><FilterField label={t("fields.status")}><select value={state} onChange={(e) => setState(e.target.value)}><option value="">{t("ui.all")}</option>
          {["Scheduled", "Completed", "Cancelled"].map((s) => <option key={s} value={s}>{t(`training.states.${s}`)}</option>)}</select></FilterField></FilterBar>}
        tableTitle={t("training.tabs.trainings")} count={rows.length}
        toolbar={may.create && <button onClick={() => startForm()}>{t("training.schedule")}</button>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("training.title")}</th><th>{t("training.dates")}</th><th className="num">{t("training.participants")}</th>
              <th className="num">{t("training.passed")}</th><th className="num">{t("training.cost")}</th><th className="num">{t("training.feedback")}</th><th className="num">{t("training.impact")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((e) => (
              <tr key={e.id} className="navigable" tabIndex={0} onClick={() => setOpenId(e.id)} onKeyDown={(k) => { if (k.key === "Enter") setOpenId(e.id); }}>
                <td data-label={t("fields.number")} className="mono">{e.number}<AmendmentTag doc={e} /></td>
                <td data-label={t("training.title")}>{e.title}<div className="muted small">{t(`training.kinds.${e.kind}`)}{e.provider && ` · ${e.provider}`}</div></td>
                <td data-label={t("training.dates")}>{date(e.startDate)} – {date(e.endDate)} <span className="muted small">· {t("training.daysCount", { count: e.days })}</span></td>
                <td data-label={t("training.participants")} className="num">{e.participantCount}</td>
                <td data-label={t("training.passed")} className="num">{e.state === "Completed" ? e.passed : "—"}</td>
                <td data-label={t("training.cost")} className="num">{formatMoney(e.cost)}</td>
                <td data-label={t("training.feedback")} className="num">{e.averageFeedback ?? "—"}</td>
                <td data-label={t("training.impact")} className="num">{e.averageImpact ?? "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[e.state] ?? "neutral"}>{t(`training.states.${e.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("training.none")}</div>}
      </ListReport>

      <Dialog open={creating} wide title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t("training.schedule")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="schedule-form" disabled={schedule.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="schedule-form" className="dialog-form" onSubmit={onSchedule} key={was ? `${basis?.mode}-${was.id}` : "new"}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <div className="form-columns">
            <label>{t("training.title")}<span className="required" aria-hidden>*</span><input name="title" maxLength={200} required defaultValue={was?.title ?? ""} /></label>
            <label>{t("training.planLine")}<select name="planId" defaultValue={was?.planId ?? ""}><option value="">{t("training.unplanned")}</option>
              {plans.data?.filter((x) => x.status === "Approved").map((x) => <option key={x.id} value={x.id}>{x.subject}</option>)}</select></label>
            <label>{t("training.kind")}<select name="kind" defaultValue={was?.kind}>{["Internal", "External"].map((k) => <option key={k} value={k}>{t(`training.kinds.${k}`)}</option>)}</select></label>
            <label>{t("training.provider")}<input name="provider" maxLength={200} defaultValue={was?.provider ?? ""} /></label>
            <label>{t("training.location")}<input name="location" maxLength={200} defaultValue={was?.location ?? ""} /></label>
            <label>{t("training.cost")}<input type="number" name="cost" min={0} step="0.01" defaultValue={was?.cost ?? 0} required /></label>
            <label>{t("leave.from")}<span className="required" aria-hidden>*</span><DateField name="startDate" required defaultValue={was?.startDate} /></label>
            <label>{t("leave.to")}<span className="required" aria-hidden>*</span><DateField name="endDate" required defaultValue={was?.endDate} /></label>
          </div>
          <label>{t("training.wholeDepartments")}<input name="departments" placeholder="Quality control, Stores" list="training-departments" />
            <datalist id="training-departments">{departments.map((d) => <option key={d} value={d} />)}</datalist></label>
          <label>{t("training.andEmployees")}<SearchSelect name="employeeIds" multiple size={6} defaultValue={was?.participants.map((x) => x.employeeId)}>
            {employees.data?.filter((e) => e.status === "Active" || was?.participants.some((x) => x.employeeId === e.id)).map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect></label>
          {schedule.isError && <MessageStrip tone="negative">{schedule.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={ev ? stateSteps(t, [t("status.Draft"), t("steps.scheduled"), t("steps.completed")], ev.status === "Draft" ? "Draft" : ev.state, { Draft: 0, Scheduled: 1, Completed: 2, Cancelled: 1 }, { Cancelled: "status.Cancelled" }) : undefined} open={!!ev} wide title={ev ? `${ev.number} · ${ev.title}` : ""} onClose={() => { setOpenId(null); act.reset(); }}
        footer={ev && <>
          <LifecycleActions doc={ev} canWrite={may.create} open={(mode) => startForm({ mode, e: ev })} deletePath={`/api/hr/trainings/${ev.id}`}
            onDeleted={() => { setOpenId(null); refresh(); }} />
          {may.edit && ev.state === "Scheduled" && <button onClick={() => act.mutate({ path: "complete" })}>{t("training.complete")}</button>}
          <More>{may.cancel && ev.state === "Completed" && <button className="secondary" data-confirm={t("training.confirmCancel")} onClick={() => act.mutate({ path: "cancel" })}>{t("training.cancel")}</button>}</More>
          <button className="secondary" onClick={() => setOpenId(null)}>{t("common.close")}</button>
        </>}>
        {ev && <>
          <AmendmentNotes doc={ev} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <p className="small">{date(ev.startDate)} – {date(ev.endDate)} · {t("training.daysCount", { count: ev.days })}{ev.location && ` · ${ev.location}`}{ev.provider && ` · ${ev.provider}`} · {formatMoney(ev.cost)}</p>
          {may.edit && ev.state === "Scheduled" && (
            <div className="inline-fields">
              <SearchSelect value={trainee} onChange={(e) => setTrainee(e.target.value)} aria-label={t("training.addTrainee")}><option value="">{t("training.addTrainee")}…</option>
                {employees.data?.filter((e) => e.status === "Active" && !ev.participants.some((x) => x.employeeId === e.id)).map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect>
              <button className="secondary" disabled={!trainee} onClick={() => act.mutate({ path: "trainees", body: { employeeIds: [trainee] } })}>{t("ui.add")}</button>
            </div>
          )}
          <table className="table responsive">
            <thead><tr><th>{t("fields.employee")}</th><th>{t("jobs.department")}</th><th className="num">{t("training.daysPresent")}</th><th>{t("training.result")}</th><th className="num">{t("training.score")}</th>
              <th>{t("training.certificate")}</th><th className="num">{t("training.feedback")}</th><th className="num">{t("training.impact")}</th><th /></tr></thead>
            <tbody>{ev.participants.map((x) => (
              <tr key={x.employeeId}>
                <td data-label={t("fields.employee")}>{x.employeeName}</td>
                <td data-label={t("jobs.department")}>{x.department ?? "—"}</td>
                <td data-label={t("training.daysPresent")} className="num">{x.result === "Pending" ? "—" : `${x.daysPresent}/${ev.days}`}</td>
                <td data-label={t("training.result")}><ObjectStatus tone={TONE[x.result] ?? "neutral"}>{t(`training.results.${x.result}`)}</ObjectStatus></td>
                <td data-label={t("training.score")} className="num">{x.score ?? "—"}</td>
                <td data-label={t("training.certificate")} className="mono small">{x.certificate ?? "—"}</td>
                <td data-label={t("training.feedback")} className="num" title={x.feedbackComment ?? undefined}>{x.feedback ?? "—"}</td>
                <td data-label={t("training.impact")} className="num" title={x.impactNote ?? undefined}>{x.impact ?? "—"}</td>
                <td className="actions">{may.edit && ev.state === "Scheduled" && <>
                  <button className="link-button" onClick={() => { act.reset(); setRecording(x.employeeId); }}>{t("training.record")}</button>
                  <button className="link-button" onClick={() => act.mutate({ path: `trainees/${x.employeeId}`, method: "DELETE" })}>{t("ui.remove")}</button></>}
                  {may.edit && ev.state === "Completed" && x.result !== "Absent" && <>
                    <button className="link-button" onClick={() => { act.reset(); setRating({ employeeId: x.employeeId, kind: "evaluation" }); }}>{t("training.evaluate")}</button>
                    <button className="link-button" onClick={() => { act.reset(); setRating({ employeeId: x.employeeId, kind: "impact" }); }}>{t("training.assess")}</button></>}</td>
              </tr>
            ))}</tbody>
          </table>
          {act.isError && !recording && !rating && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <Dialog open={!!recording} title={t("training.record")} onClose={() => setRecording(null)}
        footer={<><button type="submit" form="result-form" disabled={act.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setRecording(null)}>{t("common.cancel")}</button></>}>
        <form id="result-form" className="dialog-form" key={recording ?? ""} onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          act.mutate({ path: `trainees/${recording}/result`, method: "PUT", body: { daysPresent: Number(f.get("days")), result: f.get("result"), score: f.get("score") ? Number(f.get("score")) : null, certificate: f.get("certificate") || null } });
        }}>
          <p className="small">{p?.employeeName}</p>
          <div className="form-columns">
            <label>{t("training.daysPresent")} <span className="muted small">(0–{ev?.days})</span><input type="number" name="days" min={0} max={ev?.days} defaultValue={p?.result === "Pending" ? ev?.days : p?.daysPresent} required /></label>
            <label>{t("training.result")}<select name="result" defaultValue={p?.result === "Pending" ? "Passed" : p?.result}>{["Passed", "Failed", "Absent"].map((r) => <option key={r} value={r}>{t(`training.results.${r}`)}</option>)}</select></label>
            <label>{t("training.score")}<input type="number" name="score" min={0} max={100} step="0.5" defaultValue={p?.score ?? ""} /></label>
            <label>{t("training.certificate")}<input name="certificate" maxLength={60} defaultValue={p?.certificate ?? ""} /></label>
          </div>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <RatingDialog open={!!rating} title={rating?.kind === "impact" ? t("training.assess") : t("training.evaluate")} hint={rating?.kind === "impact" ? t("training.impactHint") : t("training.feedbackHint")}
        busy={act.isPending} error={act.isError ? act.error.message : null} onClose={() => setRating(null)}
        onSave={(r, note) => act.mutate({ path: `trainees/${rating!.employeeId}/${rating!.kind}`, method: "PUT", body: { rating: r, note } })} />
    </>
  );
}

function RatingDialog({ open, title, hint, busy, error, onSave, onClose }: { open: boolean; title: string; hint: string; busy: boolean; error: string | null;
  onSave: (rating: number, note: string | null) => void; onClose: () => void }) {
  const { t } = useTranslation();
  return (
    <Dialog open={open} title={title} onClose={onClose}
      footer={<><button type="submit" form="rating-form" disabled={busy}>{t("common.save")}</button><button className="secondary" onClick={onClose}>{t("common.cancel")}</button></>}>
      <form id="rating-form" className="dialog-form" onSubmit={(e) => { e.preventDefault(); const f = new FormData(e.currentTarget); onSave(Number(f.get("rating")), (f.get("note") as string) || null); }}>
        <p className="muted small">{hint}</p>
        <fieldset className="checks"><legend>{t("training.rating")}</legend>
          {[1, 2, 3, 4, 5].map((r) => <label key={r} className="check"><input type="radio" name="rating" value={r} required defaultChecked={r === 4} /> {r}</label>)}</fieldset>
        <label>{t("training.note")}<textarea name="note" rows={2} maxLength={500} /></label>
        {error && <MessageStrip tone="negative">{error}</MessageStrip>}
      </form>
    </Dialog>
  );
}

function CommitmentsTab({ tabs }: { tabs: ReactNode }) {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [creating, setCreating] = useState(false);
  const [rejecting, setRejecting] = useState<TrainingCommitmentDto | null>(null);
  const may = rightsOn(me, "hr.training");
  const list = useQuery({ queryKey: ["training-commitments", company?.id], queryFn: () => api<TrainingCommitmentDto[]>(`/api/hr/training-commitments?companyId=${company!.id}`), enabled: !!company });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["training-commitments"] });
  const propose = useMutation({ mutationFn: (body: object) => post("/api/hr/training-commitments", body), onSuccess: () => { setCreating(false); refresh(); } });
  const act = useMutation({ mutationFn: ({ id, action, body }: { id: string; action: string; body?: object }) => post(`/api/hr/training-commitments/${id}/${action}`, body ?? {}),
    onSuccess: () => { setRejecting(null); refresh(); } });
  const rows = list.data ?? [];
  if (!company) return null;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const owed = rows.reduce((a, c) => a + c.outstandingToday, 0);
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const s = (k: string) => (f.get(k) as string) || null;
    propose.mutate({ employeeId: f.get("employeeId"), program: f.get("program"), institution: f.get("institution"), level: f.get("level"), startDate: f.get("startDate"), endDate: f.get("endDate"),
      cost: Number(f.get("cost")), serviceMonths: Number(f.get("serviceMonths")),
      guarantor: { fullName: f.get("gName"), phone: s("gPhone"), subCity: s("gSubCity"), woreda: s("gWoreda"), kebele: s("gKebele"), houseNumber: s("gHouse"), workplace: s("gWork"),
        monthlySalary: f.get("gSalary") ? Number(f.get("gSalary")) : null },
      witnesses: [f.get("w1"), f.get("w2"), f.get("w3")].filter(Boolean), employeeObligation: s("employeeObligation"), companyObligation: s("companyObligation") });
  };
  return (
    <>
      <ListReport title={t("nav.training")} actions={tabs}
        messages={owed > 0 && <MessageStrip tone="information">{t("training.owedTotal", { amount: formatMoney(owed) })}</MessageStrip>}
        tableTitle={t("training.tabs.commitments")} count={rows.length}
        toolbar={may.create && <button onClick={() => { propose.reset(); setCreating(true); }}>{t("training.newCommitment")}</button>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.employee")}</th><th>{t("training.program")}</th><th>{t("training.study")}</th><th className="num">{t("training.cost")}</th><th>{t("training.service")}</th>
              <th className="num">{t("training.owedToday")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((c) => (
              <tr key={c.id}>
                <td data-label={t("fields.employee")}>{c.employeeName}</td>
                <td data-label={t("training.program")}>{c.program}<div className="muted small">{c.level} · {c.institution}</div></td>
                <td data-label={t("training.study")}>{date(c.startDate)} – {date(c.endDate)}</td>
                <td data-label={t("training.cost")} className="num">{formatMoney(c.cost)}</td>
                <td data-label={t("training.service")}>{t("training.served", { served: c.monthsServed, months: c.serviceMonths })}<div className="muted small">{t("training.until", { date: date(c.serviceEnds) })}</div></td>
                <td data-label={t("training.owedToday")} className="num strong">{c.status === "Approved" ? formatMoney(c.outstandingToday) : "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[c.status] ?? "neutral"}>{t(`training.commitmentStates.${c.status}`)}</ObjectStatus>{c.rejectReason && <div className="muted small">{c.rejectReason}</div>}</td>
                <td className="actions">
                  <Link to="/print/training-commitment/$id" params={{ id: c.id }} className="link-button">{t("training.printAgreement")}</Link>
                  {may.approve && c.status === "Pending" && <>
                    <button className="link-button" onClick={() => act.mutate({ id: c.id, action: "approve" })}>{t("plans.approve")}</button>
                    <button className="link-button" onClick={() => { act.reset(); setRejecting(c); }}>{t("plans.reject")}</button></>}
                </td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("training.noCommitments")}</div>}
        {act.isError && !rejecting && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
      </ListReport>

      <Dialog open={creating} wide title={t("training.newCommitment")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="commitment-form" disabled={propose.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="commitment-form" className="dialog-form" onSubmit={onSubmit}>
          <p className="muted small">{t("training.commitmentHint")}</p>
          <div className="form-columns">
            <label>{t("fields.employee")}<span className="required" aria-hidden>*</span><SearchSelect name="employeeId" required defaultValue=""><option value="" disabled>—</option>
              {employees.data?.filter((e) => e.status === "Active").map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect></label>
            <label>{t("training.program")}<span className="required" aria-hidden>*</span><input name="program" maxLength={200} required /></label>
            <label>{t("training.institution")}<span className="required" aria-hidden>*</span><input name="institution" maxLength={200} required /></label>
            <label>{t("training.level")}<select name="level">{LEVELS.map((l) => <option key={l}>{l}</option>)}</select></label>
            <label>{t("training.studyFrom")}<span className="required" aria-hidden>*</span><DateField name="startDate" required /></label>
            <label>{t("training.studyTo")}<span className="required" aria-hidden>*</span><DateField name="endDate" required /></label>
            <label>{t("training.cost")}<span className="required" aria-hidden>*</span><input type="number" name="cost" min={1} step="0.01" required /></label>
            <label>{t("training.serviceMonths")}<span className="required" aria-hidden>*</span><input type="number" name="serviceMonths" min={1} max={120} required /></label>
          </div>
          <h3>{t("print.guarantor")}</h3>
          <div className="form-columns">
            <label>{t("training.fullName")}<span className="required" aria-hidden>*</span><input name="gName" maxLength={140} required /></label>
            <label>{t("guarantees.phone")}<input name="gPhone" maxLength={30} /></label>
            <label>{t("guarantees.subCity")}<input name="gSubCity" maxLength={100} /></label>
            <label>{t("guarantees.woreda")}<input name="gWoreda" maxLength={30} /></label>
            <label>{t("guarantees.kebele")}<input name="gKebele" maxLength={30} /></label>
            <label>{t("guarantees.houseNumber")}<input name="gHouse" maxLength={30} /></label>
            <label>{t("guarantees.placeOfWork")}<input name="gWork" maxLength={200} /></label>
            <label>{t("guarantees.monthlyIncome")}<input type="number" name="gSalary" min={0} step="0.01" /></label>
          </div>
          <h3>{t("training.witnesses")}</h3>
          <div className="form-columns">
            <label>{t("training.witness", { n: 1 })}<span className="required" aria-hidden>*</span><input name="w1" maxLength={140} required /></label>
            <label>{t("training.witness", { n: 2 })}<span className="required" aria-hidden>*</span><input name="w2" maxLength={140} required /></label>
            <label>{t("training.witness", { n: 3 })}<input name="w3" maxLength={140} /></label>
          </div>
          <label>{t("training.employeeObligation")}<textarea name="employeeObligation" rows={2} maxLength={1000} /></label>
          <label>{t("training.companyObligation")}<textarea name="companyObligation" rows={2} maxLength={1000} /></label>
          {propose.isError && <MessageStrip tone="negative">{propose.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!rejecting} title={t("plans.reject")} onClose={() => setRejecting(null)}
        footer={<><button type="submit" form="commitment-reject" disabled={act.isPending}>{t("plans.reject")}</button><button className="secondary" onClick={() => setRejecting(null)}>{t("common.cancel")}</button></>}>
        <form id="commitment-reject" className="dialog-form" onSubmit={(e) => { e.preventDefault(); act.mutate({ id: rejecting!.id, action: "reject", body: { reason: new FormData(e.currentTarget).get("reason") } }); }}>
          <p className="small">{rejecting?.employeeName} · {rejecting?.program}</p>
          <label>{t("training.reason")}<span className="required" aria-hidden>*</span><textarea name="reason" rows={2} maxLength={500} required /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}

/** An employee's trainings and commitments (employee page, and self-service with evaluation). */
export function EmployeeTraining({ employeeId, self = false }: { employeeId?: string; self?: boolean }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [rating, setRating] = useState<string | null>(null);
  const url = self ? "/api/hr/me/training" : `/api/hr/employees/${employeeId}/training`;
  const data = useQuery({ queryKey: ["employee-training", employeeId ?? "me"], queryFn: () => api<EmployeeTrainingDto>(url), retry: false });
  const evaluate = useMutation({ mutationFn: ({ rating: r, note }: { rating: number; note: string | null }) => put(`/api/hr/me/training/${rating}/evaluation`, { rating: r, note }),
    onSuccess: () => { setRating(null); void queryClient.invalidateQueries({ queryKey: ["employee-training"] }); } });
  if (data.isError) return <MessageStrip tone="information">{data.error.message}</MessageStrip>;
  if (!data.data) return <PageLoading />;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const d = data.data;
  return (
    <>
      {d.trainings.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("training.title")}</th><th>{t("training.dates")}</th><th>{t("training.result")}</th><th className="num">{t("training.score")}</th><th>{t("training.certificate")}</th>
            {self && <th className="num">{t("training.feedback")}</th>}</tr></thead>
          <tbody>{d.trainings.map((e) => { const x = e.participants[0]; return (
            <tr key={e.id}>
              <td data-label={t("training.title")}>{e.title}<div className="muted small">{e.provider}</div></td>
              <td data-label={t("training.dates")}>{date(e.startDate)} – {date(e.endDate)}</td>
              <td data-label={t("training.result")}>{e.state === "Scheduled" ? t("training.states.Scheduled") : <ObjectStatus tone={TONE[x?.result ?? ""] ?? "neutral"}>{t(`training.results.${x?.result}`)}</ObjectStatus>}</td>
              <td data-label={t("training.score")} className="num">{x?.score ?? "—"}</td>
              <td data-label={t("training.certificate")} className="mono small">{x?.certificate ?? "—"}</td>
              {self && <td data-label={t("training.feedback")} className="num">{x?.feedback ?? (e.state === "Completed" && x?.result !== "Absent" && can(me, "hr.self.apply")
                ? <button className="link-button" onClick={() => { evaluate.reset(); setRating(e.id); }}>{t("training.evaluate")}</button> : "—")}</td>}
            </tr>); })}</tbody>
        </table>
      ) : <div className="empty">{t("training.noHistory")}</div>}
      {d.commitments.length > 0 && <>
        <h3>{t("training.tabs.commitments")}</h3>
        <table className="table responsive">
          <thead><tr><th>{t("training.program")}</th><th>{t("training.service")}</th><th className="num">{t("training.owedToday")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{d.commitments.map((c) => (
            <tr key={c.id}>
              <td data-label={t("training.program")}>{c.program}<div className="muted small">{c.level} · {c.institution}</div></td>
              <td data-label={t("training.service")}>{t("training.served", { served: c.monthsServed, months: c.serviceMonths })} · {t("training.until", { date: date(c.serviceEnds) })}</td>
              <td data-label={t("training.owedToday")} className="num">{c.status === "Approved" ? formatMoney(c.outstandingToday) : "—"}</td>
              <td data-label={t("fields.status")}>{t(`training.commitmentStates.${c.status}`)}</td>
            </tr>
          ))}</tbody>
        </table>
      </>}
      <RatingDialog open={!!rating} title={t("training.evaluate")} hint={t("training.feedbackHint")} busy={evaluate.isPending} error={evaluate.isError ? evaluate.error.message : null}
        onClose={() => setRating(null)} onSave={(r, note) => evaluate.mutate({ rating: r, note })} />
    </>
  );
}

/** Self-service: my trainings, evaluating them, and my commitments. */
export function MyTraining() {
  const { t } = useTranslation();
  return (
    <ListReport title={t("nav.myTraining")} tableTitle={t("nav.myTraining")}>
      <EmployeeTraining self />
    </ListReport>
  );
}
