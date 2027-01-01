import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formSource, type FormMode, documentSteps } from "../../lib/lifecycle";
import { formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type AdditionalSalaryDto } from "../../lib/types";
import { DynamicPage, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, statusTone, PageLoading } from "../../ui/fiori";
import { parsePastedRows } from "./pasteRows";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { relatedSection } from "../../app/related";
import { DateField } from "../../app/DateField";
import { FormRule } from "../../app/FormCheck";
import { Paged } from "../../ui/Paged";

const monthStart = (iso: string) => `${iso.slice(0, 7)}-01`;

/** Additional salaries of a period: overtime, allowances and deductions entered for many employees at once. */
export function AdditionalSalaries() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const today = todayIso();
  const [from, setFrom] = useState(`${today.slice(0, 4)}-01-01`);
  const [to, setTo] = useState(`${today.slice(0, 4)}-12-31`);
  const list = useQuery({
    queryKey: ["additional-salaries", company?.id, from, to],
    queryFn: () => api<AdditionalSalaryDto[]>(`/api/payroll/additional-salaries?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = list.data ?? [];

  return (
    <ListReport
      title={t("nav.additionalSalary")}
      filters={<FilterBar>
        <FilterField label={t("leave.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("leave.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>}
      tableTitle={t("nav.additionalSalary")}
      count={rows.length}
      toolbar={can(me, "payroll.additional-salary.create") && <button onClick={() => void navigate({ to: "/payroll/additional-salary/new" })}>{t("additional.new")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("additional.month")}</th><th>{t("fields.component")}</th><th>{t("fields.type")}</th><th className="num">{t("nav.employees")}</th><th className="num">{t("additional.total")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>
            {rows.map((a) => (
              <tr key={a.id} className="navigable" onClick={() => void navigate({ to: "/payroll/additional-salary/$id", params: { id: a.id } })}>
                <td data-label={t("fields.number")} className="mono"><Link to="/payroll/additional-salary/$id" params={{ id: a.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="strong-link">{a.number}</span></Link><AmendmentTag doc={a} /></td>
                <td data-label={t("additional.month")}>{a.payrollDate.slice(0, 7)}</td>
                <td data-label={t("fields.component")}>{a.component} <span className="muted mono small">{a.abbreviation}</span></td>
                <td data-label={t("fields.type")}>{t(`slips.lineType.${a.type}`)}</td>
                <td data-label={t("nav.employees")} className="num">{a.lines.length}</td>
                <td data-label={t("additional.total")} className="num">{formatMoney(a.total)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(a.status)}>{t(`status.${a.status}`, a.status)}</ObjectStatus></td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** The form for a new additional salary, a draft being edited, or the correction of a cancelled one (from ?edit= or ?amend=). */
export function AdditionalSalaryCreate() {
  const { t } = useTranslation();
  const { mode, sourceId } = formSource(useSearch({ from: "/payroll/additional-salary/new" }));
  const source = useQuery({ queryKey: ["additional-salary", sourceId], queryFn: () => api<AdditionalSalaryDto>(`/api/payroll/additional-salaries/${sourceId}`), enabled: !!sourceId });
  if (sourceId && !source.data) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  return <AdditionalSalaryForm mode={mode} source={source.data} key={source.data?.id ?? "new"} />;
}

/** One component for one payroll month, amounts per employee, typed or pasted from a spreadsheet. */
function AdditionalSalaryForm({ mode, source: s }: { mode: FormMode; source?: AdditionalSalaryDto }) {
  const { t } = useTranslation();
  const { company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [type, setType] = useState<"Earning" | "Deduction">(s?.type === "Deduction" ? "Deduction" : "Earning");
  const [amounts, setAmounts] = useState<Record<string, string>>(() => Object.fromEntries((s?.lines ?? []).map((l) => [l.employeeId, String(l.amount)])));
  const [pasted, setPasted] = useState("");
  const [problems, setProblems] = useState<string[]>([]);
  const active = useMemo(() => (employees.data ?? []).filter((e) => e.status !== "Left"), [employees.data]);
  const lines = Object.entries(amounts).filter(([, v]) => Number(v) > 0).map(([employeeId, v]) => ({ employeeId, amount: Number(v), note: null }));
  const total = lines.reduce((s, l) => s + l.amount, 0);
  const create = useMutation({
    mutationFn: (body: Record<string, string>) => {
      const sent = {
        companyId: s?.companyId ?? company!.id, payrollDate: body.payrollDate, component: body.component, abbreviation: body.abbreviation, type,
        isTaxable: type === "Earning" && body.isTaxable === "on", lines, remark: body.remark || null,
      };
      return mode === "edit" ? put<AdditionalSalaryDto>(`/api/payroll/additional-salaries/${s!.id}`, sent)
        : post<AdditionalSalaryDto>("/api/payroll/additional-salaries", mode === "amend" ? { ...sent, amendedFromId: s!.id } : sent);
    },
    onSuccess: (a) => { void queryClient.invalidateQueries({ queryKey: ["additional-salaries"] }); void navigate({ to: "/payroll/additional-salary/$id", params: { id: a.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const applyPaste = () => {
    const { rows, problems: unread } = parsePastedRows(pasted, active);
    setAmounts((a) => ({ ...a, ...Object.fromEntries(rows.map((r) => [r.employeeId, String(r.amount)])) }));
    setProblems(unread);
    if (unread.length === 0) setPasted("");
  };
  const onSubmit = (e: FormEvent<HTMLFormElement>) => { e.preventDefault(); create.mutate(Object.fromEntries(new FormData(e.currentTarget)) as Record<string, string>); };

  return (
    <DynamicPage
      title={s && (mode === "edit" || mode === "amend") ? t(`lifecycle.${mode}Title`, { number: s.number ?? "" }) : t("additional.new")}
      breadcrumb={<Link to="/payroll/additional-salary">{t("nav.additionalSalary")}</Link>}
      footer={<>
        {create.isError && <span className="error">{create.error.message}</span>}
        <span className="muted">{t("additional.summary", { count: lines.length, total: formatMoney(total) })}</span>
        <button type="submit" form="additional-create" disabled={create.isPending || (mode === "edit" && s?.status !== "Draft")}>{t("common.save")}</button>
        <button className="secondary" onClick={() => void navigate({ to: "/payroll/additional-salary" })}>{t("common.cancel")}</button>
      </>}
    >
      {s && <FormModeNote mode={mode} number={s.number} status={s.status} />}
      <form id="additional-create" onSubmit={onSubmit}>
          <FormRule ok={lines.length > 0} message={t("formCheck.amounts")} />
        <section className="object-section">
          <h2>{t("ui.general")}</h2>
          <div className="form-columns">
            <label>{t("fields.component")}<span className="required" aria-hidden>*</span><input name="component" required placeholder="Overtime" defaultValue={s?.component} /></label>
            <label>{t("structures.abbreviation")}<span className="required" aria-hidden>*</span><input name="abbreviation" required className="mono" placeholder="OT" maxLength={20} defaultValue={s?.abbreviation} /></label>
            <label>{t("fields.type")}
              <select value={type} onChange={(e) => setType(e.target.value as "Earning" | "Deduction")}>
                <option value="Earning">{t("slips.lineType.Earning")}</option><option value="Deduction">{t("slips.lineType.Deduction")}</option>
              </select>
            </label>
            <label>{t("additional.month")}<span className="required" aria-hidden>*</span><DateField name="payrollDate" required defaultValue={s?.payrollDate ?? monthStart(todayIso())} /></label>
            {type === "Earning" && <label className="check"><input type="checkbox" name="isTaxable" defaultChecked={s?.isTaxable ?? true} /> {t("structures.taxable")}</label>}
            <label>{t("acc.remark")}<input name="remark" defaultValue={s?.remark ?? ""} /></label>
          </div>
          <p className="muted small">{t("additional.hint")}</p>
        </section>
      </form>
      <section className="object-section">
        <h2>{t("additional.paste")}</h2>
        <textarea rows={4} className="mono" value={pasted} onChange={(e) => setPasted(e.target.value)} placeholder={"EMP-00001\t1500\nEMP-00002\t750"} aria-label={t("additional.paste")} />
        <div className="inline-form"><button type="button" className="secondary" disabled={!pasted.trim()} onClick={applyPaste}>{t("additional.applyPaste")}</button></div>
        {problems.length > 0 && <MessageStrip tone="critical">{t("additional.unread", { lines: problems.join(" · ") })}</MessageStrip>}
      </section>
      <section className="object-section">
        <h2>{t("nav.employees")}</h2>
        <Paged rows={active} text={(e) => `${e.number} ${e.fullName}`}>{(part) => (
          <table className="table edit-table">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fields.name")}</th><th className="num">{t("fields.amount")}</th></tr></thead>
          <tbody>
            {part.map((e) => (
              <tr key={e.id}>
                <td className="mono">{e.number}</td><td>{e.fullName}</td>
                <td><input aria-label={`${t("fields.amount")} ${e.fullName}`} className="num" type="number" min="0" step="0.01" value={amounts[e.id] ?? ""}
                  onChange={(ev) => setAmounts((a) => ({ ...a, [e.id]: ev.target.value }))} /></td>
              </tr>
            ))}
          </tbody>
          <tfoot><tr><td colSpan={2}>{t("additional.total")}</td><td className="num">{formatMoney(total)}</td></tr></tfoot>
        </table>)}</Paged>
      </section>
    </DynamicPage>
  );
}

/** One additional salary: its amounts, and submit (each employee's slip for the month takes them) or cancel. */
export function AdditionalSalaryDetail() {
  const { t } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/payroll/additional-salary/$id" });
  const navigate = useNavigate();
  const doc = useQuery({ queryKey: ["additional-salary", id], queryFn: () => api<AdditionalSalaryDto>(`/api/payroll/additional-salaries/${id}`) });
  const act = useMutation({
    mutationFn: (action: "submit" | "cancel") => post<AdditionalSalaryDto>(`/api/payroll/additional-salaries/${id}/${action}`),
    onSuccess: (a) => { queryClient.setQueryData(["additional-salary", id], a); void queryClient.invalidateQueries({ queryKey: ["additional-salaries"] }); },
  });
  if (doc.isPending) return <PageLoading />;
  if (doc.isError) return <MessageStrip tone="negative">{doc.error.message}</MessageStrip>;
  const a = doc.data;
  const may = rightsOn(me, "payroll.additional-salary");

  return (
    <ObjectPage
      steps={documentSteps(t, a.status)}
      breadcrumb={<Link to="/payroll/additional-salary">{t("nav.additionalSalary")}</Link>}
      title={`${a.component} · ${a.payrollDate.slice(0, 7)}`}
      subtitle={<span className="mono">{a.number}</span>}
      status={<ObjectStatus tone={statusTone(a.status)}>{t(`status.${a.status}`, a.status)}</ObjectStatus>}
      kpis={[
        { label: t("additional.total"), value: formatMoney(a.total) },
        { label: t("fields.type"), value: `${t(`slips.lineType.${a.type}`)}${a.type === "Earning" ? (a.isTaxable ? ` · ${t("structures.taxable")}` : ` · ${t("additional.notTaxable")}`) : ""}` },
        { label: t("additional.inSlips"), value: `${a.inSlips} / ${a.lines.length}` },
      ]}
      actions={<>
        <LifecycleActions doc={a} canWrite={may.create} open={(m) => void navigate({ to: "/payroll/additional-salary/new", search: { [m]: a.id } })}
          deletePath={`/api/payroll/additional-salaries/${a.id}`}
          onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["additional-salaries"] }); void navigate({ to: "/payroll/additional-salary" }); }} />
        {may.submit && a.status === "Draft" && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
        <More>{may.cancel && a.status === "Submitted" && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("additional.cancel")}</button>}</More>
      </>}
      messages={<>
        <AmendmentNotes doc={a} link={(to, number) => <Link to="/payroll/additional-salary/$id" params={{ id: to }}>{number}</Link>} />
        {a.status === "Submitted" && <MessageStrip tone="information">{t("additional.submittedHint")}</MessageStrip>}
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
      </>}
      sections={[{ id: "lines", title: t("nav.employees"), content: (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fields.name")}</th><th className="num">{t("fields.amount")}</th></tr></thead>
          <tbody>{a.lines.map((l) => <tr key={l.employeeId}><td className="mono">{l.employeeNumber}</td><td>{l.employeeName}</td><td className="num">{formatMoney(l.amount)}</td></tr>)}</tbody>
          <tfoot><tr><td colSpan={2}>{t("additional.total")}</td><td className="num">{formatMoney(a.total)}</td></tr></tfoot>
        </table>
      ) },
        ...relatedSection(t, id, a.number),
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "AdditionalSalary")
      ]}
    />
  );
}
