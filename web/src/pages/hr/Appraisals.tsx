import { useMemo, useState, type FormEvent } from "react";
import { stateSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type AppraisalDto, type AppraisalTemplateDto, type ImprovementAreaDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

const TONE: Record<AppraisalDto["state"], Tone> = { Open: "critical", SelfAssessed: "information", Reviewed: "positive", Cancelled: "neutral" };

/** Scores per criterion: the employee's own (self) or the reviewer's, each from 0 to the criterion's weight. */
function ScoreForm({ appraisal, side, id, onSubmit, children }: {
  appraisal: AppraisalDto; side: "self" | "reviewer"; id: string; onSubmit: (scores: Record<string, number>, f: FormData) => void; children?: React.ReactNode;
}) {
  const { t } = useTranslation();
  const [scores, setScores] = useState<Record<string, string>>(() =>
    Object.fromEntries(appraisal.scores.map((s) => [s.name, String((side === "self" ? s.self : s.reviewer) ?? (side === "reviewer" ? s.self ?? "" : ""))])));
  const total = Object.values(scores).reduce((a, v) => a + Number(v || 0), 0);
  return (
    <form id={id} className="dialog-form" onSubmit={(e: FormEvent<HTMLFormElement>) => {
      e.preventDefault();
      onSubmit(Object.fromEntries(Object.entries(scores).map(([k, v]) => [k, Number(v)])), new FormData(e.currentTarget));
    }}>
      <table className="table">
        <thead><tr><th>{t("appraisals.criterion")}</th><th className="num">{t("appraisals.weight")}</th>
          {side === "reviewer" && <th className="num">{t("appraisals.self")}</th>}<th className="num">{t("appraisals.score")}</th></tr></thead>
        <tbody>{appraisal.scores.map((s) => (
          <tr key={s.name}><td>{s.name}</td><td className="num">{s.weight}</td>
            {side === "reviewer" && <td className="num muted">{s.self ?? "—"}</td>}
            <td className="num"><input aria-label={s.name} className="num" type="number" min={0} max={s.weight} step="0.5" required value={scores[s.name] ?? ""}
              onChange={(e) => setScores((x) => ({ ...x, [s.name]: e.target.value }))} /></td></tr>
        ))}</tbody>
        <tfoot><tr><td colSpan={side === "reviewer" ? 3 : 2}>{t("common.total")}</td><td className="num strong">{total} / 100</td></tr></tfoot>
      </table>
      {children}
    </form>
  );
}

function AppraisalFields({ a }: { a: AppraisalDto }) {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  return (
    <Fields items={[
      { label: t("fields.status"), value: <ObjectStatus tone={TONE[a.state]}>{t(`appraisals.states.${a.state}`)}</ObjectStatus> },
      { label: t("appraisals.period"), value: `${date(a.periodFrom)} – ${date(a.periodTo)}` },
      { label: t("appraisals.template"), value: a.templateName },
      { label: t("appraisals.reviewer"), value: a.reviewer ?? t("appraisals.anyReviewer") },
      { label: t("appraisals.selfTotal"), value: a.selfTotal ?? "—" },
      { label: t("appraisals.reflection"), value: a.reflection, hidden: !a.reflection },
      { label: t("appraisals.result"), value: a.total != null ? <strong>{a.total} / 100 · {t(`appraisals.ratings.${a.rating}`)}</strong> : "—" },
      { label: t("appraisals.improve"), value: a.improvementAreas.join(", "), hidden: !a.improvementAreas.length },
      { label: t("appraisals.comment"), value: a.reviewerComment, hidden: !a.reviewerComment },
      { label: t("appraisals.reviewedBy"), value: a.reviewedBy, hidden: !a.reviewedBy },
    ]} />
  );
}

/** Appraisals: templates with weighted criteria, appraisals opened by HR, the employee's self assessment and the reviewer's review. */
export function Appraisals() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [state, setState] = useState("");
  const [opening, setOpening] = useState(false);
  // Opening anew, changing an open appraisal (same number) before the employee has assessed themselves, or opening a cancelled one again under a new number.
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; a: AppraisalDto } | null>(null);
  const was = basis?.a;
  const [openId, setOpenId] = useState<string | null>(null);
  const [mode, setMode] = useState<"self" | "review" | null>(null);
  const [areasChosen, setAreasChosen] = useState<string[]>([]);
  const [setup, setSetup] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.appraisals");
  const list = useQuery({ queryKey: ["appraisals", company?.id], queryFn: () => api<AppraisalDto[]>(`/api/hr/appraisals?companyId=${company!.id}`), enabled: !!company });
  const templates = useQuery({ queryKey: ["appraisal-templates", company?.id],
    queryFn: () => api<AppraisalTemplateDto[]>(`/api/hr/appraisal-templates?companyId=${company!.id}`), enabled: !!company });
  const areas = useQuery({ queryKey: ["improvement-areas", company?.id],
    queryFn: () => api<ImprovementAreaDto[]>(`/api/hr/improvement-areas?companyId=${company!.id}`), enabled: !!company });
  const done = (a: AppraisalDto) => { setMode(null); setNotice(`${a.number}: ${t(`appraisals.states.${a.state}`)}`); void queryClient.invalidateQueries({ queryKey: ["appraisals"] }); };
  const open = useMutation({ mutationFn: (body: object) => (basis?.mode === "edit" ? put<AppraisalDto>(`/api/hr/appraisals/${basis.a.id}`, body)
    : post<AppraisalDto>("/api/hr/appraisals", basis?.mode === "amend" ? { ...body, amendedFromId: basis.a.id } : body)), onSuccess: (a) => { setOpening(false); done(a); } });
  const assess = useMutation({ mutationFn: (body: object) => put<AppraisalDto>(`/api/hr/appraisals/${openId}/self`, body), onSuccess: done });
  const review = useMutation({ mutationFn: (body: object) => post<AppraisalDto>(`/api/hr/appraisals/${openId}/review`, body), onSuccess: done });
  const cancel = useMutation({ mutationFn: () => post<AppraisalDto>(`/api/hr/appraisals/${openId}/cancel`), onSuccess: done });
  const saveTemplate = useMutation({ mutationFn: (body: object) => post<AppraisalTemplateDto>("/api/hr/appraisal-templates", { companyId: company!.id, template: body }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["appraisal-templates"] }) });
  const saveArea = useMutation({ mutationFn: (name: string) => post<ImprovementAreaDto>("/api/hr/improvement-areas", { companyId: company!.id, name }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["improvement-areas"] }) });
  const rows = useMemo(() => (list.data ?? []).filter((a) => !state || a.state === state), [list.data, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const a = list.data?.find((x) => x.id === openId);
  const error = assess.error ?? review.error ?? cancel.error;
  const startForm = (from?: { mode: "edit" | "amend"; a: AppraisalDto }) => { open.reset(); setBasis(from ?? null); setOpenId(null); setMode(null); setOpening(true); };

  return (
    <>
      <ListReport
        title={t("nav.appraisals")}
        filters={<FilterBar><FilterField label={t("fields.status")}>
          <select value={state} onChange={(e) => setState(e.target.value)}><option value="">{t("ui.all")}</option>
            {(Object.keys(TONE) as AppraisalDto["state"][]).map((s) => <option key={s} value={s}>{t(`appraisals.states.${s}`)}</option>)}</select>
        </FilterField></FilterBar>}
        messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        tableTitle={t("nav.appraisals")}
        count={rows.length}
        toolbar={<>
          {may.create && <button onClick={() => startForm()} disabled={!templates.data?.length}>{t("appraisals.open")}</button>}
          <button className="secondary" onClick={() => setSetup(true)}>{t("appraisals.setup")}</button>
        </>}
      >
        {!templates.data?.length && !templates.isPending && <MessageStrip tone="information">{t("appraisals.setUpFirst")}</MessageStrip>}
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("appraisals.period")}</th><th className="num">{t("appraisals.selfTotal")}</th>
              <th className="num">{t("appraisals.result")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => { setMode(null); setOpenId(x.id); }} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}<AmendmentTag doc={x} /></td>
                <td data-label={t("fields.employee")}>{x.employeeName}</td>
                <td data-label={t("appraisals.period")}>{date(x.periodFrom)} – {date(x.periodTo)}</td>
                <td data-label={t("appraisals.selfTotal")} className="num">{x.selfTotal ?? "—"}</td>
                <td data-label={t("appraisals.result")} className="num">{x.total != null ? `${x.total} · ${t(`appraisals.ratings.${x.rating}`)}` : "—"}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.state]}>{t(`appraisals.states.${x.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={opening} title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t("appraisals.open")} onClose={() => setOpening(false)}
        footer={<><button type="submit" form="appraisal-open" disabled={open.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setOpening(false)}>{t("common.cancel")}</button></>}>
        <form id="appraisal-open" className="dialog-form" key={was ? `${basis?.mode}-${was.id}` : "new"} onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          open.mutate({ employeeId: f.get("employeeId"), templateId: f.get("templateId"), periodFrom: f.get("periodFrom"), periodTo: f.get("periodTo"), reviewer: f.get("reviewer") || null });
        }}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <SearchSelect name="employeeId" required defaultValue={was?.employeeId ?? ""}><option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active" || x.id === was?.employeeId).map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</SearchSelect>
          </label>
          <label>{t("appraisals.template")}<span className="required" aria-hidden>*</span>
            <select name="templateId" required defaultValue={templates.data?.find((x) => x.name === was?.templateName)?.id ?? ""}><option value="" disabled>—</option>
              {templates.data?.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select>
          </label>
          <label>{t("appraisals.periodFrom")}<span className="required" aria-hidden>*</span><DateField name="periodFrom" required defaultValue={was?.periodFrom} /></label>
          <label>{t("appraisals.periodTo")}<span className="required" aria-hidden>*</span><DateField name="periodTo" required defaultValue={was?.periodTo} /></label>
          <label>{t("appraisals.reviewer")}<input name="reviewer" placeholder={t("appraisals.reviewerHint")} maxLength={140} defaultValue={was?.reviewer ?? ""} /></label>
          {open.isError && <MessageStrip tone="negative">{open.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={a ? stateSteps(t, [t("steps.open"), t("steps.selfAssessed"), t("steps.reviewed")], a.state, { Open: 0, SelfAssessed: 1, Reviewed: 2, Cancelled: 0 }, { Cancelled: "status.Cancelled" }) : undefined} open={!!a} title={a ? `${a.number} · ${a.employeeName}` : ""} onClose={() => { setOpenId(null); setMode(null); }}
        footer={a && <>
          {!mode && <LifecycleActions doc={a} canWrite={may.create} canEdit={a.status !== "Draft" || !a.selfAssessedAt} open={(m) => startForm({ mode: m, a })}
            deletePath={`/api/hr/appraisals/${a.id}`} onDeleted={() => { setOpenId(null); void queryClient.invalidateQueries({ queryKey: ["appraisals"] }); }} />}
          {mode === "self" && <button type="submit" form="appraisal-self" disabled={assess.isPending}>{t("common.save")}</button>}
          {mode === "review" && <button type="submit" form="appraisal-review" disabled={review.isPending}>{t("appraisals.finishReview")}</button>}
          {!mode && a.status === "Draft" && may.edit && <button className="secondary" onClick={() => setMode("self")}>{t("appraisals.enterSelf")}</button>}
          {!mode && a.status === "Draft" && can(me, "hr.appraisals.review") && <button onClick={() => { setAreasChosen([]); setMode("review"); }}>{t("appraisals.review")}</button>}
          <More>{!mode && a.status !== "Cancelled" && may.cancel && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => cancel.mutate()} disabled={cancel.isPending}>{t("cancelDoc.appraisal")}</button>}</More>
          {mode && <button className="secondary" onClick={() => setMode(null)}>{t("common.back")}</button>}
        </>}>
        {a && !mode && <AmendmentNotes doc={a} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />}
        {a && (mode === "self"
          ? <ScoreForm appraisal={a} side="self" id="appraisal-self" onSubmit={(scores, f) => assess.mutate({ scores, reflection: f.get("reflection") || null })}>
              <label>{t("appraisals.reflection")}<textarea name="reflection" rows={3} maxLength={2000} defaultValue={a.reflection ?? ""} /></label>
            </ScoreForm>
          : mode === "review"
            ? <ScoreForm appraisal={a} side="reviewer" id="appraisal-review" onSubmit={(scores, f) => review.mutate({ scores, improvementAreas: areasChosen, comment: f.get("comment") || null })}>
                {a.reflection && <p className="muted small">{t("appraisals.reflection")}: {a.reflection}</p>}
                <fieldset><legend>{t("appraisals.improve")}</legend>
                  {areas.data?.map((x) => <label key={x.id} className="check"><input type="checkbox" checked={areasChosen.includes(x.name)}
                    onChange={(e) => setAreasChosen((c) => e.target.checked ? [...c, x.name] : c.filter((n) => n !== x.name))} /> {x.name}</label>)}
                </fieldset>
                <label>{t("appraisals.comment")}<textarea name="comment" rows={3} maxLength={2000} /></label>
              </ScoreForm>
            : <AppraisalFields a={a} />)}
        {error && <MessageStrip tone="negative">{error.message}</MessageStrip>}
      </Dialog>

      <Dialog open={setup} title={t("appraisals.setup")} onClose={() => setSetup(false)}
        footer={<button className="secondary" onClick={() => setSetup(false)}>{t("common.close")}</button>}>
        <h3>{t("appraisals.templates")}</h3>
        <ul className="help-list">{templates.data?.map((x) => (
          <li key={x.id}><strong>{x.name}</strong> <span className="muted small">{x.criteria.map((c) => `${c.name} ${c.weight}%`).join(" · ")}</span></li>
        ))}</ul>
        {may.create && <form className="dialog-form" onSubmit={(e) => {
          e.preventDefault();
          const form = e.currentTarget;
          const f = new FormData(form);
          const criteria = String(f.get("criteria")).split("\n").map((l) => l.trim()).filter(Boolean).map((l) => {
            const m = /^(.*?)[\s:,]+(\d+(?:\.\d+)?)\s*%?$/.exec(l);
            return { name: (m?.[1] ?? l).trim(), weight: Number(m?.[2] ?? 0) };
          });
          saveTemplate.mutate({ name: f.get("name"), criteria }, { onSuccess: () => form.reset() });
        }}>
          <label>{t("fields.name")}<input name="name" maxLength={140} required /></label>
          <label>{t("appraisals.criteriaLines")}<textarea name="criteria" rows={4} required placeholder={"Quality of work 50\nAttendance 30\nTeamwork 20"} /></label>
          <div><button type="submit" disabled={saveTemplate.isPending}>{t("appraisals.addTemplate")}</button></div>
          {saveTemplate.isError && <MessageStrip tone="negative">{saveTemplate.error.message}</MessageStrip>}
        </form>}
        <h3>{t("appraisals.areas")}</h3>
        <p className="muted small">{areas.data?.map((x) => x.name).join(" · ") || "—"}</p>
        {may.create && <form className="inline-form" onSubmit={(e) => {
          e.preventDefault();
          const input = e.currentTarget.elements.namedItem("area") as HTMLInputElement;
          saveArea.mutate(input.value, { onSuccess: () => { input.value = ""; } });
        }}>
          <input name="area" aria-label={t("appraisals.areas")} maxLength={140} required /><button type="submit" className="secondary" disabled={saveArea.isPending}>{t("appraisals.addArea")}</button>
          {saveArea.isError && <span className="error">{saveArea.error.message}</span>}
        </form>}
      </Dialog>
    </>
  );
}

/** Self-service: my appraisals, and my self assessment on an open one. */
export function MyAppraisals() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [openId, setOpenId] = useState<string | null>(null);
  const [assessing, setAssessing] = useState(false);
  const mine = useQuery({ queryKey: ["my-appraisals"], queryFn: () => api<AppraisalDto[]>("/api/hr/me/appraisals") });
  const assess = useMutation({ mutationFn: (body: object) => put<AppraisalDto>(`/api/hr/me/appraisals/${openId}/self`, body),
    onSuccess: () => { setAssessing(false); void queryClient.invalidateQueries({ queryKey: ["my-appraisals"] }); } });
  const a = mine.data?.find((x) => x.id === openId);
  return (
    <>
      <ListReport title={t("nav.myAppraisals")} tableTitle={t("nav.myAppraisals")} count={mine.data?.length ?? 0}
        messages={mine.isError && <MessageStrip tone="negative">{mine.error.message}</MessageStrip>}>
        {mine.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("appraisals.period")}</th><th className="num">{t("appraisals.result")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{mine.data.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => { setAssessing(false); setOpenId(x.id); }} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td className="mono">{x.number}</td><td>{x.templateName}</td>
                <td className="num">{x.total != null ? `${x.total} · ${t(`appraisals.ratings.${x.rating}`)}` : "—"}</td>
                <td><ObjectStatus tone={TONE[x.state]}>{t(`appraisals.states.${x.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{mine.isPending ? t("common.loading") : t("appraisals.noneYet")}</div>}
      </ListReport>
      <Dialog open={!!a} title={a?.number ?? ""} onClose={() => setOpenId(null)}
        footer={a && <>
          {assessing && <button type="submit" form="my-self" disabled={assess.isPending}>{t("common.save")}</button>}
          {!assessing && a.status === "Draft" && <button onClick={() => setAssessing(true)}>{t(a.selfAssessedAt ? "appraisals.changeSelf" : "appraisals.assessMyself")}</button>}
          <button className="secondary" onClick={() => (assessing ? setAssessing(false) : setOpenId(null))}>{t(assessing ? "common.back" : "common.close")}</button>
        </>}>
        {a && (assessing
          ? <ScoreForm appraisal={a} side="self" id="my-self" onSubmit={(scores, f) => assess.mutate({ scores, reflection: f.get("reflection") || null })}>
              <label>{t("appraisals.reflection")}<textarea name="reflection" rows={3} maxLength={2000} defaultValue={a.reflection ?? ""} /></label>
            </ScoreForm>
          : <AppraisalFields a={a} />)}
        {assess.isError && <MessageStrip tone="negative">{assess.error.message}</MessageStrip>}
      </Dialog>
    </>
  );
}
