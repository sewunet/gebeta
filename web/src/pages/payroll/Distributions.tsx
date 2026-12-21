import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { can, rightsOn, type SalaryPaymentDistributionDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { SearchSelect } from "../../ui/SearchSelect";

const TONE: Record<SalaryPaymentDistributionDto["status"], Tone> = { Draft: "critical", Approved: "positive", Rejected: "negative", Cancelled: "neutral" };

/** Part of net pay in cash, the rest by bank transfer, for an approved period (the bank transfer list splits it). */
export function Distributions() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const [status, setStatus] = useState("");
  const [requesting, setRequesting] = useState(false);
  const [rejecting, setRejecting] = useState<SalaryPaymentDistributionDto | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "payroll.distributions");
  const approve = can(me, "payroll.distributions.approve");
  const list = useQuery({ queryKey: ["distributions", company?.id],
    queryFn: () => api<SalaryPaymentDistributionDto[]>(`/api/payroll/distributions?companyId=${company!.id}`), enabled: !!company });
  const done = (d: SalaryPaymentDistributionDto) => { setNotice(`${d.number}: ${t(`distributions.status.${d.status}`)}`); void queryClient.invalidateQueries({ queryKey: ["distributions"] }); };
  const request = useMutation({ mutationFn: (body: object) => post<SalaryPaymentDistributionDto>("/api/payroll/distributions", body),
    onSuccess: (d) => { setRequesting(false); done(d); } });
  const act = useMutation({ mutationFn: ({ id, action, reason }: { id: string; action: "approve" | "reject" | "cancel"; reason?: string }) =>
    post<SalaryPaymentDistributionDto>(`/api/payroll/distributions/${id}/${action}`, reason ? { reason } : undefined),
    onSuccess: (d) => { setRejecting(null); done(d); } });
  const rows = useMemo(() => (list.data ?? []).filter((d) => !status || d.status === status), [list.data, status]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");

  const onRequest = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    request.mutate({ employeeId: f.get("employeeId"), effectiveFrom: f.get("effectiveFrom"), effectiveTo: f.get("effectiveTo") || null,
      cashAmount: Number(f.get("cashAmount")), reason: (f.get("reason") as string).trim() || null });
  };
  const onReject = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    act.mutate({ id: rejecting!.id, action: "reject", reason: new FormData(e.currentTarget).get("reason") as string });
  };

  return (
    <>
      <ListReport
        title={t("nav.distributions")}
        filters={<FilterBar><FilterField label={t("fields.status")}>
          <select value={status} onChange={(e) => setStatus(e.target.value)}>
            <option value="">{t("ui.all")}</option>
            {(Object.keys(TONE) as SalaryPaymentDistributionDto["status"][]).map((s) => <option key={s} value={s}>{t(`distributions.status.${s}`)}</option>)}
          </select>
        </FilterField></FilterBar>}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {act.isError && !rejecting && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
        tableTitle={t("nav.distributions")}
        count={rows.length}
        toolbar={may.create && <button onClick={() => { request.reset(); setRequesting(true); }}>{t("distributions.request")}</button>}
      >
        <p className="muted small">{t("distributions.hint")}</p>
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th className="num">{t("distributions.cashAmount")}</th>
              <th>{t("distributions.period")}</th><th>{t("distributions.reason")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{rows.map((d) => (
              <tr key={d.id}>
                <td data-label={t("fields.number")} className="mono">{d.number}</td>
                <td data-label={t("fields.employee")}>{d.employeeName}</td>
                <td data-label={t("distributions.cashAmount")} className="num">{formatMoney(d.cashAmount)}</td>
                <td data-label={t("distributions.period")}>{date(d.effectiveFrom)} – {d.effectiveTo ? date(d.effectiveTo) : t("distributions.untilCancelled")}</td>
                <td data-label={t("distributions.reason")}>{d.reason}{d.rejectionReason && <div className="muted small">{t("distributions.rejectedBecause", { reason: d.rejectionReason })}</div>}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[d.status]}>{t(`distributions.status.${d.status}`)}</ObjectStatus>
                  {d.decidedBy && <div className="muted small">{d.decidedBy}</div>}</td>
                <td className="actions">
                  {approve && d.status === "Draft" && <>
                    <button className="link-button" onClick={() => act.mutate({ id: d.id, action: "approve" })} disabled={act.isPending}>{t("distributions.approve")}</button>
                    <button className="link-button" onClick={() => { act.reset(); setRejecting(d); }}>{t("distributions.reject")}</button>
                  </>}
                  {may.cancel && (d.status === "Draft" || d.status === "Approved") &&
                    <button data-confirm={t("ui.confirmCancel")} className="link-button" onClick={() => act.mutate({ id: d.id, action: "cancel" })} disabled={act.isPending}>{t("cancelDoc.distribution")}</button>}
                </td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={requesting} title={t("distributions.request")} onClose={() => setRequesting(false)}
        footer={<><button type="submit" form="distribution-request" disabled={request.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setRequesting(false)}>{t("common.cancel")}</button></>}>
        <form id="distribution-request" className="dialog-form" onSubmit={onRequest}>
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <SearchSelect name="employeeId" required defaultValue=""><option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active").map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</SearchSelect>
          </label>
          <label>{t("distributions.cashAmount")}<span className="required" aria-hidden>*</span><input type="number" name="cashAmount" min={0.01} step="0.01" required /></label>
          <label>{t("distributions.from")}<span className="required" aria-hidden>*</span><DateField name="effectiveFrom" defaultValue={todayIso()} required /></label>
          <label>{t("distributions.to")}<DateField name="effectiveTo" /></label>
          <label>{t("distributions.reason")}<textarea name="reason" rows={2} maxLength={500} /></label>
          {request.isError && <MessageStrip tone="negative">{request.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!rejecting} title={`${t("distributions.reject")} ${rejecting?.number ?? ""}`} onClose={() => setRejecting(null)}
        footer={<><button type="submit" form="distribution-reject" disabled={act.isPending}>{t("distributions.reject")}</button>
          <button className="secondary" onClick={() => setRejecting(null)}>{t("common.cancel")}</button></>}>
        <form id="distribution-reject" className="dialog-form" onSubmit={onReject}>
          <label>{t("distributions.reason")}<span className="required" aria-hidden>*</span><textarea name="reason" rows={2} maxLength={500} required /></label>
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}
