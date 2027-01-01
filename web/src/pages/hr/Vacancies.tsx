import { useMemo, useState, type FormEvent } from "react";
import { stateSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type SalaryGradeDto, type VacancyDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone } from "../../ui/fiori";
import { BranchOptions } from "./BranchOffices";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";
import { FormRule } from "../../app/FormCheck";

const TONE: Record<string, Tone> = { Draft: "critical", Open: "information", Closed: "critical", Awarded: "positive", Cancelled: "neutral" };
const DEFAULT_CRITERIA = [{ name: "Written test", weight: "40" }, { name: "Interview", weight: "30" }, { name: "Experience", weight: "15" }, { name: "Last appraisal", weight: "15" }];

/** Internal vacancies filled by promotion competition: announced, applied for, scored on weighted criteria, ranked, awarded as a promotion. */
export function Vacancies() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [state, setState] = useState("");
  const [creating, setCreating] = useState(false);
  // Announcing anew, editing a draft (same number), or announcing a withdrawn one again (a new number that shows what it replaces).
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; v: VacancyDto } | null>(null);
  const was = basis?.v;
  const [criteria, setCriteria] = useState(DEFAULT_CRITERIA);
  const [openId, setOpenId] = useState<string | null>(null);
  const [applicant, setApplicant] = useState("");
  const [scoring, setScoring] = useState<string | null>(null);
  const [rejecting, setRejecting] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.vacancies");
  const list = useQuery({ queryKey: ["vacancies", company?.id], queryFn: () => api<VacancyDto[]>(`/api/hr/vacancies?companyId=${company!.id}`), enabled: !!company });
  const grades = useQuery({ queryKey: ["salary-grades", company?.id], queryFn: () => api<SalaryGradeDto[]>(`/api/payroll/salary-grades?companyId=${company!.id}`),
    enabled: !!company && creating && can(me, "payroll.structures.read") });
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ["vacancies"] });
  const announce = useMutation({ mutationFn: (body: object) => (basis?.mode === "edit" ? put<VacancyDto>(`/api/hr/vacancies/${basis.v.id}`, body)
    : post<VacancyDto>("/api/hr/vacancies", basis?.mode === "amend" ? { ...body, amendedFromId: basis.v.id } : body)),
    onSuccess: (v) => { setCreating(false); setOpenId(v.id); setNotice(t("vacancies.announced", { number: v.number })); refresh(); } });
  const act = useMutation({ mutationFn: ({ path, body }: { path: string; body?: object }) => post<VacancyDto>(`/api/hr/vacancies/${openId}/${path}`, body),
    onSuccess: (v) => { setApplicant(""); refresh(); if (v.state === "Awarded") setNotice(t("vacancies.awarded", { number: v.promotionNumber })); } });
  const score = useMutation({ mutationFn: ({ employeeId, scores }: { employeeId: string; scores: Record<string, number> }) =>
    put<VacancyDto>(`/api/hr/vacancies/${openId}/applicants/${employeeId}/scores`, { scores }), onSuccess: () => { setScoring(null); refresh(); } });
  const rows = useMemo(() => (list.data ?? []).filter((v) => !state || v.state === state), [list.data, state]);
  const v = list.data?.find((x) => x.id === openId) ?? null;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const weightTotal = criteria.reduce((a, c) => a + Number(c.weight || 0), 0);

  const startForm = (from?: { mode: "edit" | "amend"; v: VacancyDto }) => {
    announce.reset();
    setBasis(from ?? null);
    setCriteria(from ? from.v.criteria.map((c) => ({ name: c.name, weight: String(c.weight) })) : DEFAULT_CRITERIA);
    setOpenId(null);
    setCreating(true);
  };
  const onAnnounce = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    announce.mutate({
      companyId: company.id, date: f.get("date") || null, designation: f.get("designation"), department: f.get("department"), location: f.get("location") || null,
      gradeId: f.get("gradeId") || null, positions: Number(f.get("positions")), closingDate: f.get("closingDate"), passMark: Number(f.get("passMark")),
      requirements: f.get("requirements") || null, criteria: criteria.filter((c) => c.name.trim()).map((c) => ({ name: c.name.trim(), weight: Number(c.weight) })),
    });
  };
  const onScore = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    score.mutate({ employeeId: scoring!, scores: Object.fromEntries((v?.criteria ?? []).map((c) => [c.name, Number(f.get(`c-${c.name}`) || 0)])) });
  };

  return (
    <>
      <ListReport title={t("nav.vacancies")}
        filters={<FilterBar><FilterField label={t("fields.status")}><select value={state} onChange={(e) => setState(e.target.value)}><option value="">{t("ui.all")}</option>
          {Object.keys(TONE).map((s) => <option key={s} value={s}>{t(`vacancies.states.${s}`)}</option>)}</select></FilterField></FilterBar>}
        messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        tableTitle={t("nav.vacancies")} count={rows.length}
        toolbar={may.create && <button onClick={() => startForm()}>{t("vacancies.announce")}</button>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("jobs.designation")}</th><th>{t("jobs.department")}</th><th>{t("scale.grade")}</th><th className="num">{t("vacancies.positions")}</th>
              <th>{t("vacancies.closes")}</th><th className="num">{t("vacancies.applicants")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => setOpenId(x.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}<AmendmentTag doc={x} /></td>
                <td data-label={t("jobs.designation")}>{x.designation}</td>
                <td data-label={t("jobs.department")}>{x.department}{x.location && <span className="muted small"> · {x.location}</span>}</td>
                <td data-label={t("scale.grade")}>{x.gradeCode ?? "—"}</td>
                <td data-label={t("vacancies.positions")} className="num">{x.positions}</td>
                <td data-label={t("vacancies.closes")}>{date(x.closingDate)}</td>
                <td data-label={t("vacancies.applicants")} className="num">{x.applicantCount}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.state] ?? "neutral"}>{t(`vacancies.states.${x.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={creating} wide title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t("vacancies.announce")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="vacancy-form" disabled={announce.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="vacancy-form" className="dialog-form" onSubmit={onAnnounce} key={was ? `${basis?.mode}-${was.id}` : "new"}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <FormRule ok={weightTotal === 100} message={t("formCheck.weights", { total: weightTotal })} />
          <div className="form-columns">
            <label>{t("jobs.designation")}<span className="required" aria-hidden>*</span><input name="designation" maxLength={140} required defaultValue={was?.designation ?? ""} /></label>
            <label>{t("jobs.department")}<span className="required" aria-hidden>*</span><input name="department" maxLength={140} required defaultValue={was?.department ?? ""} /></label>
            <label>{t("jobs.location")}<input list="branch-offices" name="location" maxLength={140} defaultValue={was?.location ?? ""} /><BranchOptions /></label>
            <label>{t("scale.grade")}<select name="gradeId" defaultValue={was?.gradeId ?? ""}><option value="">—</option>
              {grades.data?.filter((g) => g.isActive).map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}</select></label>
            <label>{t("vacancies.positions")}<span className="required" aria-hidden>*</span><input type="number" name="positions" min={1} max={100} defaultValue={was?.positions ?? 1} required /></label>
            <label>{t("vacancies.announcedOn")}<DateField name="date" defaultValue={was?.date ?? todayIso()} /></label>
            <label>{t("vacancies.closes")}<span className="required" aria-hidden>*</span><DateField name="closingDate" required defaultValue={was?.closingDate} /></label>
            <label>{t("vacancies.passMark")}<span className="required" aria-hidden>*</span><input type="number" name="passMark" min={0} max={100} defaultValue={was?.passMark ?? 60} required /></label>
          </div>
          <label>{t("vacancies.requirements")}<textarea name="requirements" rows={2} maxLength={2000} defaultValue={was?.requirements ?? ""} /></label>
          <h3>{t("vacancies.criteria")} <span className={`small ${weightTotal === 100 ? "muted" : "neg"}`}>({t("vacancies.weightTotal", { total: weightTotal })})</span></h3>
          {criteria.map((c, i) => (
            <div className="inline-fields" key={i}>
              <input value={c.name} onChange={(e) => setCriteria(criteria.map((x, j) => (j === i ? { ...x, name: e.target.value } : x)))} placeholder={t("vacancies.criterion")} aria-label={t("vacancies.criterion")} />
              <input type="number" min={1} max={100} value={c.weight} onChange={(e) => setCriteria(criteria.map((x, j) => (j === i ? { ...x, weight: e.target.value } : x)))} aria-label={t("vacancies.weight")} style={{ width: 90 }} />
              <button type="button" className="link-button" onClick={() => setCriteria(criteria.filter((_, j) => j !== i))}>{t("ui.remove")}</button>
            </div>
          ))}
          <div><button type="button" className="secondary" onClick={() => setCriteria([...criteria, { name: "", weight: "" }])}>{t("ui.add")}</button></div>
          {announce.isError && <MessageStrip tone="negative">{announce.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={v ? stateSteps(t, [t("status.Draft"), t("steps.open"), t("steps.evaluated"), t("steps.awarded")], v.state, { Draft: 0, Open: 1, Closed: 2, Awarded: 3, Cancelled: 1 }, { Cancelled: "status.Cancelled" }) : undefined} open={!!v} wide title={v ? `${v.number} · ${v.designation}` : ""} onClose={() => { setOpenId(null); act.reset(); }}
        footer={v && <>
          <LifecycleActions doc={v} canWrite={may.create} open={(mode) => startForm({ mode, v })} deletePath={`/api/hr/vacancies/${v.id}`}
            onDeleted={() => { setOpenId(null); refresh(); }} />
          <Link to="/print/vacancy/$id" params={{ id: v.id }} className="button secondary">{t(v.state === "Draft" || v.state === "Open" ? "vacancies.printNotice" : "vacancies.printRanking")}</Link>
          {may.edit && v.state === "Draft" && <button onClick={() => act.mutate({ path: "open" })}>{t("vacancies.open")}</button>}
          {may.edit && v.state === "Open" && <button onClick={() => act.mutate({ path: "close" })}>{t("vacancies.close")}</button>}
          {may.edit && v.state === "Closed" && <button onClick={() => act.mutate({ path: "award", body: {} })}>{t("vacancies.award")}</button>}
          <More>{may.cancel && (v.state === "Open" || v.state === "Closed") &&
            <button data-confirm={t("vacancies.confirmCancel")} className="secondary" onClick={() => act.mutate({ path: "cancel" })}>{t("vacancies.cancel")}</button>}</More>
        </>}>
        {v && <>
          <AmendmentNotes doc={v} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <p className="small">{v.department}{v.location && ` · ${v.location}`}{v.gradeCode && ` · ${t("scale.grade")} ${v.gradeCode}`} · {t("vacancies.positionsCount", { count: v.positions })}
            · {t("vacancies.closesOn", { date: date(v.closingDate) })} · {t("vacancies.passMark")} {v.passMark}</p>
          {v.requirements && <p className="muted small">{v.requirements}</p>}
          {v.promotionNumber && <MessageStrip tone="positive">{t("vacancies.promotionLink", { number: v.promotionNumber })} <Link to="/hr/job-changes">{t("nav.jobChanges")}</Link></MessageStrip>}
          {may.edit && v.state === "Open" && (
            <div className="inline-fields">
              <SearchSelect value={applicant} onChange={(e) => setApplicant(e.target.value)} aria-label={t("vacancies.register")}><option value="">{t("vacancies.register")}…</option>
                {employees.data?.filter((e) => e.status === "Active" && !v.applicants.some((a) => a.employeeId === e.id)).map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}</SearchSelect>
              <button className="secondary" disabled={!applicant || act.isPending} onClick={() => act.mutate({ path: "applicants", body: { employeeId: applicant } })}>{t("ui.add")}</button>
            </div>
          )}
          <table className="table responsive">
            <thead><tr><th className="num">{t("vacancies.rank")}</th><th>{t("fields.employee")}</th><th>{t("vacancies.from")}</th>
              {v.criteria.map((c) => <th key={c.name} className="num">{c.name} <span className="muted small">/{c.weight}</span></th>)}<th className="num">{t("vacancies.total")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{v.applicants.map((a) => (
              <tr key={a.employeeId} className={a.status === "Rejected" ? "muted" : undefined}>
                <td data-label={t("vacancies.rank")} className="num">{a.rank ?? "—"}</td>
                <td data-label={t("fields.employee")}>{a.employeeName}{a.selfApplied && <span className="muted small"> · {t("vacancies.self")}</span>}</td>
                <td data-label={t("vacancies.from")}>{a.currentDesignation ?? "—"}{a.currentGradeCode && <span className="muted small"> · {a.currentGradeCode}</span>}</td>
                {v.criteria.map((c) => <td key={c.name} data-label={c.name} className="num">{a.scores[c.name] ?? "—"}</td>)}
                <td data-label={t("vacancies.total")} className="num strong">{a.total ?? "—"}</td>
                <td data-label={t("fields.status")}>{t(`vacancies.applicantStates.${a.status}`)}{a.rejectReason && <div className="muted small">{a.rejectReason}</div>}</td>
                <td className="actions">{may.edit && v.state === "Closed" && a.status !== "Rejected" && <>
                  <button className="link-button" onClick={() => { score.reset(); setScoring(a.employeeId); }}>{t("vacancies.score")}</button>
                  <button className="link-button" onClick={() => { act.reset(); setRejecting(a.employeeId); }}>{t("vacancies.reject")}</button>
                </>}</td>
              </tr>
            ))}</tbody>
          </table>
          {v.applicants.length === 0 && <div className="empty">{t("vacancies.noApplicants")}</div>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <Dialog open={!!rejecting} title={t("vacancies.reject")} onClose={() => setRejecting(null)}
        footer={<><button type="submit" form="reject-form" disabled={act.isPending}>{t("vacancies.reject")}</button><button className="secondary" onClick={() => setRejecting(null)}>{t("common.cancel")}</button></>}>
        <form id="reject-form" className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          act.mutate({ path: `applicants/${rejecting}/reject`, body: { reason: new FormData(e.currentTarget).get("reason") } }, { onSuccess: () => setRejecting(null) });
        }}>
          <p className="small">{v?.applicants.find((a) => a.employeeId === rejecting)?.employeeName}</p>
          <label>{t("vacancies.rejectReason")}<span className="required" aria-hidden>*</span><textarea name="reason" rows={2} maxLength={500} required /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!scoring} title={t("vacancies.score")} onClose={() => setScoring(null)}
        footer={<><button type="submit" form="score-form" disabled={score.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setScoring(null)}>{t("common.cancel")}</button></>}>
        <form id="score-form" className="dialog-form" onSubmit={onScore} key={scoring ?? ""}>
          <p className="small">{v?.applicants.find((a) => a.employeeId === scoring)?.employeeName}</p>
          {v?.criteria.map((c) => (
            <label key={c.name}>{c.name} <span className="muted small">(0–{c.weight})</span>
              <input type="number" name={`c-${c.name}`} min={0} max={c.weight} step="0.5" required defaultValue={v.applicants.find((a) => a.employeeId === scoring)?.scores[c.name] ?? ""} /></label>
          ))}
          {score.isError && <MessageStrip tone="negative">{score.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}

/** Self-service: internal vacancies open now; apply for one, see what came of my applications. */
export function MyVacancies() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const list = useQuery({ queryKey: ["my-vacancies"], queryFn: () => api<VacancyDto[]>("/api/hr/me/vacancies") });
  const apply = useMutation({ mutationFn: (id: string) => post<VacancyDto>(`/api/hr/me/vacancies/${id}/apply`), onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["my-vacancies"] }) });
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  return (
    <ListReport title={t("nav.myVacancies")} tableTitle={t("nav.myVacancies")} count={list.data?.length}
      messages={<>{list.isError && <MessageStrip tone="negative">{list.error.message}</MessageStrip>}{apply.isError && <MessageStrip tone="negative">{apply.error.message}</MessageStrip>}</>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("jobs.designation")}</th><th>{t("jobs.department")}</th><th>{t("vacancies.closes")}</th><th>{t("vacancies.requirements")}</th><th>{t("fields.status")}</th><th /></tr></thead>
          <tbody>{list.data.map((v) => {
            const mine = v.applicants[0];
            return (
              <tr key={v.id}>
                <td data-label={t("jobs.designation")}>{v.designation}{v.gradeCode && <span className="muted small"> · {t("scale.grade")} {v.gradeCode}</span>}</td>
                <td data-label={t("jobs.department")}>{v.department}</td>
                <td data-label={t("vacancies.closes")}>{date(v.closingDate)}</td>
                <td data-label={t("vacancies.requirements")} className="small">{v.requirements ?? "—"}</td>
                <td data-label={t("fields.status")}>{mine ? t(`vacancies.applicantStates.${mine.status}`) : t(`vacancies.states.${v.state}`)}</td>
                <td className="actions">{!mine && v.state === "Open" && <button className="secondary" onClick={() => apply.mutate(v.id)} disabled={apply.isPending}>{t("vacancies.apply")}</button>}</td>
              </tr>
            );
          })}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("vacancies.noneOpen")}</div>}
    </ListReport>
  );
}
