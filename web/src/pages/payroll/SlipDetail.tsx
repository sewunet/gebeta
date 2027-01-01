import { useState } from "react";
import { documentSteps } from "../../lib/lifecycle";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney } from "../../lib/ethiopian";
import { can, type SalarySlipDto } from "../../lib/types";
import { Fields, MessageStrip, More, ObjectPage, ObjectStatus, statusTone, PageLoading } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { AmendmentNotes, LifecycleActions } from "../../app/Lifecycle";
import { attachmentsSection } from "../../app/attachments";
import { relatedSection } from "../../app/related";

/** Object page of one salary slip: pay figures in the header, earnings, deductions and employer contributions below. */
export function SlipDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const { id } = useParams({ from: "/payroll/slips/$id" });
  const queryClient = useQueryClient();
  const [notice, setNotice] = useState<string | null>(null);
  const navigate = useNavigate();
  const slip = useQuery({ queryKey: ["slip", id], queryFn: () => api<SalarySlipDto>(`/api/payroll/salary-slips/${id}`) });
  const act = useMutation({
    mutationFn: (action: "submit" | "cancel") => post<SalarySlipDto>(`/api/payroll/salary-slips/${id}/${action}`),
    onSuccess: (updated) => {
      queryClient.setQueryData(["slip", id], updated);
      void queryClient.invalidateQueries({ queryKey: ["slips"] });
      setNotice(t(updated.status === "Cancelled" ? "slips.cancelled" : "slips.submitted", { number: updated.number }));
    },
  });

  // A slip is worked out, not typed: the corrected slip is made again from the salary and the month's pay, with the cancelled one's days.
  const remake = useMutation({
    mutationFn: (was: SalarySlipDto) => post<SalarySlipDto>("/api/payroll/salary-slips", { employeeId: was.employeeId, periodStart: was.periodStart, periodEnd: was.periodEnd,
      paymentDays: was.paymentDays, totalWorkingDays: was.totalWorkingDays, amendedFromId: was.id }),
    onSuccess: (made) => { void queryClient.invalidateQueries({ queryKey: ["slips"] }); void navigate({ to: "/payroll/slips/$id", params: { id: made.id } }); },
  });

  if (slip.isPending) return <PageLoading />;
  if (slip.isError) return <MessageStrip tone="negative">{slip.error.message}</MessageStrip>;
  const s = slip.data;
  const am = i18n.language === "am";
  const lines = (type: string) => s.lines.filter((l) => l.type === type);
  const table = (type: string, total?: number) => {
    const rows = lines(type);
    return rows.length ? (
      <table className="table">
        <tbody>{rows.map((l, i) => (
          <tr key={`${l.abbreviation}-${i}`}><td title={l.formula}>{l.component}</td><td className="mono muted small">{l.abbreviation}</td><td className="num">{formatMoney(l.amount)}</td></tr>
        ))}</tbody>
        {total !== undefined && <tfoot><tr><td colSpan={2}>{t("common.total")}</td><td className="num">{formatMoney(total)}</td></tr></tfoot>}
      </table>
    ) : <div className="empty">{t("common.empty")}</div>;
  };

  return (
    <ObjectPage
      steps={documentSteps(t, s.status)}
      breadcrumb={<Link to="/payroll/slips">{t("nav.salarySlips")}</Link>}
      title={s.employeeName}
      subtitle={<><span className="mono">{s.number}</span> · {s.ethiopianPeriod}</>}
      status={<ObjectStatus tone={statusTone(s.status)}>{t(`status.${s.status}`)}</ObjectStatus>}
      kpis={[
        { label: t("fields.gross"), value: formatMoney(s.grossPay) },
        { label: t("fields.deductions"), value: formatMoney(s.totalDeductions) },
        { label: t("fields.net"), value: formatMoney(s.netPay), tone: "positive" },
        { label: t("fields.employer"), value: formatMoney(s.employerContributions) },
      ]}
      actions={<>
        {!s.isHistory && <LifecycleActions doc={s} canWrite={can(me, "payroll.salary-slips.create")} canEdit={s.status !== "Draft"} open={() => remake.mutate(s)}
          deletePath={`/api/payroll/salary-slips/${s.id}`} onDeleted={() => { void queryClient.invalidateQueries({ queryKey: ["slips"] }); void navigate({ to: "/payroll/slips" }); }} />}
        {s.status === "Draft" && can(me, "payroll.salary-slips.submit") && <button onClick={() => act.mutate("submit")} disabled={act.isPending}>{t("slips.submit")}</button>}
        <More>{s.status === "Submitted" && !s.isHistory && can(me, "payroll.salary-slips.cancel") && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate("cancel")} disabled={act.isPending}>{t("slips.cancelSlip")}</button>}</More>
      </>}
      messages={<>
        {s.isHistory && <MessageStrip tone="information">{t("slips.history")}</MessageStrip>}
        <AmendmentNotes doc={s} link={(to, number) => <Link to="/payroll/slips/$id" params={{ id: to }}>{number}</Link>} />
        {s.status === "Draft" && !s.isHistory && <MessageStrip tone="information">{t("slips.draftHint")}</MessageStrip>}
        {remake.isError && <MessageStrip tone="negative">{remake.error.message}</MessageStrip>}
        {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
      </>}
      sections={[
        { id: "general", title: t("ui.general"), content: (
          <Fields items={[
            { label: t("fields.employee"), value: <>{s.employeeName} <span className="mono muted">{s.employeeNumber}</span></> },
            { label: t("fields.period"), value: `${formatDate(s.periodStart, me.calendar, am)} – ${formatDate(s.periodEnd, me.calendar, am)}` },
            { label: t("slips.structure"), value: s.structureName },
            { label: t("fields.paymentDays"), value: `${s.paymentDays} / ${s.totalWorkingDays}` },
            { label: t("fields.taxTable"), value: s.taxTable },
          ]} />
        ) },
        { id: "earnings", title: t("slips.earnings"), content: table("Earning", s.grossPay) },
        { id: "deductions", title: t("fields.deductions"), content: table("Deduction", s.totalDeductions) },
        { id: "employer", title: t("fields.employer"), content: table("EmployerContribution", s.employerContributions) },
        ...relatedSection(t, id, s.number),
        ...attachmentsSection(t, me, id),
        ...historySection(t, me, id, "SalarySlip")
      ]}
    />
  );
}
