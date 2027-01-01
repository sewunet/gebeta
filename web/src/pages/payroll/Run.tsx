import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, del, download, post } from "../../lib/api";
import { formatDate, formatMoney } from "../../lib/ethiopian";
import { can, rightsOn, type PayrollRunDto } from "../../lib/types";
import { DynamicPage, FilterBar, FilterField, MessageStrip, ObjectStatus, statusTone } from "../../ui/fiori";
import { currentMonth, monthRange } from "./month";
import { RunChecks, useRunChecks } from "./RunChecks";
import { RunComparison } from "./RunComparison";

/** The month's payroll run as a three-step process (create, generate slips, submit), with the declaration files. */
export function Run() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [month, setMonth] = useState(currentMonth());
  const [picked, setRun] = useState<PayrollRunDto | null>(null);
  const [confirming, setConfirming] = useState(false);
  const { start, end } = monthRange(month);
  // The month's run, if it was started before (one run per month): coming back to this page continues it.
  const runs = useQuery({ queryKey: ["payroll-runs", company?.id], queryFn: () => api<PayrollRunDto[]>(`/api/payroll/runs?companyId=${company!.id}`), enabled: !!company });
  const existing = runs.data?.find((r) => r.status !== "Cancelled" && r.periodStart <= end && r.periodEnd >= start) ?? null;
  const run = picked ?? existing;
  const checks = useRunChecks(run);

  const step = useMutation({
    mutationFn: async (action: "create" | "generate" | "submit") =>
      action === "create"
        ? post<PayrollRunDto>("/api/payroll/runs", { companyId: company!.id, periodStart: start, periodEnd: end })
        : post<PayrollRunDto>(`/api/payroll/runs/${run!.id}/${action}`),
    onSuccess: (r) => { setRun(r); setConfirming(false); void queryClient.invalidateQueries({ queryKey: ["slips"] }); void queryClient.invalidateQueries({ queryKey: ["payroll-runs"] }); },
  });

  // A draft run is deleted with the draft slips it made; a submitted run stays, and wrong slips are cancelled and amended one by one.
  const remove = useMutation({
    mutationFn: () => del(`/api/payroll/runs/${run!.id}`),
    onSuccess: () => { setRun(null); void queryClient.invalidateQueries({ queryKey: ["slips"] }); void queryClient.invalidateQueries({ queryKey: ["payroll-runs"] }); },
  });

  if (!company) return <p>{t("common.noCompany")}</p>;
  const query = `companyId=${company.id}&periodStart=${start}&periodEnd=${end}&format=csv`;
  const may = rightsOn(me, "payroll.runs");
  const stage = !run ? 0 : !run.slipsGenerated ? 1 : run.status === "Draft" ? 2 : 3;
  const steps = [
    { label: t("run.create"), action: "create" as const, enabled: !run },
    { label: t("run.generate"), action: "generate" as const, enabled: !!run && !run.slipsGenerated },
    { label: t("run.submit"), action: "submit" as const, enabled: !!run?.slipsGenerated && run.status === "Draft" },
  ];

  return (
    <DynamicPage
      title={t("nav.payrollRun")}
      subtitle={<>{company.name}{run && <><span className="mono">{run.number}</span><ObjectStatus tone={statusTone(run.status)}>{t(`status.${run.status}`)}</ObjectStatus></>}</>}
      actions={<>
        {run?.slipsGenerated && <button className="secondary" onClick={() => void navigate({ to: "/payroll/slips" })}>{t("nav.salarySlips")}</button>}
        {run?.status === "Draft" && may.create && <button className="danger" data-confirm={t("run.confirmDelete")} data-confirm-label={t("lifecycle.delete")}
          onClick={() => remove.mutate()} disabled={remove.isPending}>{t("lifecycle.delete")}</button>}
      </>}
      header={<>
        <FilterBar>
          <FilterField label={t("common.month")}><input type="month" value={month} onChange={(e) => { setMonth(e.target.value); setRun(null); setConfirming(false); }} /></FilterField>
        </FilterBar>
        {run && (
          <div className="kpis kpis-gap">
            <div className="kpi"><div className="kpi-label">{t("run.slips")}</div><div className="kpi-value">{run.slipCount}</div></div>
            <div className="kpi"><div className="kpi-label">{t("fields.gross")}</div><div className="kpi-value">{formatMoney(run.totalGross)}</div></div>
            <div className="kpi"><div className="kpi-label">{t("fields.net")}</div><div className="kpi-value positive">{formatMoney(run.totalNet)}</div></div>
          </div>
        )}
      </>}
    >
      <MessageStrip tone="information">{t("run.explain")}</MessageStrip>
      {step.isError && <MessageStrip tone="negative">{step.error.message}</MessageStrip>}
      {remove.isError && <MessageStrip tone="negative">{remove.error.message}</MessageStrip>}
      {run?.status === "Submitted" && <MessageStrip tone="information">{t("run.noCancel")}</MessageStrip>}
      {run && run.issues.length > 0 && (
        <MessageStrip tone="critical">
          <strong>{t("run.issues")}:</strong> {run.issues.map((i) => `${i.employeeName} (${i.reason})`).join("; ")}
        </MessageStrip>
      )}

      <section className="object-section">
        <h2>{t("run.process")}</h2>
        <ol className="process-flow">
          {steps.map((s, i) => (
            <li key={s.action} className={i < stage ? "done" : i === stage ? "current" : ""}>
              <span className="step-no">{i < stage ? "✓" : i + 1}</span>
              <span className="step-label">{s.label}</span>
              {(s.action === "submit" ? may.submit : s.action === "create" ? may.create : may.edit) && i === stage && <button onClick={() => (s.action === "submit" && (checks.data?.flaggedEmployees ?? 0) > 0 ? setConfirming(true) : step.mutate(s.action))}
                disabled={!s.enabled || step.isPending || (s.action === "submit" && checks.isPending)}>{s.label}</button>}
            </li>
          ))}
        </ol>
      </section>

      {confirming && checks.data && (
        <MessageStrip tone={checks.data.errors > 0 ? "negative" : "critical"}>
          {t("checks.confirm", { count: checks.data.flaggedEmployees })}{" "}
          <button onClick={() => step.mutate("submit")} disabled={step.isPending}>{t("checks.submitAnyway")}</button>{" "}
          <button className="secondary" onClick={() => setConfirming(false)}>{t("common.cancel")}</button>
        </MessageStrip>
      )}

      {run?.slipsGenerated && <RunChecks run={run} />}
      {run?.slipsGenerated && <RunComparison run={run} />}

      {(runs.data?.length ?? 0) > 0 && (
        <section className="object-section">
          <h2>{t("run.recent")}</h2>
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("run.period")}</th><th className="num">{t("run.slips")}</th><th className="num">{t("fields.net")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{runs.data!.slice(0, 12).map((r) => (
              <tr key={r.id} className="navigable" tabIndex={0} aria-current={r.id === run?.id ? "true" : undefined}
                onClick={() => { setMonth(r.periodStart.slice(0, 7)); setRun(r); setConfirming(false); }}
                onKeyDown={(e) => { if (e.key === "Enter") { setMonth(r.periodStart.slice(0, 7)); setRun(r); setConfirming(false); } }}>
                <td data-label={t("fields.number")} className="mono strong-link">{r.number}</td>
                <td data-label={t("run.period")}>{formatDate(r.periodStart, me.calendar, i18n.language === "am")} – {formatDate(r.periodEnd, me.calendar, i18n.language === "am")}</td>
                <td data-label={t("run.slips")} className="num">{r.slipCount}</td>
                <td data-label={t("fields.net")} className="num">{formatMoney(r.totalNet)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={statusTone(r.status)}>{t(`status.${r.status}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        </section>
      )}

      {can(me, "payroll.reports.read") && (
        <section className="object-section">
          <h2>{t("run.reports")}</h2>
          <div className="inline-fields">
            <button className="secondary" onClick={() => void download(`/api/payroll/reports/income-tax?${query}`, `income-tax-${month}.csv`)}>{t("run.incomeTax")} (CSV)</button>
            <button className="secondary" onClick={() => void download(`/api/payroll/reports/pension?${query}`, `pension-${month}.csv`)}>{t("run.pension")} (CSV)</button>
            <button className="secondary" onClick={() => void download(`/api/payroll/reports/bank-transfer?${query}`, `bank-transfer-${month}.csv`)}>{t("run.bank")} (CSV)</button>
          </div>
        </section>
      )}
    </DynamicPage>
  );
}
