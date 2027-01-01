import { Link } from "@tanstack/react-router";
import { stateSteps } from "../../lib/lifecycle";
import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type ClearanceTemplateDto, type SeparationDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

const REASONS = ["Resignation", "ResignationEmployerFault", "EndOfContract", "Redundancy", "DismissalWithNotice", "DismissalForMisconduct", "Retirement", "Death", "Incapacity"] as const;
const TONE: Record<SeparationDto["state"], Tone> = { Draft: "critical", Clearance: "information", Completed: "positive", Cancelled: "neutral" };

/** Employees leaving: severance under the labour law, unused leave paid out, advances taken off, clearance by department. */
export function Separations() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [state, setState] = useState("open");
  const [creating, setCreating] = useState(false);
  // Starting anew, editing a draft (same number), or starting a cancelled one again (a new number that shows what it replaces).
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; s: SeparationDto } | null>(null);
  const was = basis?.s;
  const [override, setOverride] = useState("");
  const [openId, setOpenId] = useState<string | null>(null);
  const [templates, setTemplates] = useState(false);
  const [editing, setEditing] = useState<ClearanceTemplateDto | "new" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [remarks, setRemarks] = useState<Record<string, string>>({});
  const [completing, setCompleting] = useState(false);
  const [throughPayroll, setThroughPayroll] = useState(true);
  const [severanceTaxed, setSeveranceTaxed] = useState(true);
  const list = useQuery({ queryKey: ["separations", company?.id], queryFn: () => api<SeparationDto[]>(`/api/hr/separations?companyId=${company!.id}`), enabled: !!company });
  const templateList = useQuery({ queryKey: ["clearance-templates", company?.id],
    queryFn: () => api<ClearanceTemplateDto[]>(`/api/hr/clearance-templates?companyId=${company!.id}`), enabled: !!company });
  const done = (s: SeparationDto) => {
    queryClient.setQueryData(["separations", company?.id], (old: SeparationDto[] | undefined) => old?.some((x) => x.id === s.id) ? old.map((x) => x.id === s.id ? s : x) : [s, ...(old ?? [])]);
    void queryClient.invalidateQueries({ queryKey: ["separations"] });
    setNotice(`${s.number}: ${t(`separations.states.${s.state}`)}`);
  };
  const create = useMutation({ mutationFn: (body: object) => (basis?.mode === "edit" ? put<SeparationDto>(`/api/hr/separations/${basis.s.id}`, body)
    : post<SeparationDto>("/api/hr/separations", basis?.mode === "amend" ? { ...body, amendedFromId: basis.s.id } : body)), onSuccess: (s) => { setCreating(false); done(s); setOpenId(s.id); } });
  const act = useMutation({ mutationFn: ({ action, body }: { action: string; body?: object }) => post<SeparationDto>(`/api/hr/separations/${openId}/${action}`, body), onSuccess: done });
  const saveTemplate = useMutation({
    mutationFn: (body: { name: string; departments: string[] }) => editing === "new"
      ? post<ClearanceTemplateDto>("/api/hr/clearance-templates", { companyId: company!.id, ...body })
      : put<ClearanceTemplateDto>(`/api/hr/clearance-templates/${(editing as ClearanceTemplateDto).id}`, body),
    onSuccess: () => { setEditing(null); void queryClient.invalidateQueries({ queryKey: ["clearance-templates"] }); },
  });
  const rows = useMemo(() => (list.data ?? []).filter((s) => state === "all" || (state === "open" && ["Draft", "Clearance"].includes(s.state)) || s.state === state), [list.data, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const s = list.data?.find((x) => x.id === openId);
  const closeDetail = () => { setOpenId(null); setCompleting(false); };
  const may = rightsOn(me, "hr.separations");

  const startForm = (from?: { mode: "edit" | "amend"; s: SeparationDto }) => {
    create.reset();
    setBasis(from ?? null);
    setOverride(from?.s.severanceOverride ? (from.s.severancePayable ? "yes" : "no") : "");
    setOpenId(null);
    setCreating(true);
  };
  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      employeeId: f.get("employeeId"), noticeDate: f.get("noticeDate") || null, reason: f.get("reason"), lastWorkingDay: f.get("lastWorkingDay"),
      monthlyWage: Number(f.get("monthlyWage")), templateId: f.get("templateId") || null, severancePayable: override === "" ? null : override === "yes",
      overrideNote: f.get("overrideNote") || null, remark: f.get("remark") || null,
    });
  };
  const onTemplate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    saveTemplate.mutate({ name: String(f.get("name")), departments: String(f.get("departments")).split("\n").map((d) => d.trim()).filter(Boolean) });
  };

  return (
    <>
      <ListReport
        title={t("nav.separations")}
        filters={
          <FilterBar>
            <FilterField label={t("fields.status")}>
              <select value={state} onChange={(e) => setState(e.target.value)}>
                <option value="open">{t("separations.open")}</option><option value="all">{t("ui.all")}</option>
                {(Object.keys(TONE) as SeparationDto["state"][]).map((x) => <option key={x} value={x}>{t(`separations.states.${x}`)}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          <MessageStrip tone="information">{t("separations.lawNote")}</MessageStrip>
        </>}
        tableTitle={t("nav.separations")}
        count={rows.length}
        toolbar={<>
          {may.create && <button onClick={() => startForm()}>{t("separations.new")}</button>}
          <button className="secondary" onClick={() => setTemplates(true)}>{t("separations.templates")}</button>
        </>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("separations.reason")}</th><th>{t("separations.lastDay")}</th>
              <th className="num">{t("separations.net")}</th><th>{t("separations.clearance")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((x) => (
              <tr key={x.id} className="navigable" tabIndex={0} onClick={() => setOpenId(x.id)} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(x.id); }}>
                <td data-label={t("fields.number")} className="mono">{x.number}<AmendmentTag doc={x} /></td>
                <td data-label={t("fields.employee")}>{x.employeeName}</td>
                <td data-label={t("separations.reason")}>{t(`separations.reasons.${x.reason}`)}</td>
                <td data-label={t("separations.lastDay")}>{date(x.lastWorkingDay)}</td>
                <td data-label={t("separations.net")} className="num strong">{formatMoney(x.netSettlement)}</td>
                <td data-label={t("separations.clearance")}>{x.clearance.filter((c) => c.cleared).length} / {x.clearance.length}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[x.state]}>{t(`separations.states.${x.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={creating} title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t("separations.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="separation-new" disabled={create.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="separation-new" className="dialog-form" onSubmit={onCreate} key={was ? `${basis?.mode}-${was.id}` : "new"}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <SearchSelect name="employeeId" required defaultValue={was?.employeeId ?? ""}><option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active" || x.id === was?.employeeId).map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</SearchSelect>
          </label>
          <label>{t("separations.reason")}<span className="required" aria-hidden>*</span>
            <select name="reason" required defaultValue={was?.reason ?? "Resignation"}>{REASONS.map((r) => <option key={r} value={r}>{t(`separations.reasons.${r}`)}</option>)}</select>
          </label>
          <label>{t("separations.noticeDate")}<DateField name="noticeDate" defaultValue={was?.noticeDate ?? todayIso()} /></label>
          <label>{t("separations.lastDay")}<span className="required" aria-hidden>*</span><DateField name="lastWorkingDay" required defaultValue={was?.lastWorkingDay} /></label>
          <label>{t("separations.monthlyWage")}<span className="required" aria-hidden>*</span><input type="number" name="monthlyWage" step="0.01" min="0.01" required defaultValue={was?.monthlyWage ?? ""} /></label>
          <label>{t("separations.template")}
            <select name="templateId" defaultValue=""><option value="">{t("separations.standardList")}</option>
              {templateList.data?.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select>
          </label>
          <label>{t("separations.severance")}
            <select value={override} onChange={(e) => setOverride(e.target.value)}>
              <option value="">{t("separations.byLaw")}</option><option value="yes">{t("separations.payAnyway")}</option><option value="no">{t("separations.dontPay")}</option>
            </select>
          </label>
          {override && <label>{t("separations.overrideNote")}<span className="required" aria-hidden>*</span><input name="overrideNote" maxLength={300} defaultValue={was?.severanceOverride ?? ""} /></label>}
          <label>{t("acc.remark")}<input name="remark" maxLength={500} defaultValue={was?.remark ?? ""} /></label>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={s ? stateSteps(t, [t("status.Draft"), t("steps.clearance"), t("steps.completed")], s.state, { Draft: 0, Clearance: 1, Completed: 2, Cancelled: 1 }, { Cancelled: "status.Cancelled" }) : undefined} open={!!s} title={s ? `${s.number} · ${s.employeeName}` : ""} onClose={closeDetail}
        footer={s && <>
          <LifecycleActions doc={s} canWrite={may.create} open={(mode) => startForm({ mode, s })} deletePath={`/api/hr/separations/${s.id}`}
            onDeleted={() => { setOpenId(null); void queryClient.invalidateQueries({ queryKey: ["separations"] }); }} />
          {s.state === "Draft" && may.submit && <button onClick={() => act.mutate({ action: "submit" })} disabled={act.isPending}>{t("separations.startClearance")}</button>}
          {s.state === "Clearance" && may.edit && (completing
            ? <button onClick={() => { act.mutate({ action: "complete", body: { payThroughPayroll: throughPayroll, severanceTaxable: severanceTaxed } }); setCompleting(false); }}
                disabled={act.isPending}>{t("separations.confirmComplete")}</button>
            : <button onClick={() => setCompleting(true)} disabled={act.isPending || s.clearance.some((c) => !c.cleared)}>{t("separations.complete")}</button>)}
          <More>{s.state === "Clearance" && may.cancel &&
            <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate({ action: "cancel" })} disabled={act.isPending}>{t("cancelDoc.separation")}</button>}</More>
          {s?.id && <Link to="/print/separation/$id" params={{ id: s.id }} className="button secondary">{t("print.print")}</Link>}
        </>}>
        {s && <>
          <AmendmentNotes doc={s} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <Fields items={[
            { label: t("fields.status"), value: <ObjectStatus tone={TONE[s.state]}>{t(`separations.states.${s.state}`)}</ObjectStatus> },
            { label: t("separations.reason"), value: t(`separations.reasons.${s.reason}`) },
            { label: t("separations.service"), value: t("separations.serviceValue", { from: date(s.dateOfJoining), to: date(s.lastWorkingDay), years: s.serviceYears }) },
            { label: t("separations.monthlyWage"), value: `${formatMoney(s.monthlyWage)} · ${t("separations.daily")} ${formatMoney(s.dailyWage)}` },
            { label: t("separations.severance"), value: s.severancePayable
              ? `${s.severanceDays}${s.additionalDays ? ` + ${s.additionalDays}` : ""} ${t("separations.days")} = ${formatMoney(s.severanceAmount)}`
              : t("separations.notPayable") },
            { label: t("separations.override"), value: s.severanceOverride && `${t(s.severancePayableByLaw ? "separations.lawSaysYes" : "separations.lawSaysNo")} ${s.severanceOverride}`,
              hidden: !s.severanceOverride },
            { label: t("separations.leavePay"), value: `${s.leaveDays} ${t("separations.days")} = ${formatMoney(s.leavePay)}` },
            { label: t("separations.advances"), value: `− ${formatMoney(s.advancesOutstanding)}`, hidden: !s.advancesOutstanding },
            { label: t("separations.net"), value: <strong>{formatMoney(s.netSettlement)}</strong> },
            { label: t("acc.remark"), value: s.remark, hidden: !s.remark },
            { label: t("separations.completedBy"), value: s.completedBy && `${s.completedBy} · ${new Date(s.completedAt!).toLocaleString(am ? "am-ET" : "en-GB")}`, hidden: !s.completedBy },
          ]} />
          <h3>{t("separations.clearance")}</h3>
          <table className="table">
            <tbody>{s.clearance.map((c) => (
              <tr key={c.department}>
                <td>{c.department}</td>
                <td>{c.cleared
                  ? <><ObjectStatus tone="positive">{t("separations.cleared")}</ObjectStatus> <span className="muted small">{c.clearedBy}{c.remark ? ` · ${c.remark}` : ""}</span></>
                  : s.state === "Clearance" && can(me, "hr.separations.clear")
                    ? <span className="inline-form">
                        <input aria-label={`${t("separations.clearRemark")} · ${c.department}`} placeholder={t("separations.clearRemark")} maxLength={300}
                          value={remarks[c.department] ?? ""} onChange={(e) => setRemarks((r) => ({ ...r, [c.department]: e.target.value }))} />
                        <button className="secondary" disabled={act.isPending}
                          onClick={() => act.mutate({ action: "clear", body: { department: c.department, remark: remarks[c.department] || null } })}>{t("separations.clear")}</button>
                      </span>
                    : <span className="muted">{t("separations.waiting")}</span>}</td>
              </tr>
            ))}</tbody>
          </table>
          {completing && s.state === "Clearance" && (
            <div className="dialog-form">
              <label className="check"><input type="checkbox" checked={throughPayroll} onChange={(e) => setThroughPayroll(e.target.checked)} /> {t("separations.throughPayroll")}</label>
              {throughPayroll && s.severancePayable &&
                <label className="check"><input type="checkbox" checked={severanceTaxed} onChange={(e) => setSeveranceTaxed(e.target.checked)} /> {t("separations.severanceTaxed")}</label>}
              <p className="muted small">{t(throughPayroll ? "separations.throughPayrollHint" : "separations.notThroughPayrollHint")}</p>
            </div>
          )}
          {s.state === "Completed" && <MessageStrip tone="information">{t(s.paidThroughPayroll ? "separations.sentToPayroll" : "separations.payrollNote",
            { taxed: t(s.severanceTaxable ? "separations.taxed" : "separations.notTaxed") })}</MessageStrip>}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>

      <Dialog open={templates} title={t("separations.templates")} onClose={() => { setTemplates(false); setEditing(null); }}
        footer={<button className="secondary" onClick={() => { setTemplates(false); setEditing(null); }}>{t("common.close")}</button>}>
        {editing ? (
          <form className="dialog-form" onSubmit={onTemplate} key={editing === "new" ? "new" : editing.id}>
            <label>{t("fields.name")}<input name="name" defaultValue={editing === "new" ? "" : editing.name} maxLength={140} required /></label>
            <label>{t("separations.departments")}<textarea name="departments" rows={6} required
              defaultValue={editing === "new" ? "Immediate supervisor\nStore\nFinance\nIT\nHuman resources" : editing.departments.join("\n")} /></label>
            <div><button type="submit" disabled={saveTemplate.isPending}>{t("common.save")}</button>{" "}
              <button type="button" className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></div>
            {saveTemplate.isError && <MessageStrip tone="negative">{saveTemplate.error.message}</MessageStrip>}
          </form>
        ) : <>
          <ul className="help-list">{templateList.data?.map((x) => (
            <li key={x.id}><strong>{x.name}</strong> <span className="muted small">{x.departments.join(" · ")}</span>
              {may.edit && <button className="link-button" onClick={() => setEditing(x)}>{t("ui.edit")}</button>}</li>
          ))}</ul>
          {!templateList.data?.length && <p className="muted">{t("separations.noTemplates")}</p>}
          {may.create && <button onClick={() => setEditing("new")}>{t("separations.newTemplate")}</button>}
        </>}
      </Dialog>
    </>
  );
}
