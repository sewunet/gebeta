import { useEffect, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { formSource, documentSteps } from "../../lib/lifecycle";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useSalaryStructures } from "../../lib/queries";
import { can, type EmployeeDto, type SalaryBackPaymentDto, type SalaryStructureAssignmentDto } from "../../lib/types";
import { Dialog, Fields, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, statusTone, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

/**
 * Salary back payments (replaces the custom salary_back_payment): a raise that applies from an earlier date is paid in arrears with one month's slip,
 * the tax of each month worked out again with that month's tax table (docs/ethiopia.md: back pay).
 */
/** Opens the back payment form for a draft to edit or a cancelled one to amend (from its page). */
type Basis = { mode: "edit" | "amend"; b: SalaryBackPaymentDto };

export function BackPaymentList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [creating, setCreating] = useState(false);
  const [employeeId, setEmployeeId] = useState("");
  const [basis, setBasis] = useState<Basis | null>(null);
  const was = basis?.b;
  // The back payment's own page sends ?edit= or ?amend= here, where the form is.
  const { mode, sourceId } = formSource(useSearch({ from: "/payroll/back-payments" }));
  const source = useQuery({ queryKey: ["back-payment", sourceId], queryFn: () => api<SalaryBackPaymentDto>(`/api/payroll/back-payments/${sourceId}`), enabled: !!sourceId });
  const list = useQuery({ queryKey: ["back-payments", company?.id], queryFn: () => api<SalaryBackPaymentDto[]>(`/api/payroll/back-payments?companyId=${company!.id}`), enabled: !!company });
  const employees = useQuery({ queryKey: ["employees", company?.id], queryFn: () => api<EmployeeDto[]>(`/api/core/employees?companyId=${company!.id}`), enabled: !!company && creating });
  const assignments = useQuery({ queryKey: ["assignments", employeeId], queryFn: () => api<SalaryStructureAssignmentDto[]>(`/api/payroll/employees/${employeeId}/assignments`),
    enabled: !!employeeId });
  const structures = useSalaryStructures();
  const create = useMutation({
    mutationFn: (body: object) => (basis?.mode === "edit" ? put<SalaryBackPaymentDto>(`/api/payroll/back-payments/${basis.b.id}`, body)
      : post<SalaryBackPaymentDto>("/api/payroll/back-payments", basis?.mode === "amend" ? { ...body, amendedFromId: basis.b.id } : body)),
    onSuccess: (b) => { void queryClient.invalidateQueries({ queryKey: ["back-payments"] }); void navigate({ to: "/payroll/back-payments/$id", params: { id: b.id } }); },
  });
  useEffect(() => {
    if (source.data && (mode === "edit" || mode === "amend")) {
      create.reset();
      setBasis({ mode, b: source.data });
      setEmployeeId(source.data.employeeId);
      setCreating(true);
      void navigate({ to: "/payroll/back-payments", search: {}, replace: true });
    }
  }, [source.data, mode]); // eslint-disable-line react-hooks/exhaustive-deps
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (d: string) => formatDate(d, me.calendar, am);
  const structureName = (id: string) => structures.data?.find((s) => s.id === id)?.name ?? "";
  const start = (from?: Basis) => { create.reset(); setBasis(from ?? null); setEmployeeId(from?.b.employeeId ?? ""); setCreating(true); };
  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({ employeeId, assignmentId: f.get("assignmentId"), effectiveFrom: f.get("effectiveFrom"), effectiveTo: f.get("effectiveTo"), payrollDate: f.get("payrollDate"),
      reason: f.get("reason"), reference: f.get("reference") || null });
  };

  return (
    <ListReport title={t("nav.backPayments")} tableTitle={t("nav.backPayments")} count={list.data?.length}
      toolbar={can(me, "payroll.back-payments.create") && <button onClick={() => start()}>{t("bp.new")}</button>}>
      {list.data?.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("nav.employees")}</th><th>{t("bp.period")}</th><th>{t("bp.paidWith")}</th><th className="num">{t("bp.gross")}</th>
            <th className="num">{t("bp.tax")}</th><th className="num">{t("bp.net")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.data.map((b) => (
            <tr key={b.id} className="navigable" onClick={() => void navigate({ to: "/payroll/back-payments/$id", params: { id: b.id } })}>
              <td data-label={t("fields.number")} className="mono strong-link"><Link to="/payroll/back-payments/$id" params={{ id: b.id }} className="row-link" onClick={(e) => e.stopPropagation()}>{b.number ?? t("status.Draft")}</Link><AmendmentTag doc={b} /></td>
              <td data-label={t("nav.employees")}>{b.employeeName} <span className="muted mono">{b.employeeNumber}</span></td>
              <td data-label={t("bp.period")}>{date(b.effectiveFrom)} – {date(b.effectiveTo)}</td>
              <td data-label={t("bp.paidWith")}>{date(b.payrollDate)}</td>
              <td data-label={t("bp.gross")} className="num">{formatMoney(b.totalGrossArrears)}</td>
              <td data-label={t("bp.tax")} className="num">{formatMoney(b.totalAdditionalTax)}</td>
              <td data-label={t("bp.net")} className="num strong">{formatMoney(b.netArrears)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(b.status)}>{t(`status.${b.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("bp.none")}</div>}

      <Dialog open={creating} title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t("bp.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="bp-form" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="bp-form" className="dialog-form" onSubmit={onCreate} key={was ? `${basis?.mode}-${was.id}` : "new"}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <label>{t("nav.employees")}<span className="required" aria-hidden>*</span>
            <SearchSelect value={employeeId} onChange={(e) => setEmployeeId(e.target.value)} required>
              <option value="" disabled>—</option>{employees.data?.map((e) => <option key={e.id} value={e.id}>{e.number} · {e.fullName}</option>)}
            </SearchSelect>
          </label>
          <label>{t("bp.newSalary")}<span className="required" aria-hidden>*</span>
            <select name="assignmentId" required defaultValue={employeeId === was?.employeeId ? was.assignmentId ?? "" : ""} key={`${employeeId}-${assignments.data?.length ?? 0}`}>
              <option value="" disabled>—</option>
              {[...(assignments.data ?? [])].sort((a, b) => b.fromDate.localeCompare(a.fromDate)).map((a) =>
                <option key={a.id} value={a.id}>{formatMoney(a.base)} · {structureName(a.structureId)} · {t("bp.from")} {date(a.fromDate)}</option>)}
            </select>
          </label>
          <p className="muted small">{t("bp.newSalaryHint")}</p>
          <label>{t("bp.effectiveFrom")}<DateField name="effectiveFrom" required defaultValue={was?.effectiveFrom} /></label>
          <label>{t("bp.effectiveTo")}<DateField name="effectiveTo" required defaultValue={was?.effectiveTo} /></label>
          <label>{t("bp.payrollDate")}<DateField name="payrollDate" required defaultValue={was?.payrollDate ?? todayIso()} /></label>
          <label>{t("bp.reason")}<span className="required" aria-hidden>*</span><input name="reason" required maxLength={300} placeholder={t("bp.reasonHint")} defaultValue={was?.reason ?? ""} /></label>
          <label>{t("bp.reference")}<input name="reference" maxLength={100} placeholder={t("bp.referenceHint")} defaultValue={was?.reference ?? ""} /></label>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}

/** One back payment: month by month, the old and new gross and tax (each month by its own tax table), and the arrears to pay. */
export function BackPaymentDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/payroll/back-payments/$id" });
  const [confirmCancel, setConfirmCancel] = useState(false);
  const navigate = useNavigate();
  const back = useQuery({ queryKey: ["back-payment", id], queryFn: () => api<SalaryBackPaymentDto>(`/api/payroll/back-payments/${id}`) });
  const act = useMutation({
    mutationFn: (action: "submit" | "cancel") => post<SalaryBackPaymentDto>(`/api/payroll/back-payments/${id}/${action}`),
    onSuccess: (b) => { queryClient.setQueryData(["back-payment", id], b); void queryClient.invalidateQueries({ queryKey: ["back-payments"] }); setConfirmCancel(false); },
  });
  if (back.isPending) return <PageLoading />;
  if (back.isError) return <MessageStrip tone="negative">{back.error.message}</MessageStrip>;
  const b = back.data;
  const am = i18n.language === "am";
  const date = (d: string) => formatDate(d, me.calendar, am);

  return (
    <>
      <Dialog open={confirmCancel} title={t("cancelDoc.payment")} onClose={() => setConfirmCancel(false)}
        footer={<><button className="danger" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("cancelDoc.payment")}</button><button className="secondary" onClick={() => setConfirmCancel(false)}>{t("common.close")}</button></>}>
        <p>{t("bp.cancelHint")}</p>
      </Dialog>
      <ObjectPage
        steps={documentSteps(t, b.status)}
        breadcrumb={<Link to="/payroll/back-payments">{t("nav.backPayments")}</Link>}
        title={b.number ?? t("status.Draft")}
        subtitle={<>{b.employeeName} · <span className="mono">{b.employeeNumber}</span></>}
        status={<ObjectStatus tone={statusTone(b.status)}>{t(`status.${b.status}`)}</ObjectStatus>}
        kpis={[
          { label: t("bp.gross"), value: formatMoney(b.totalGrossArrears) },
          { label: t("bp.tax"), value: formatMoney(b.totalAdditionalTax) },
          { label: t("bp.otherDeductions"), value: formatMoney(b.totalOtherDeductions) },
          { label: t("bp.net"), value: formatMoney(b.netArrears) },
        ]}
        actions={<>
          <LifecycleActions doc={b} canWrite={can(me, "payroll.back-payments.create")} open={(m) => void navigate({ to: "/payroll/back-payments", search: { [m]: b.id } })}
            deletePath={`/api/payroll/back-payments/${b.id}`}
            onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["back-payments"] }); void navigate({ to: "/payroll/back-payments", search: {} }); }} />
          {b.status === "Draft" && can(me, "payroll.back-payments.submit") && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
          <More>{b.status === "Submitted" && can(me, "payroll.back-payments.cancel") && <button className="secondary" onClick={() => setConfirmCancel(true)}>{t("cancelDoc.payment")}</button>}</More>
        </>}
        messages={<>
          <AmendmentNotes doc={b} link={(to, number) => <Link to="/payroll/back-payments/$id" params={{ id: to }}>{number}</Link>} />
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          {b.status === "Draft" && <MessageStrip tone="critical">{t("bp.draftHint", { date: date(b.payrollDate) })}</MessageStrip>}
        </>}
        sections={[
          { id: "months", title: t("bp.months"), content: (
            <table className="table responsive">
              <thead><tr><th>{t("bp.month")}</th><th>{t("bp.taxTable")}</th><th className="num">{t("bp.oldGross")}</th><th className="num">{t("bp.newGross")}</th>
                <th className="num">{t("bp.oldTax")}</th><th className="num">{t("bp.newTax")}</th><th className="num">{t("bp.gross")}</th><th className="num">{t("bp.tax")}</th><th className="num">{t("bp.net")}</th></tr></thead>
              <tbody>{b.months.map((m) => (
                <tr key={m.periodStart}>
                  <td data-label={t("bp.month")}>{m.ethiopianMonth}<span className="muted small mono"> · {m.source}</span></td>
                  <td data-label={t("bp.taxTable")} className="small">{m.taxTable}</td>
                  <td data-label={t("bp.oldGross")} className="num">{formatMoney(m.oldGross)}</td>
                  <td data-label={t("bp.newGross")} className="num">{formatMoney(m.newGross)}</td>
                  <td data-label={t("bp.oldTax")} className="num">{formatMoney(m.oldTax)}</td>
                  <td data-label={t("bp.newTax")} className="num">{formatMoney(m.newTax)}</td>
                  <td data-label={t("bp.gross")} className="num">{formatMoney(m.grossArrears)}</td>
                  <td data-label={t("bp.tax")} className="num">{formatMoney(m.additionalTax)}</td>
                  <td data-label={t("bp.net")} className="num strong">{formatMoney(m.netArrears)}</td>
                </tr>
              ))}</tbody>
              <tfoot><tr><td colSpan={6}>{t("common.total")}</td><td className="num">{formatMoney(b.totalGrossArrears)}</td><td className="num">{formatMoney(b.totalAdditionalTax)}</td>
                <td className="num">{formatMoney(b.netArrears)}</td></tr></tfoot>
            </table>
          ) },
          { id: "entries", title: t("bp.entries"), hidden: b.entries.length === 0, content: (
            <table className="table">
              <thead><tr><th>{t("fields.name")}</th><th>{t("fields.type")}</th><th className="num">{t("cash.amount")}</th><th /></tr></thead>
              <tbody>{b.entries.map((e, i) => (
                <tr key={i}><td>{e.name} <span className="muted mono">{e.abbreviation}</span></td><td>{e.type}</td><td className="num">{formatMoney(e.amount)}</td>
                  <td>{e.salarySlipId && <Link to="/payroll/slips/$id" params={{ id: e.salarySlipId }}>{t("bp.onSlip")}</Link>}</td></tr>
              ))}</tbody>
            </table>
          ) },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("bp.period"), value: `${date(b.effectiveFrom)} – ${date(b.effectiveTo)}` },
              { label: t("bp.newBase"), value: formatMoney(b.newBase) },
              { label: t("bp.payrollDate"), value: date(b.payrollDate) },
              { label: t("bp.reason"), value: b.reason },
              { label: t("bp.reference"), value: b.reference },
              { label: t("bp.employerContributions"), value: formatMoney(b.totalEmployerContributions) },
            ]} />
          ) },
          ...historySection(t, me, id, "SalaryBackPayment"),
        ]}
      />
    </>
  );
}
