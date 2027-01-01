import { useDeferredValue, useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { api, post } from "../../lib/api";
import { formatMoney, todayIso } from "../../lib/ethiopian";
import type { AppraisalPreviewDto, LoanDto, MeDto } from "../../lib/types";
import { Dialog, Fields, MessageStrip } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { fieldsOf, pct } from "./shared";

export type Decision = "appraise" | "approve" | "reject" | "agreement";

/** Whether this person may not decide the loan: they entered or appraised it and the institution keeps the maker-checker rule. */
export function selfDecision(l: LoanDto, me: MeDto): "entered" | "appraised" | null {
  if (l.rules.allowSelfApproval) return null;
  const same = (who?: string | null) => !!who && who.toLowerCase() === me.username.toLowerCase();
  return same(l.enteredBy) ? "entered" : same(l.appraisal?.appraisedBy) ? "appraised" : null;
}

/** Whether the amount goes to the credit committee, whose resolution is then quoted. */
export const forCommittee = (l: LoanDto, amount: number) => l.rules.committeeThreshold != null && amount >= l.rules.committeeThreshold;

/** The appraisal, approval, rejection and signed agreement of an application, each in its dialog. */
export function DecisionDialog({ loan: l, acting, onClose, onDone }: { loan: LoanDto; acting: Decision | null; onClose: () => void; onDone: (l: LoanDto) => void }) {
  const { t } = useTranslation();
  const act = useMutation({ mutationFn: ({ path, body }: { path: string; body: object }) => post<LoanDto>(`/api/microfinance/loans/${l.id}/${path}`, body), onSuccess: onDone });
  const [income, setIncome] = useState(l.appraisal ? String(l.appraisal.monthlyIncome) : "");
  const [obligations, setObligations] = useState(l.appraisal ? String(l.appraisal.otherObligations) : "0");
  const [amount, setAmount] = useState(String(l.appraisal?.recommendedAmount ?? l.requestedAmount));
  const query = useDeferredValue(`income=${Number(income) || 0}&obligations=${Number(obligations) || 0}&amount=${Number(amount) || l.requestedAmount}`);
  const preview = useQuery({
    queryKey: ["mf-appraisal", l.id, query],
    queryFn: () => api<AppraisalPreviewDto>(`/api/microfinance/loans/${l.id}/appraisal?${query}`),
    enabled: acting === "appraise" && Number(income) > 0, retry: false, placeholderData: (p) => p,
  });
  const ceiling = l.appraisal?.recommendedAmount ?? l.requestedAmount;
  const [approved, setApproved] = useState(String(ceiling));
  const close = () => { act.reset(); onClose(); };
  const p = preview.data;
  const ratioTone = p?.maxDebtServiceRatio != null && p.debtServiceRatio > p.maxDebtServiceRatio ? "negative" : "positive";

  return (
    <Dialog open={acting !== null} wide={acting === "appraise"} title={acting ? t(`mf.acts.${acting}`) : ""} onClose={close} footer={<>
      {act.isError && <span className="error">{act.error.message}</span>}
      <button type="submit" form="decision-form" className={acting === "reject" ? "danger" : undefined} disabled={act.isPending}>{acting ? t(`mf.acts.${acting}`) : ""}</button>
      <button className="secondary" onClick={close}>{t("common.cancel")}</button>
    </>}>
      <form id="decision-form" className="form-columns" key={acting ?? "none"} onSubmit={(e) => {
        e.preventDefault();
        const f = fieldsOf(e.currentTarget);
        if (acting === "appraise") act.mutate({ path: "appraise", body: { monthlyIncome: Number(f.income), otherObligations: Number(f.obligations ?? 0),
          recommendedAmount: f.recommended ? Number(f.recommended) : null, notes: f.notes ?? null, on: f.on } });
        if (acting === "approve") act.mutate({ path: "approve", body: { amount: Number(f.amount), annualRate: f.annualRate ? Number(f.annualRate) / 100 : null,
          committeeReference: f.committee ?? null, note: f.note ?? null, on: f.on } });
        if (acting === "reject") act.mutate({ path: "reject", body: { reason: f.reason, on: f.on } });
        if (acting === "agreement") act.mutate({ path: "agreement", body: { signedOn: f.on, reference: f.reference ?? null } });
      }}>
        <label>{t(acting === "agreement" ? "mf.signedOn" : "fleet.date")}<span className="required" aria-hidden>*</span><DateField name="on" required defaultValue={todayIso()} /></label>
        {acting === "appraise" && <>
          <label>{t("mf.monthlyIncome")}<span className="required" aria-hidden>*</span><input type="number" name="income" step="0.01" min="0.01" required autoFocus
            value={income} onChange={(e) => setIncome(e.target.value)} title={t("mf.monthlyIncomeHint")} /></label>
          <label>{t("mf.otherObligations")}<input type="number" name="obligations" step="0.01" min="0" value={obligations} onChange={(e) => setObligations(e.target.value)}
            title={t("mf.otherObligationsHint")} /></label>
          <label>{t("mf.recommendedAmount")}<input type="number" name="recommended" step="0.01" min="0.01" max={l.requestedAmount} value={amount}
            onChange={(e) => setAmount(e.target.value)} /></label>
          <label className="wide">{t("mf.appraisalNotes")}<textarea name="notes" rows={2} defaultValue={l.appraisal?.notes ?? ""} placeholder={t("mf.appraisalNotesHint")} /></label>
        </>}
        {acting === "approve" && <>
          <label>{t("mf.approvedAmount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" step="0.01" min="0.01" max={ceiling} required autoFocus
            value={approved} onChange={(e) => setApproved(e.target.value)} /></label>
          <label>{t("mf.annualRatePct")}<input type="number" name="annualRate" step="0.01" min="0" placeholder={pct(l.annualRate).replace("%", "")} /></label>
          {forCommittee(l, Number(approved)) && <label>{t("mf.committeeReference")}<span className="required" aria-hidden>*</span>
            <input name="committee" required placeholder={t("mf.committeeReferenceHint")} /></label>}
          <label className="wide">{t("mf.approvalNote")}<input name="note" /></label>
        </>}
        {acting === "reject" && <label className="wide">{t("mf.rejectionReason")}<span className="required" aria-hidden>*</span>
          <textarea name="reason" rows={2} required autoFocus placeholder={t("mf.rejectionReasonHint")} /></label>}
        {acting === "agreement" && <label>{t("mf.agreementReference")}<input name="reference" autoFocus placeholder="AGR-0001" /></label>}
      </form>
      {acting === "appraise" && preview.isError && Number(income) > 0 && <MessageStrip tone="negative">{preview.error.message}</MessageStrip>}
      {acting === "appraise" && p && Number(income) > 0 && <>
        <Fields items={[
          { label: t("mf.proposedInstalment"), value: `${formatMoney(p.proposedInstalment)} ${t("mf.aMonth")}` },
          { label: t("mf.existingInstalments"), value: formatMoney(p.existingInstalments) },
          { label: t("mf.debtServiceRatio"), value: <span className={ratioTone === "negative" ? "error" : undefined}>{pct(p.debtServiceRatio)}
            {p.maxDebtServiceRatio != null && ` / ${pct(p.maxDebtServiceRatio)}`}</span> },
          { label: t("mf.affordableInstalment"), value: p.affordableInstalment != null ? formatMoney(p.affordableInstalment) : null, hidden: p.affordableInstalment == null },
          { label: t("mf.maxByAffordability"), value: p.maxByAffordability != null ? formatMoney(p.maxByAffordability) : null, hidden: p.maxByAffordability == null },
          { label: t("mf.maxBySavings"), value: p.maxBySavings != null ? `${formatMoney(p.maxBySavings)} (${formatMoney(p.compulsorySavings)})` : null, hidden: p.maxBySavings == null },
          { label: t("mf.maxByProduct"), value: p.maxByProduct != null ? formatMoney(p.maxByProduct) : null, hidden: p.maxByProduct == null },
          { label: t("mf.maxEligible"), value: <strong>{formatMoney(p.maxEligible)}</strong> },
        ]} />
        {p.otherLoans.length > 0 && <p className="muted small">{t("mf.otherLoans")}: {p.otherLoans.map((o) =>
          `${o.number ?? "—"} (${t(`mf.loanStatus.${o.status}`)}, ${formatMoney(o.monthlyInstalment)} ${t("mf.aMonth")})`).join(", ")}</p>}
        {p.maxEligible < l.requestedAmount && <MessageStrip tone="critical">{t("mf.lessThanAsked", { asked: formatMoney(l.requestedAmount), most: formatMoney(p.maxEligible) })}</MessageStrip>}
      </>}
      {acting === "appraise" && <p className="muted small">{t("mf.appraiseHint")}</p>}
      {acting === "approve" && <p className="muted small">{t("mf.approveHint", { most: formatMoney(ceiling) })}
        {l.rules.committeeThreshold != null && ` ${t("mf.committeeHint", { amount: formatMoney(l.rules.committeeThreshold) })}`}</p>}
      {acting === "reject" && <p className="muted small">{t("mf.rejectHint")}</p>}
      {acting === "agreement" && <p className="muted small">{t("mf.agreementHint")}</p>}
    </Dialog>
  );
}
