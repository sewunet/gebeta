import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { useCostCenters } from "../../lib/queries";
import { can, rightsOn, type EmployeeJobDto, type JobChangeDto, type JobChangeLineDto, type SalaryGradeDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { BranchOptions } from "./BranchOffices";
import { DateField } from "../../app/DateField";
import { FormModeNote } from "../../app/Lifecycle";
import { FormRule } from "../../app/FormCheck";

type Kind = "Promotion" | "Transfer";

/** Promotions and transfers of one or many employees: the job before and after, the grade and pay for a promotion; approved, they change the job and the pay. */
export function JobChanges() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const costCenters = useCostCenters();
  const [kind, setKind] = useState("");
  const [creating, setCreating] = useState<Kind | null>(null);
  // A draft is edited in the same form and keeps its number. An approved change is in the job history and is not cancelled: a later change undoes it.
  const [editing, setEditing] = useState<JobChangeDto | null>(null);
  const [openId, setOpenId] = useState<string | null>(null);
  const [picked, setPicked] = useState<Set<string>>(new Set());
  const [department, setDepartment] = useState("");
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.jobs");
  const approve = can(me, "hr.jobs.approve");
  const list = useQuery({ queryKey: ["job-changes", company?.id], queryFn: () => api<JobChangeDto[]>(`/api/hr/job-changes?companyId=${company!.id}`), enabled: !!company });
  const jobs = useQuery({ queryKey: ["current-jobs", company?.id], queryFn: () => api<EmployeeJobDto[]>(`/api/hr/jobs?companyId=${company!.id}`), enabled: !!company && !!creating });
  const grades = useQuery({ queryKey: ["salary-grades", company?.id], queryFn: () => api<SalaryGradeDto[]>(`/api/payroll/salary-grades?companyId=${company!.id}`),
    enabled: !!company && creating === "Promotion" && can(me, "payroll.structures.read") });
  const done = (message: string) => { setNotice(message); void queryClient.invalidateQueries({ queryKey: ["job-changes"] }); };
  const create = useMutation({ mutationFn: (body: object) => (editing ? put<JobChangeDto>(`/api/hr/job-changes/${editing.id}`, body) : post<JobChangeDto>("/api/hr/job-changes", body)),
    onSuccess: (c) => { setCreating(null); setOpenId(c.id); done(t("jobs.prepared", { number: c.number })); } });
  const act = useMutation({ mutationFn: ({ id, action }: { id: string; action: "approve" | "discard" }) => post<JobChangeDto>(`/api/hr/job-changes/${id}/${action}`),
    onSuccess: (c, v) => { if (v.action === "discard") setOpenId(null); done(`${c.number}: ${t(v.action === "approve" ? "jobs.approved" : "jobs.discarded")}`); } });
  const rows = useMemo(() => (list.data ?? []).filter((c) => !kind || c.kind === kind), [list.data, kind]);
  const byEmployee = useMemo(() => new Map((jobs.data ?? []).map((j) => [j.employeeId, j])), [jobs.data]);
  const departments = useMemo(() => [...new Set((jobs.data ?? []).map((j) => j.department))].sort(), [jobs.data]);
  const candidates = (employees.data ?? []).filter((e) => e.status === "Active" && (!department || byEmployee.get(e.id)?.department === department));
  const open = list.data?.find((c) => c.id === openId) ?? null;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");

  const startForm = (k: Kind, from?: JobChangeDto) => {
    create.reset();
    setEditing(from ?? null);
    setPicked(new Set(from?.lines.map((l) => l.employeeId) ?? []));
    setDepartment("");
    setOpenId(null);
    setCreating(k);
  };
  // What the draft chose for everyone (left out where each employee kept their own).
  const chosen = (to: (l: JobChangeLineDto) => string | null | undefined, from: (l: JobChangeLineDto) => string | null | undefined) => {
    const lines = editing?.lines ?? [];
    const first = lines[0] ? to(lines[0]) : null;
    return first && lines.every((l) => to(l) === first) && lines.some((l) => from(l) !== first) ? first : "";
  };
  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      companyId: company.id, kind: creating, effectiveDate: f.get("effectiveDate"), reason: f.get("reason"), employeeIds: [...picked],
      toDesignation: f.get("toDesignation") || null, toDepartment: f.get("toDepartment") || null, toLocation: f.get("toLocation") || null,
      toGradeId: f.get("toGradeId") || null, toStep: f.get("toStep") ? Number(f.get("toStep")) : null, costCenterId: f.get("costCenterId") || null,
    });
  };

  return (
    <>
      <ListReport title={t("nav.jobChanges")}
        filters={<FilterBar><FilterField label={t("fields.type")}>
          <select value={kind} onChange={(e) => setKind(e.target.value)}><option value="">{t("ui.all")}</option>
            {(["Promotion", "Transfer"] as const).map((k) => <option key={k} value={k}>{t(`jobs.kinds.${k}`)}</option>)}</select>
        </FilterField></FilterBar>}
        messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        tableTitle={t("nav.jobChanges")} count={rows.length}
        toolbar={may.create && <>
          <button onClick={() => startForm("Promotion")}>{t("jobs.newPromotion")}</button>
          <button className="secondary" onClick={() => startForm("Transfer")}>{t("jobs.newTransfer")}</button>
        </>}>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.type")}</th><th>{t("jobs.effective")}</th><th>{t("jobs.employees")}</th><th>{t("jobs.to")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((c) => (
              <tr key={c.id} className="navigable" tabIndex={0} onClick={() => setOpenId(c.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(c.id); }}>
                <td data-label={t("fields.number")} className="mono">{c.number}</td>
                <td data-label={t("fields.type")}>{t(`jobs.kinds.${c.kind}`)}</td>
                <td data-label={t("jobs.effective")}>{date(c.date)}</td>
                <td data-label={t("jobs.employees")}>{c.lines.length === 1 ? c.lines[0]!.employeeName : t("jobs.count", { count: c.lines.length })}</td>
                <td data-label={t("jobs.to")}>{c.lines[0]?.toDesignation} · {c.lines[0]?.toDepartment}{c.lines[0]?.toGradeCode && <span className="muted small"> · {t("scale.grade")} {c.lines[0].toGradeCode}</span>}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={c.status === "Draft" ? "critical" : "positive"}>{t(c.status === "Draft" ? "jobs.draft" : "jobs.approved")}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={!!creating} wide title={editing ? t("lifecycle.editTitle", { number: editing.number ?? "" }) : creating ? t(creating === "Promotion" ? "jobs.newPromotion" : "jobs.newTransfer") : ""} onClose={() => setCreating(null)}
        footer={<><button type="submit" form="job-change" disabled={create.isPending}>{t("jobs.prepare", { count: picked.size })}</button>
          <button className="secondary" onClick={() => setCreating(null)}>{t("common.cancel")}</button></>}>
        <form id="job-change" className="dialog-form" onSubmit={onCreate} key={`${creating ?? "none"}-${editing?.id ?? "new"}`}>
          {editing && <FormModeNote mode="edit" number={editing.number} />}
          <FormRule ok={picked.size > 0} message={t("formCheck.pickPeople")} />
          <p className="muted small">{t(creating === "Promotion" ? "jobs.promotionHint" : "jobs.transferHint")}</p>
          <div className="form-columns">
            <label>{t("jobs.effective")}<span className="required" aria-hidden>*</span><DateField name="effectiveDate" defaultValue={editing?.date ?? todayIso()} required /></label>
            <label>{t("jobs.newDesignation")}{creating === "Promotion" && !grades.data?.length && <span className="required" aria-hidden>*</span>}<input name="toDesignation" maxLength={140} defaultValue={chosen((l) => l.toDesignation, (l) => l.fromDesignation)} /></label>
            {creating === "Promotion" && !!grades.data?.length && <>
              <label>{t("jobs.newGrade")}<select name="toGradeId" defaultValue={editing?.lines[0]?.toGradeId ?? ""}><option value="">{t("jobs.keepGrade")}</option>
                {grades.data.filter((g) => g.isActive).map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}</select></label>
              <label>{t("jobs.step")}<input type="number" name="toStep" min={1} max={30} placeholder={t("jobs.stepAuto")} /></label>
            </>}
            {creating === "Transfer" && <>
              <label>{t("jobs.newDepartment")}<input name="toDepartment" maxLength={140} list="job-departments" defaultValue={chosen((l) => l.toDepartment, (l) => l.fromDepartment)} /></label>
              <label>{t("jobs.newLocation")}<input list="branch-offices" name="toLocation" maxLength={140} defaultValue={chosen((l) => l.toLocation, (l) => l.fromLocation)} /><BranchOptions /></label>
              <label>{t("jobs.costCentre")}<select name="costCenterId" defaultValue={editing?.costCenterId ?? ""}><option value="">{t("jobs.keepCostCentre")}</option>
                {costCenters.data?.filter((c) => c.isActive).map((c) => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select></label>
            </>}
          </div>
          <datalist id="job-departments">{departments.map((d) => <option key={d} value={d} />)}</datalist>
          <label>{t("jobs.reason")}<span className="required" aria-hidden>*</span><input name="reason" maxLength={500} required placeholder={t("jobs.reasonHint")} defaultValue={editing?.reason ?? ""} /></label>
          <h3>{t("jobs.employees")}</h3>
          <div className="inline-fields">
            <label>{t("jobs.department")} <select value={department} onChange={(e) => setDepartment(e.target.value)}><option value="">{t("ui.all")}</option>
              {departments.map((d) => <option key={d} value={d}>{d}</option>)}</select></label>
            <span className="muted small">{t("jobs.picked", { count: picked.size })}</span>
          </div>
          <div className="scroll-box">
            <table className="table">
              <thead><tr><th><input type="checkbox" aria-label={t("scale.pickAll")} checked={candidates.length > 0 && candidates.every((c) => picked.has(c.id))}
                onChange={(e) => setPicked(new Set(e.target.checked ? [...picked, ...candidates.map((c) => c.id)] : [...picked].filter((id) => !candidates.some((c) => c.id === id))))} /></th>
                <th>{t("fields.employee")}</th><th>{t("jobs.designation")}</th><th>{t("jobs.department")}</th><th>{t("jobs.location")}</th></tr></thead>
              <tbody>{candidates.map((e) => {
                const job = byEmployee.get(e.id);
                return (
                  <tr key={e.id}>
                    <td><input type="checkbox" aria-label={e.fullName} checked={picked.has(e.id)}
                      onChange={(x) => setPicked((was) => { const next = new Set(was); if (x.target.checked) next.add(e.id); else next.delete(e.id); return next; })} /></td>
                    <td>{e.fullName} <span className="mono muted small">{e.number}</span></td>
                    <td>{job?.designation ?? "—"}</td><td>{job?.department ?? "—"}</td><td>{job?.location ?? "—"}</td>
                  </tr>
                );
              })}</tbody>
            </table>
          </div>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!open} wide title={open ? `${open.number} · ${t(`jobs.kinds.${open.kind}`)}` : ""} onClose={() => setOpenId(null)}
        footer={open && <>
          <Link to="/print/job-change/$id" params={{ id: open.id }} className="button secondary">{t("jobs.letters")}</Link>
          {open.status === "Draft" && may.create && <button className="secondary" onClick={() => startForm(open.kind, open)}>{t("lifecycle.edit")}</button>}
          {open.status === "Draft" && approve && <button onClick={() => act.mutate({ id: open.id, action: "approve" })} disabled={act.isPending}>{t("jobs.approve")}</button>}
          {open.status === "Draft" && may.cancel && <button className="secondary" onClick={() => act.mutate({ id: open.id, action: "discard" })} disabled={act.isPending}>{t("jobs.discard")}</button>}
        </>}>
        {open && <>
          <p><strong>{date(open.date)}</strong> · {open.reason}</p>
          {open.status === "Draft" && <MessageStrip tone="information">{t("jobs.draftHint")}</MessageStrip>}
          <table className="table responsive">
            <thead><tr><th>{t("fields.employee")}</th><th>{t("jobs.from")}</th><th>{t("jobs.to")}</th>{open.kind === "Promotion" && <th className="num">{t("jobs.pay")}</th>}</tr></thead>
            <tbody>{open.lines.map((l) => (
              <tr key={l.employeeId}>
                <td data-label={t("fields.employee")}>{l.employeeName}</td>
                <td data-label={t("jobs.from")}>{l.fromDesignation ?? "—"} · {l.fromDepartment ?? "—"}{l.fromLocation && ` · ${l.fromLocation}`}
                  {l.fromGradeCode && <div className="muted small">{t("scale.gradeStepValue", { grade: l.fromGradeCode, step: l.fromStep })}</div>}</td>
                <td data-label={t("jobs.to")}>{l.toDesignation} · {l.toDepartment}{l.toLocation && ` · ${l.toLocation}`}
                  {l.toGradeCode && <div className="muted small">{t("scale.gradeStepValue", { grade: l.toGradeCode, step: l.toStep })}</div>}</td>
                {open.kind === "Promotion" && <td data-label={t("jobs.pay")} className="num">{l.toBase != null ? <>{l.fromBase != null && <span className="muted small">{formatMoney(l.fromBase)} → </span>}{formatMoney(l.toBase)}</> : "—"}</td>}
              </tr>
            ))}</tbody>
          </table>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>
    </>
  );
}
