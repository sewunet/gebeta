import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatAmount, formatMoney, todayIso } from "../../lib/ethiopian";
import { rightsOn, type SalaryGradeDto, type ScaleChangeDto, type ScalePlacementDto } from "../../lib/types";
import { Dialog, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";

/** The salary scale: job grades by rank, each step's monthly salary; a revision applied to everyone placed on it from a date. */
export function SalaryScale() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<SalaryGradeDto | "new" | null>(null);
  const [steps, setSteps] = useState<string[]>([]);
  const [applying, setApplying] = useState(false);
  const [result, setResult] = useState<ScaleChangeDto | null>(null);
  const [increasing, setIncreasing] = useState(false);
  const [increaseFrom, setIncreaseFrom] = useState(todayIso());
  const [gradeFilter, setGradeFilter] = useState("");
  const [picked, setPicked] = useState<Set<string>>(new Set());
  const may = rightsOn(me, "payroll.scale");
  const placements = useQuery({ queryKey: ["scale-placements", company?.id, increaseFrom],
    queryFn: () => api<ScalePlacementDto[]>(`/api/payroll/salary-grades/placements?companyId=${company!.id}&asOf=${increaseFrom}`), enabled: !!company && increasing });
  const shown = useMemo(() => (placements.data ?? []).filter((p) => !gradeFilter || p.gradeId === gradeFilter), [placements.data, gradeFilter]);
  const eligible = shown.filter((p) => p.nextStepBase != null);
  const increase = useMutation({
    mutationFn: () => post<ScaleChangeDto>("/api/payroll/salary-grades/step-increase", { companyId: company!.id, fromDate: increaseFrom, employeeIds: [...picked] }),
    onSuccess: (r) => { setIncreasing(false); setResult(r); setPicked(new Set()); void queryClient.invalidateQueries({ queryKey: ["scale-placements"] }); },
  });
  const grades = useQuery({ queryKey: ["salary-grades", company?.id],
    queryFn: () => api<SalaryGradeDto[]>(`/api/payroll/salary-grades?companyId=${company!.id}`), enabled: !!company });
  const save = useMutation({
    mutationFn: (body: object) => editing === "new"
      ? post<SalaryGradeDto>("/api/payroll/salary-grades", { companyId: company!.id, grade: body })
      : put<SalaryGradeDto>(`/api/payroll/salary-grades/${(editing as SalaryGradeDto).id}`, body),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["salary-grades"] }); },
  });
  const apply = useMutation({
    mutationFn: (body: object) => post<ScaleChangeDto>("/api/payroll/salary-grades/apply", { companyId: company!.id, ...body }),
    onSuccess: (r) => { setApplying(false); setResult(r); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const list = grades.data ?? [];
  const width = Math.max(1, ...list.map((g) => g.steps.length));

  const open = (g: SalaryGradeDto | "new") => {
    save.reset();
    setEditing(g);
    setSteps(g === "new" ? ["", "", "", "", ""] : g.steps.map(String));
  };
  const spread = (percent: number) => setSteps((s) => s.map((v, i) => (i === 0 || !s[0] ? v : String(Math.round(Number(s[0]) * (1 + (percent / 100) * i))))));
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ code: f.get("code"), name: f.get("name"), rank: Number(f.get("rank")), isActive: editing === "new" || f.get("isActive") === "on",
      steps: steps.filter((v) => v !== "").map(Number) });
  };
  const onApply = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    apply.mutate({ fromDate: f.get("fromDate"), gradeId: f.get("gradeId") || null });
  };

  return (
    <>
      <ListReport title={t("nav.salaryScale")} tableTitle={t("scale.grades")} count={list.length}
        toolbar={(may.create || may.edit) && <>
        {may.create && <button onClick={() => open("new")}>{t("scale.newGrade")}</button>}
        {may.edit && <>
          <button className="secondary" onClick={() => { apply.reset(); setApplying(true); }} disabled={!list.length}>{t("scale.apply")}</button>
          <button className="secondary" onClick={() => { increase.reset(); setPicked(new Set()); setIncreasing(true); }} disabled={!list.length}>{t("scale.stepIncrease")}</button></>}
        </>}
        messages={result && (
          <MessageStrip tone="positive" onClose={() => setResult(null)}>
            {t("scale.applied", { count: result.changed.length, skipped: result.skipped.length })}
            {result.skipped.length > 0 && <ul className="small">{result.skipped.slice(0, 5).map((x) => <li key={x}>{x}</li>)}</ul>}
          </MessageStrip>
        )}>
        <p className="muted small">{t("scale.hint")}</p>
        {list.length ? (
          <table className="table responsive scale-table">
            <thead><tr><th>{t("scale.grade")}</th>{Array.from({ length: width }, (_, i) => <th key={i} className="num">{t("scale.stepShort", { step: i + 1 })}</th>)}</tr></thead>
            <tbody>{list.map((g) => (
              <tr key={g.id} className={may.edit ? "navigable" : undefined} onClick={() => may.edit && open(g)}>
                <td data-label={t("scale.grade")}><strong className="mono">{g.code}</strong> {g.name}
                  {!g.isActive && <> <ObjectStatus tone="neutral">{t("grades.inactive")}</ObjectStatus></>}</td>
                {Array.from({ length: width }, (_, i) => <td key={i} data-label={t("scale.stepShort", { step: i + 1 })} className="num">{g.steps[i] != null ? formatAmount(g.steps[i]) : ""}</td>)}
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{grades.isPending ? t("common.loading") : t("scale.empty")}</div>}
      </ListReport>

      <Dialog open={editing !== null} wide title={editing === "new" ? t("scale.newGrade") : editing ? `${editing.code} · ${editing.name}` : ""} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="grade-form" disabled={save.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        <form id="grade-form" className="dialog-form" onSubmit={onSave} key={editing === "new" ? "new" : editing?.id}>
          <label>{t("scale.code")}<span className="required" aria-hidden>*</span><input name="code" maxLength={20} required defaultValue={editing !== "new" ? editing?.code : ""} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" maxLength={140} required defaultValue={editing !== "new" ? editing?.name : ""} /></label>
          <label>{t("scale.rank")}<span className="required" aria-hidden>*</span>
            <input type="number" name="rank" min={1} max={1000} required defaultValue={editing !== "new" ? editing?.rank : list.length + 1} /></label>
          {editing !== "new" && <label className="check"><input type="checkbox" name="isActive" defaultChecked={editing?.isActive} /> {t("grades.active")}</label>}
          <h4>{t("scale.steps")}</h4>
          <div className="scale-steps">
            {steps.map((v, i) => (
              <label key={i}>{t("scale.stepShort", { step: i + 1 })}
                <input type="number" min={0.01} step="0.01" value={v} onChange={(e) => setSteps((s) => s.map((x, j) => (j === i ? e.target.value : x)))} required={i === 0} />
              </label>
            ))}
          </div>
          <div className="inline-fields">
            <button type="button" className="secondary" onClick={() => setSteps((s) => [...s, ""])} disabled={steps.length >= 30}>{t("scale.addStep")}</button>
            <button type="button" className="secondary" onClick={() => setSteps((s) => s.slice(0, -1))} disabled={steps.length <= 1}>{t("scale.removeStep")}</button>
            <span className="muted small">{t("scale.spread")}</span>
            {[3, 4, 5].map((p) => <button key={p} type="button" className="secondary" onClick={() => spread(p)}>{p}%</button>)}
          </div>
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={applying} title={t("scale.apply")} onClose={() => setApplying(false)}
        footer={<><button type="submit" form="apply-form" disabled={apply.isPending}>{t("scale.apply")}</button>
          <button className="secondary" onClick={() => setApplying(false)}>{t("common.cancel")}</button></>}>
        <form id="apply-form" className="dialog-form" onSubmit={onApply}>
          <p className="muted small">{t("scale.applyHint")}</p>
          <label>{t("scale.fromDate")}<span className="required" aria-hidden>*</span><DateField name="fromDate" defaultValue={todayIso()} required /></label>
          <label>{t("scale.grade")}
            <select name="gradeId" defaultValue=""><option value="">{t("scale.allGrades")}</option>
              {list.map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}</select>
          </label>
          {apply.isError && <MessageStrip tone="negative">{apply.error.message}</MessageStrip>}
        </form>
      </Dialog>
      <Dialog open={increasing} wide title={t("scale.stepIncrease")} onClose={() => setIncreasing(false)}
        footer={<><button onClick={() => increase.mutate()} disabled={increase.isPending || picked.size === 0}>{t("scale.moveUp", { count: picked.size })}</button>
          <button className="secondary" onClick={() => setIncreasing(false)}>{t("common.cancel")}</button></>}>
        <div className="dialog-form">
          <p className="muted small">{t("scale.stepIncreaseHint")}</p>
          <div className="inline-fields">
            <label>{t("scale.fromDate")} <DateField value={increaseFrom} onChange={(e) => { setIncreaseFrom(e.target.value); setPicked(new Set()); }} /></label>
            <label>{t("scale.grade")}{" "}
              <select value={gradeFilter} onChange={(e) => setGradeFilter(e.target.value)}><option value="">{t("scale.allGrades")}</option>
                {list.map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}</select>
            </label>
          </div>
          {placements.isPending ? <div className="empty">{t("common.loading")}</div> : shown.length ? (
            <div className="scroll-box">
              <table className="table">
                <thead><tr>
                  <th><input type="checkbox" aria-label={t("scale.pickAll")} checked={eligible.length > 0 && eligible.every((p) => picked.has(p.employeeId))}
                    onChange={(e) => setPicked(new Set(e.target.checked ? [...picked, ...eligible.map((p) => p.employeeId)] : [...picked].filter((id) => !eligible.some((p) => p.employeeId === id))))} /></th>
                  <th>{t("fields.employee")}</th><th>{t("scale.grade")}</th><th className="num">{t("scale.step")}</th><th className="num">{t("fields.base")}</th><th className="num">{t("scale.after")}</th>
                </tr></thead>
                <tbody>{shown.map((p) => {
                  const top = p.nextStepBase == null;
                  return (
                    <tr key={p.employeeId} className={top ? "muted" : undefined}>
                      <td><input type="checkbox" disabled={top} checked={picked.has(p.employeeId)} aria-label={p.employeeName}
                        onChange={(e) => setPicked((was) => { const next = new Set(was); if (e.target.checked) next.add(p.employeeId); else next.delete(p.employeeId); return next; })} /></td>
                      <td>{p.employeeName} <span className="mono muted small">{p.employeeNumber}</span></td>
                      <td><strong className="mono">{p.gradeCode}</strong> {p.gradeName}</td>
                      <td className="num">{top ? t("scale.topStep", { step: p.step }) : `${p.step} → ${p.step + 1}`}</td>
                      <td className="num">{formatMoney(p.base)}</td>
                      <td className="num">{p.nextStepBase != null ? formatMoney(p.nextStepBase) : "—"}</td>
                    </tr>
                  );
                })}</tbody>
              </table>
            </div>
          ) : <div className="empty">{t("scale.noPlacements")}</div>}
          {picked.size > 0 && <p className="small">{t("scale.picked", { count: picked.size, cost: formatMoney(shown.filter((p) => picked.has(p.employeeId)).reduce((a, p) => a + (p.nextStepBase ?? p.base) - p.base, 0)) })}</p>}
          {increase.isError && <MessageStrip tone="negative">{increase.error.message}</MessageStrip>}
        </div>
      </Dialog>
    </>
  );
}
