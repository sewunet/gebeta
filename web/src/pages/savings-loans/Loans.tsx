import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { formSource, keepsParticulars } from "../../lib/lifecycle";
import { can, type EmployeeDto, type LoanDto, type LoanRecoveryDto, type MfRepaymentDto, type LoanStatus, type RepaymentFrequency } from "../../lib/types";
import { Dialog, DynamicPage, Fields, FilterBar, FilterField, FormStep, FormStepFooter, FormStepper, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, useFormSteps, type LifeStep, PageLoading } from "../../ui/fiori";
import { AmendmentNotes, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { DateField } from "../../app/DateField";
import { historySection } from "../../app/history";
import { attachmentsSection } from "../../app/attachments";
import { AccountPicker } from "../fleet/shared";
import { CLASS_TONE, INSTALLMENT_TONE, LOAN_TONE, fieldsOf, invalidateMicrofinance, pct, useBranches, useLoanProducts, useMembers } from "./shared";
import { DecisionDialog, selfDecision, type Decision } from "./LoanDecision";
import { EligibilityChecks } from "./Eligibility";
import { FollowUpDialog, FollowUpLog } from "./Collections";

const STATUSES: LoanStatus[] = ["Applied", "Appraised", "Approved", "Active", "Closed", "WrittenOff", "Rejected", "Cancelled"];
export const FREQUENCIES: RepaymentFrequency[] = ["Monthly", "Fortnightly", "Weekly"];

/** Loans from application to the last repayment, with what is outstanding and how late. */
export function LoanList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [status, setStatus] = useState("");
  const [branchId, setBranchId] = useState("");
  const [search, setSearch] = useState("");
  const branches = useBranches();
  const loans = useQuery({
    queryKey: ["mf-loans", company?.id, status, branchId],
    queryFn: () => api<LoanDto[]>(`/api/microfinance/loans?companyId=${company!.id}${status ? `&status=${status}` : ""}${branchId ? `&branchId=${branchId}` : ""}`),
    enabled: !!company,
  });
  const rows = useMemo(() => (loans.data ?? []).filter((l) => !search.trim()
    || [l.memberName, l.memberNumber, l.number, l.purpose].some((x) => x?.toLowerCase().includes(search.trim().toLowerCase()))), [loans.data, search]);
  const active = rows.filter((l) => l.status === "Active");
  const outstanding = active.reduce((s, l) => s + l.outstanding, 0);
  const late = active.filter((l) => l.daysInArrears > 0).length;
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.mfLoans")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} /></FilterField>
          <FilterField label={t("fields.status")}>
            <select value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">{t("ui.all")}</option>{STATUSES.map((s) => <option key={s} value={s}>{t(`mf.loanStatus.${s}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("mf.branch")}>
            <select value={branchId} onChange={(e) => setBranchId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{branches.data?.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={active.length > 0 && <MessageStrip tone={late ? "critical" : "information"}>{t("mf.loanTotals", { count: active.length, outstanding: formatMoney(outstanding), late })}</MessageStrip>}
      tableTitle={t("nav.mfLoans")}
      count={rows.length}
      toolbar={can(me, "microfinance.loans.create") && <button onClick={() => void navigate({ to: "/savings-loans/loans/new" })}>{t("mf.applyLoan")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("mf.member")}</th><th>{t("mf.product")}</th><th>{t("mf.appliedOn")}</th><th className="num">{t("mf.principal")}</th>
            <th className="num">{t("mf.outstanding")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((l) => (
            <tr key={l.id} className="navigable" onClick={() => void navigate({ to: "/savings-loans/loans/$id", params: { id: l.id } })}>
              <td data-label={t("fields.number")}><Link to="/savings-loans/loans/$id" params={{ id: l.id }} className="row-link" onClick={(e) => e.stopPropagation()}>
                <span className="mono strong-link">{l.number ?? t("status.Draft")}</span></Link></td>
              <td data-label={t("mf.member")} className="strong">{l.memberName}<div className="muted small">{l.branchName}{l.loanOfficerName ? ` · ${l.loanOfficerName}` : ""}</div></td>
              <td data-label={t("mf.product")}>{l.productCode}<div className="muted small">{t("mf.termRate", { months: l.termMonths, rate: pct(l.annualRate) })}{l.frequency !== "Monthly" && ` · ${t(`mf.frequencies.${l.frequency}`)}`}</div></td>
              <td data-label={t("mf.appliedOn")}>{formatDate(l.appliedOn, me.calendar, am)}</td>
              <td data-label={t("mf.principal")} className="num">{formatMoney(l.principal)}</td>
              <td data-label={t("mf.outstanding")} className="num">{l.status === "Active" ? formatMoney(l.outstanding) : "—"}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={LOAN_TONE[l.status]}>{t(`mf.loanStatus.${l.status}`)}</ObjectStatus>
                {l.daysInArrears > 0 && <div className="small"><ObjectStatus tone={CLASS_TONE[l.classification ?? "Pass"]}>{t("mf.daysLate", { count: l.daysInArrears })}</ObjectStatus></div>}
                {l.reschedules > 0 && <div className="muted small">{t("mf.rescheduledShort")}</div>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{loans.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Guarantor = { memberId: string; amount: string };

/** A loan application: a new one, a draft edited, or a cancelled loan replaced under a new number. The schedule shows on its page before approval. */
export function LoanForm() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const search = useSearch({ from: "/savings-loans/loans/new" });
  const { mode, sourceId } = formSource(search);
  const keeps = keepsParticulars(mode);
  const source = useQuery({ queryKey: ["mf-loan", sourceId], queryFn: () => api<LoanDto>(`/api/microfinance/loans/${sourceId}`), enabled: !!sourceId });
  const members = useMembers("Active");
  const products = useLoanProducts();
  const officers = useQuery({ queryKey: ["employees", company?.id], queryFn: () => api<EmployeeDto[]>(`/api/core/employees?companyId=${company!.id}`),
    enabled: !!company && can(me, "core.employees.read") });
  const s = source.data;
  const [productId, setProductId] = useState<string | null>(null);
  const [memberId, setMemberId] = useState<string | null>(null);
  const [guarantors, setGuarantors] = useState<Guarantor[] | null>(null);
  const steps = useFormSteps(4);
  const save = useMutation({
    mutationFn: (body: object) => (mode === "edit" ? put<LoanDto>(`/api/microfinance/loans/${sourceId}`, body)
      : post<LoanDto>("/api/microfinance/loans", mode === "amend" ? { ...body, amendedFromId: sourceId } : body)),
    onSuccess: (l) => { invalidateMicrofinance(queryClient); void navigate({ to: "/savings-loans/loans/$id", params: { id: l.id } }); },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (sourceId && !s) return source.isError ? <MessageStrip tone="negative">{source.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const product = products.data?.find((p) => p.id === (productId ?? s?.productId)) ?? (products.data?.length === 1 ? products.data[0] : undefined);
  const rows = guarantors ?? s?.guarantors.map((g) => ({ memberId: g.memberId, amount: g.amount != null ? String(g.amount) : "" })) ?? [];
  const startMember = s?.memberId ?? search.member ?? "";
  const submit = () => {
    const form = steps.formRef.current!;
    const f = fieldsOf(form);
    save.mutate({
      memberId: f.memberId, productId: f.productId, appliedOn: f.appliedOn, principal: Number(f.principal), termMonths: Number(f.termMonths),
      annualRate: f.annualRate ? Number(f.annualRate) / 100 : null, purpose: f.purpose, loanOfficerId: f.loanOfficerId ?? null, frequency: f.frequency ?? null,
      guarantors: rows.filter((g) => g.memberId).map((g) => ({ memberId: g.memberId, amount: g.amount ? Number(g.amount) : null })),
    });
  };
  const back = () => void (keeps && sourceId ? navigate({ to: "/savings-loans/loans/$id", params: { id: sourceId } }) : navigate({ to: "/savings-loans/loans" }));
  const setRow = (i: number, g: Partial<Guarantor>) => setGuarantors(rows.map((x, j) => (j === i ? { ...x, ...g } : x)));

  return (
    <DynamicPage
      title={keeps ? t(`lifecycle.${mode}Title`, { number: s?.number ?? "" }) : t("mf.applyLoan")}
      breadcrumb={<Link to="/savings-loans/loans">{t("nav.mfLoans")}</Link>}
      footer={<FormStepFooter steps={steps} onCancel={back} error={save.isError ? save.error.message : undefined} finish={
        <button type="button" onClick={() => steps.finish()} disabled={save.isPending || (mode === "edit" && s?.docStatus !== "Draft")}>{t("mf.saveApplication")}</button>} />}
    >
      {s && mode === "copy" && <MessageStrip tone="information">{t("copy.from", { number: s.number ?? "" })}</MessageStrip>}
      {s && <FormModeNote mode={mode} number={s.number} status={s.docStatus} />}
      <FormStepper steps={steps} titles={[t("mf.stepBorrower"), t("mf.stepTerms"), t("mf.guarantors"), t("ui.review")]} />
      <form id="loan-form" ref={steps.formRef} onSubmit={(e) => { e.preventDefault(); submit(); }} key={s?.id ?? "new"}>
        <FormStep steps={steps} index={0}>
        <section className="object-section">
          <h2>{t("mf.stepBorrower")}</h2>
          <div className="form-columns">
            <label>{t("mf.member")}<span className="required" aria-hidden>*</span>
              <select name="memberId" required defaultValue={startMember} onChange={(e) => setMemberId(e.target.value)}>
                <option value="">—</option>{members.data?.map((m) => <option key={m.id} value={m.id}>{m.number} · {m.fullName} · {formatMoney(m.savings)}</option>)}
              </select>
            </label>
            <label>{t("mf.product")}<span className="required" aria-hidden>*</span>
              <select name="productId" required value={product?.id ?? ""} onChange={(e) => setProductId(e.target.value)}>
                <option value="">—</option>{products.data?.filter((p) => p.isActive || p.id === s?.productId).map((p) => <option key={p.id} value={p.id}>{p.code} · {p.name}</option>)}
              </select>
            </label>
          </div>
          {product && <p className="muted small">{t("mf.productTerms", {
            rate: pct(product.annualRate), method: t(`mf.methods.${product.method}`), min: formatMoney(product.minAmount), max: product.maxAmount ? formatMoney(product.maxAmount) : "—",
            months: product.maxTermMonths, fee: pct(product.serviceFeeRate), savings: pct(product.requiredSavingsRate), guarantors: product.guarantorsRequired,
          })}</p>}
          {product && product.minMembershipMonths > 0 && <p className="muted small">{t("mf.membershipTerms", { months: product.minMembershipMonths })}</p>}
          <EligibilityChecks memberId={(memberId ?? startMember) || undefined} productId={product?.id} loanId={mode === "edit" ? sourceId : undefined} />
        </section>
        </FormStep>
        <FormStep steps={steps} index={1}>
        <section className="object-section">
          <h2>{t("mf.stepTerms")}</h2>
          <div className="form-columns">
            <label>{t("mf.appliedOn")}<span className="required" aria-hidden>*</span><DateField name="appliedOn" required defaultValue={keeps && s ? s.appliedOn : todayIso()} /></label>
            <label>{t("mf.principal")}<span className="required" aria-hidden>*</span>
              <input type="number" name="principal" step="0.01" min={product?.minAmount ?? 1} max={product?.maxAmount ?? undefined} required defaultValue={s?.principal ?? ""} /></label>
            <label>{t("mf.termMonths")}<span className="required" aria-hidden>*</span>
              <input type="number" name="termMonths" min="1" max={product?.maxTermMonths ?? undefined} required defaultValue={s?.termMonths ?? ""} /></label>
            <label>{t("mf.frequency")}
              <select name="frequency" key={product?.id ?? "none"} defaultValue={s?.frequency ?? product?.frequency ?? "Monthly"}>
                {FREQUENCIES.map((x) => <option key={x} value={x}>{t(`mf.frequencies.${x}`)}</option>)}
              </select>
            </label>
            <label>{t("mf.annualRate")}<input type="number" name="annualRate" step="0.01" min="0" defaultValue={s && s.annualRate !== product?.annualRate ? s.annualRate * 100 : ""}
              placeholder={product ? pct(product.annualRate).replace("%", "") : ""} title={t("mf.rateHint")} /></label>
            {can(me, "core.employees.read") && <label>{t("mf.loanOfficer")}
              <select name="loanOfficerId" defaultValue={s?.loanOfficerId ?? ""}>
                <option value="">—</option>{officers.data?.map((e) => <option key={e.id} value={e.id}>{e.fullName}</option>)}
              </select>
            </label>}
            <label className="wide">{t("mf.purpose")}<span className="required" aria-hidden>*</span><input name="purpose" required defaultValue={s?.purpose ?? ""} placeholder={t("mf.purposeHint")} /></label>
          </div>
          {product && product.penaltyRate > 0 && <p className="muted small">{t("mf.penaltyTerms", { rate: pct(product.penaltyRate), days: product.penaltyGraceDays })}</p>}
        </section>
        </FormStep>
        <FormStep steps={steps} index={2}>
        <section className="object-section">
          <h2>{t("mf.guarantors")}</h2>
          {rows.length > 0 && <table className="table">
            <thead><tr><th>{t("mf.member")}</th><th className="num">{t("mf.guaranteedAmount")}</th><th /></tr></thead>
            <tbody>{rows.map((g, i) => (
              <tr key={i}>
                <td><select value={g.memberId} onChange={(e) => setRow(i, { memberId: e.target.value })} aria-label={t("mf.member")}>
                  <option value="">—</option>{members.data?.map((m) => <option key={m.id} value={m.id}>{m.number} · {m.fullName}</option>)}
                </select></td>
                <td className="num"><input type="number" step="0.01" min="0" value={g.amount} onChange={(e) => setRow(i, { amount: e.target.value })} placeholder={t("mf.wholeLoan")}
                  aria-label={t("mf.guaranteedAmount")} /></td>
                <td><button type="button" className="secondary small" onClick={() => setGuarantors(rows.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
              </tr>
            ))}</tbody>
          </table>}
          <button type="button" className="secondary" onClick={() => setGuarantors([...rows, { memberId: "", amount: "" }])}>{t("mf.addGuarantor")}</button>
          <p className="muted small">{t("mf.guarantorHint")}</p>
        </section>
        </FormStep>
        <FormStep steps={steps} index={3}>
        <section className="object-section">
          <h2>{t("mf.eligibilityRules")}</h2>
          <EligibilityChecks memberId={(memberId ?? startMember) || undefined} productId={product?.id} loanId={mode === "edit" ? sourceId : undefined} failedOnly />
          <p className="review-note">{t("mf.reviewNote")}</p>
        </section>
        </FormStep>
      </form>
    </DynamicPage>
  );
}

type Act = "disburse" | "repay" | "write-off" | "reschedule" | "recover";

/**
 * The life of a loan as steps: applied, appraised (where the rules ask for it), approved, the agreement signed (where they ask for it), paid out and
 * repaid; those reached ticked and the next one marked. A rejected, cancelled or written-off loan stops where it got to.
 */
function loanSteps(l: LoanDto, t: (key: string) => string): LifeStep[] {
  const keys = ["Applied", ...(l.rules.requireAppraisal || l.appraisal ? ["Appraised"] : []), "Approved",
    ...(l.rules.requireSignedAgreement ? ["Signed"] : []), "Active", "Closed"];
  const label = (k: string) => (k === "Signed" ? t("mf.agreementStep") : t(`mf.loanStatus.${k}`));
  const reached = l.status === "Approved" && l.agreementSignedOn && keys.includes("Signed") ? "Signed"
    : l.status === "WrittenOff" ? "Active" : l.status === "Rejected" ? (l.appraisal ? "Appraised" : "Applied")
      : l.status === "Cancelled" ? (l.disbursedOn ? "Active" : l.approvedOn ? "Approved" : "Applied") : l.status;
  const at = Math.max(0, keys.indexOf(reached));
  const stop = l.status === "WrittenOff" || l.status === "Rejected" || l.status === "Cancelled" ? l.status : null;
  if (stop) {
    return [...keys.slice(0, at + 1).map((k): LifeStep => ({ key: k, label: label(k), state: "done" })),
      { key: stop, label: t(`mf.loanStatus.${stop}`), state: "stopped" }];
  }
  return keys.map((k, i): LifeStep => ({ key: k, label: label(k), state: i <= at ? "done" : i === at + 1 ? "current" : "todo" }));
}

/** A loan: its schedule paid and due, repayments, guarantors, and the steps of its life (appraise, approve or reject, sign, pay out, repay, cancel, write off). */
export function LoanDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/savings-loans/loans/$id" });
  const [acting, setActing] = useState<Act | null>(null);
  const [deciding, setDeciding] = useState<Decision | null>(null);
  const [followingUp, setFollowingUp] = useState(false);
  const loan = useQuery({ queryKey: ["mf-loan", id], queryFn: () => api<LoanDto>(`/api/microfinance/loans/${id}`) });
  const done = (l?: LoanDto) => { if (l) queryClient.setQueryData(["mf-loan", id], l); invalidateMicrofinance(queryClient); setActing(null); };
  const act = useMutation({
    mutationFn: ({ action, body }: { action: Act | "cancel"; body?: object }) => (action === "repay"
      ? post<MfRepaymentDto>(`/api/microfinance/loans/${id}/repayments`, body).then(() => undefined)
      : action === "recover" ? post<LoanRecoveryDto>(`/api/microfinance/loans/${id}/recoveries`, body).then(() => undefined)
        : post<LoanDto>(`/api/microfinance/loans/${id}/${action}`, body)),
    onSuccess: (l) => done(l ?? undefined),
  });
  const undo = useMutation({ mutationFn: (rid: string) => post<MfRepaymentDto>(`/api/microfinance/repayments/${rid}/cancel`), onSuccess: () => done() });
  const unrecover = useMutation({ mutationFn: (rid: string) => post<LoanRecoveryDto>(`/api/microfinance/recoveries/${rid}/cancel`), onSuccess: () => done() });
  if (loan.isPending) return <PageLoading />;
  if (loan.isError) return <MessageStrip tone="negative">{loan.error.message}</MessageStrip>;
  const l = loan.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const may = (p: string) => can(me, `microfinance.loans.${p}`);
  const paidOut = l.status === "Active" || l.status === "Closed" || l.status === "WrittenOff";
  const lastRepayment = [...l.repayments].filter((r) => r.status === "Submitted" && !r.takenOn).sort((a, b) => (a.date === b.date ? (a.number ?? "").localeCompare(b.number ?? "") : a.date.localeCompare(b.date))).at(-1);
  const totals = l.schedule.reduce((a, x) => ({ principal: a.principal + x.principal, interest: a.interest + x.interest }), { principal: 0, interest: 0 });
  const open = (action: Act) => { act.reset(); setActing(action); };
  const penalties = l.penaltyRate > 0 || l.penaltyRepaid > 0;
  const lastRecovery = l.recoveries.filter((r) => r.status === "Submitted").at(-1);
  const toRecover = (l.writtenOffAmount ?? 0) - l.recoveredAmount;
  const undecided = l.docStatus === "Draft" && (l.status === "Applied" || l.status === "Appraised");
  const mayApprove = undecided && (l.status === "Appraised" || !l.rules.requireAppraisal);
  const self = selfDecision(l, me);
  const unsigned = l.status === "Approved" && l.rules.requireSignedAgreement && !l.agreementSignedOn;
  const appraisal = l.appraisal;

  const kpis = paidOut
    ? [
      { label: t("mf.outstanding"), value: formatMoney(l.outstanding) },
      { label: t("mf.overdue"), value: formatMoney(l.overdue), tone: l.overdue > 0 ? "negative" as const : undefined },
      { label: t("mf.daysInArrears"), value: String(l.daysInArrears), tone: l.daysInArrears > 0 ? "negative" as const : undefined },
      { label: t("mf.payoff"), value: l.payoffToday != null ? formatMoney(l.payoffToday) : "—" },
      ...(l.penaltyToday > 0 ? [{ label: t("mf.penaltyToday"), value: formatMoney(l.penaltyToday), tone: "negative" as const }] : []),
      ...(l.status === "WrittenOff" ? [{ label: t("mf.recovered"), value: formatMoney(l.recoveredAmount) }] : []),
    ]
    : [
      { label: t("mf.principal"), value: formatMoney(l.principal) },
      { label: t("mf.serviceFee"), value: formatMoney(l.serviceFee) },
      { label: t("mf.paidOutNet"), value: formatMoney(l.principal - l.serviceFee) },
      { label: t("mf.totalInterest"), value: formatMoney(totals.interest) },
    ];

  return (
    <>
      <ObjectPage
        breadcrumb={<Link to="/savings-loans/loans">{t("nav.mfLoans")}</Link>}
        title={l.number ?? t("status.Draft")}
        subtitle={<><Link to="/savings-loans/members/$id" params={{ id: l.memberId }}>{l.memberName}</Link> · {l.productCode} · {formatMoney(l.principal)} · {t("mf.termRate", { months: l.termMonths, rate: pct(l.annualRate) })} · {t("mf.instalmentsOf", { count: l.instalments, frequency: t(`mf.frequencies.${l.frequency}`) })}</>}
        status={<>
          <ObjectStatus tone={LOAN_TONE[l.status]}>{t(`mf.loanStatus.${l.status}`)}</ObjectStatus>
          {l.classification && l.status === "Active" && <> <ObjectStatus tone={CLASS_TONE[l.classification]}>{t(`mf.classes.${l.classification}`)}</ObjectStatus></>}
          {l.takenOn && <> <ObjectStatus tone="information">{t("mf.takenOn")}</ObjectStatus></>}
        </>}
        steps={loanSteps(l, t)}
        kpis={kpis}
        actions={<>
          {undecided && may("appraise") && <button className={mayApprove ? "secondary" : undefined} onClick={() => setDeciding("appraise")}>
            {t(appraisal ? "mf.reappraise" : "mf.appraise")}</button>}
          {mayApprove && may("approve") && <button onClick={() => setDeciding("approve")} disabled={!!self} title={self ? t(`mf.self.${self}`) : undefined}>{t("mf.approve")}</button>}
          {unsigned && may("create") && <button onClick={() => setDeciding("agreement")}>{t("mf.acts.agreement")}</button>}
          {l.status === "Approved" && !unsigned && may("disburse") && <button onClick={() => open("disburse")}>{t("mf.disburse")}</button>}
          {l.status === "Active" && may("repay") && <button onClick={() => open("repay")}>{t("mf.repay")}</button>}
          {l.status === "WrittenOff" && may("repay") && toRecover > 0 && <button onClick={() => open("recover")}>{t("mf.recover")}</button>}
          {(l.status === "Active" || l.status === "WrittenOff") && can(me, "microfinance.collections.record") && <button className={l.daysInArrears > 0 ? undefined : "secondary"}
            onClick={() => setFollowingUp(true)}>{t("mf.recordFollowUp")}</button>}
          <LifecycleActions doc={{ ...l, status: l.docStatus }} canWrite={may("create")} open={(mode) => void navigate({ to: "/savings-loans/loans/new", search: { [mode]: id } })}
            deletePath={`/api/microfinance/loans/${id}`} onDeleted={() => { invalidateMicrofinance(queryClient); void navigate({ to: "/savings-loans/loans" }); }} />
          <More>
            {may("create") && <button className="secondary" onClick={() => void navigate({ to: "/savings-loans/loans/new", search: { copy: id } })}>{t("copy.action")}</button>}
            {undecided && may("approve") && <button className="secondary" onClick={() => setDeciding("reject")}>{t("mf.acts.reject")}</button>}
            {l.status === "Active" && may("reschedule") && <button className="secondary" onClick={() => open("reschedule")}>{t("mf.reschedule")}</button>}
            {(l.status === "Approved" || (l.status === "Active" && l.reschedules === 0 && l.repayments.every((r) => r.status !== "Submitted" || r.takenOn)
              && (l.takenOn || (l.principalRepaid === 0 && l.interestRepaid === 0)))) && may("cancel") && <button className="secondary"
              data-confirm={t(l.status === "Active" ? "mf.confirmCancelPaid" : "ui.confirmCancel")} onClick={() => act.mutate({ action: "cancel" })} disabled={act.isPending}>{t("mf.cancelLoan")}</button>}
            {l.status === "Active" && may("write-off") && <button className="secondary" onClick={() => open("write-off")}>{t("mf.writeOff")}</button>}
          </More>
        </>}
        messages={<>
          {act.isError && !acting && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
          {undo.isError && <MessageStrip tone="negative">{undo.error.message}</MessageStrip>}
          {unrecover.isError && <MessageStrip tone="negative">{unrecover.error.message}</MessageStrip>}
          {l.status === "Rejected" && <MessageStrip tone="negative">{t("mf.rejectedNote", { date: l.rejectedOn ? date(l.rejectedOn) : "", by: l.rejectedBy ?? "—",
            reason: l.rejectionReason ?? "" })}</MessageStrip>}
          {undecided && <EligibilityChecks memberId={l.memberId} productId={l.productId} loanId={l.id} failedOnly />}
          {undecided && l.rules.requireAppraisal && !appraisal && <MessageStrip tone="information">{t("mf.awaitingAppraisal")}</MessageStrip>}
          {mayApprove && self && <MessageStrip tone="information">{t(`mf.self.${self}`)}</MessageStrip>}
          {unsigned && <MessageStrip tone="critical">{t("mf.awaitingAgreement")}</MessageStrip>}
          {l.takenOn && <MessageStrip tone="information">{t("mf.takenOnNote", { date: date(l.takenOnOn!), reference: l.takeOnReference ?? "—" })}</MessageStrip>}
          {l.reschedules > 0 && <MessageStrip tone="critical">{t("mf.rescheduledNote", { count: l.reschedules, date: date(l.rescheduledOn!), reason: l.rescheduleReason ?? "",
            capitalised: formatMoney(l.capitalisedInterest) })}</MessageStrip>}
          <AmendmentNotes doc={l} link={(to, number) => <Link to="/savings-loans/loans/$id" params={{ id: to }}>{number}</Link>} />
          {!paidOut && l.status !== "Cancelled" && l.status !== "Rejected" && <MessageStrip tone="information">{t("mf.previewSchedule")}</MessageStrip>}
          {l.status === "WrittenOff" && <MessageStrip tone="critical">{t("mf.writtenOffNote", { amount: formatMoney(l.writtenOffAmount ?? 0), date: date(l.writtenOffOn!), reference: l.writeOffReference ?? "" })}</MessageStrip>}
          {l.status === "Closed" && l.closedOn && <MessageStrip tone="positive">{t("mf.closedNote", { date: date(l.closedOn) })}</MessageStrip>}
        </>}
        sections={[
          { id: "schedule", title: t("mf.schedule"), hidden: l.status === "Rejected", content: (
            <table className="table responsive">
              <thead><tr><th>#</th><th>{t("mf.dueOn")}</th><th className="num">{t("mf.principal")}</th><th className="num">{t("mf.interest")}</th><th className="num">{t("mf.instalment")}</th>
                {paidOut && <th className="num">{t("mf.paid")}</th>}{paidOut && penalties && <th className="num">{t("mf.penalty")}</th>}{paidOut && <th className="num">{t("mf.left")}</th>}<th className="num">{t("mf.balanceAfter")}</th>{paidOut && <th />}</tr></thead>
              <tbody>{l.schedule.map((x) => (
                <tr key={x.number}>
                  <td data-label="#">{x.number}</td>
                  <td data-label={t("mf.dueOn")}>{date(x.dueOn)}</td>
                  <td data-label={t("mf.principal")} className="num">{formatMoney(x.principal)}</td>
                  <td data-label={t("mf.interest")} className="num">{formatMoney(x.interest)}{x.interestWaived > 0 && <div className="muted small">{t("mf.waived", { amount: formatMoney(x.interestWaived) })}</div>}</td>
                  <td data-label={t("mf.instalment")} className="num strong">{formatMoney(x.total)}</td>
                  {paidOut && <td data-label={t("mf.paid")} className="num">{formatMoney(x.principalPaid + x.interestPaid)}</td>}
                  {paidOut && penalties && <td data-label={t("mf.penalty")} className="num">{x.penaltyPaid > 0 ? formatMoney(x.penaltyPaid) : "—"}</td>}
                  {paidOut && <td data-label={t("mf.left")} className="num">{x.left > 0 ? formatMoney(x.left) : "—"}</td>}
                  <td data-label={t("mf.balanceAfter")} className="num">{formatMoney(x.balanceAfter)}</td>
                  {paidOut && <td><ObjectStatus tone={INSTALLMENT_TONE[x.status]}>{t(`mf.installment.${x.status}`)}</ObjectStatus></td>}
                </tr>
              ))}</tbody>
              <tfoot><tr><td colSpan={2} className="strong">{t("common.total")}</td><td className="num strong">{formatMoney(totals.principal)}</td>
                <td className="num strong">{formatMoney(totals.interest)}</td><td className="num strong">{formatMoney(totals.principal + totals.interest)}</td>
                {paidOut && <td className="num strong">{formatMoney(l.principalRepaid + l.interestRepaid)}</td>}{paidOut && penalties && <td className="num strong">{formatMoney(l.penaltyRepaid)}</td>}
                {paidOut && <td />}<td />{paidOut && <td />}</tr></tfoot>
            </table>
          ) },
          { id: "repayments", title: t("mf.repayments"), hidden: !paidOut, content: l.repayments.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th className="num">{t("fields.amount")}</th><th className="num">{t("mf.principal")}</th>
                <th className="num">{t("mf.interest")}</th>{penalties && <th className="num">{t("mf.penalty")}</th>}<th>{t("mf.reference")}</th><th>{t("fields.status")}</th><th /></tr></thead>
              <tbody>{l.repayments.map((r) => (
                <tr key={r.id} className={r.status === "Cancelled" ? "muted" : undefined}>
                  <td data-label={t("fields.number")} className="mono">{r.number}</td>
                  <td data-label={t("fleet.date")}>{date(r.date)}</td>
                  <td data-label={t("fields.amount")} className="num strong">{formatMoney(r.amount)}</td>
                  <td data-label={t("mf.principal")} className="num">{formatMoney(r.principal)}</td>
                  <td data-label={t("mf.interest")} className="num">{formatMoney(r.interest)}</td>
                  {penalties && <td data-label={t("mf.penalty")} className="num">{r.penalty > 0 ? formatMoney(r.penalty) : "—"}</td>}
                  <td data-label={t("mf.reference")}>{r.reference ?? "—"}<div className="muted small">{r.takenOn ? t("mf.oldSystem") : r.cashAccountCode}</div></td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={r.status === "Submitted" ? "positive" : "negative"}>{t(`status.${r.status}`)}</ObjectStatus></td>
                  <td>{r.id === lastRepayment?.id && l.status !== "WrittenOff" && may("repay") && can(me, "microfinance.loans.cancel") && <button className="secondary small"
                    data-confirm={t("ui.confirmCancel")} onClick={() => undo.mutate(r.id)} disabled={undo.isPending}>{t("common.cancel")}</button>}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("mf.noRepayments")}</div> },
          { id: "follow-up", title: t("mf.followUps"), hidden: !paidOut, content: <FollowUpLog loanId={l.id} number={l.number ?? ""} /> },
          { id: "recoveries", title: t("mf.recoveries"), hidden: l.status !== "WrittenOff", content: l.recoveries.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th className="num">{t("fields.amount")}</th><th>{t("mf.reference")}</th><th>{t("fields.status")}</th><th /></tr></thead>
              <tbody>{l.recoveries.map((r) => (
                <tr key={r.id} className={r.status === "Cancelled" ? "muted" : undefined}>
                  <td data-label={t("fields.number")} className="mono">{r.number}</td>
                  <td data-label={t("fleet.date")}>{date(r.date)}</td>
                  <td data-label={t("fields.amount")} className="num strong">{formatMoney(r.amount)}</td>
                  <td data-label={t("mf.reference")}>{r.reference ?? "—"}<div className="muted small">{r.cashAccountCode} → {r.incomeAccountCode}</div></td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={r.status === "Submitted" ? "positive" : "negative"}>{t(`status.${r.status}`)}</ObjectStatus></td>
                  <td>{r.id === lastRecovery?.id && may("cancel") && <button className="secondary small" data-confirm={t("ui.confirmCancel")} onClick={() => unrecover.mutate(r.id)}
                    disabled={unrecover.isPending}>{t("common.cancel")}</button>}</td>
                </tr>
              ))}</tbody>
            </table>
          ) : <div className="empty">{t("mf.noRecoveries", { amount: formatMoney(toRecover) })}</div> },
          { id: "appraisal", title: t("mf.appraisal"), hidden: !appraisal && !l.approvedOn && l.requestedAmount === l.principal, content: (
            <Fields items={[
              { label: t("mf.requestedAmount"), value: formatMoney(l.requestedAmount) },
              { label: t("mf.monthlyIncome"), value: appraisal ? formatMoney(appraisal.monthlyIncome) : null, hidden: !appraisal },
              { label: t("mf.otherObligations"), value: appraisal ? formatMoney(appraisal.otherObligations) : null, hidden: !appraisal },
              { label: t("mf.existingInstalments"), value: appraisal ? formatMoney(appraisal.existingInstalments) : null, hidden: !appraisal },
              { label: t("mf.debtServiceRatio"), value: appraisal ? pct(appraisal.debtServiceRatio) : null, hidden: !appraisal },
              { label: t("mf.maxEligible"), value: appraisal ? formatMoney(appraisal.maxEligibleAmount) : null, hidden: !appraisal },
              { label: t("mf.recommendedAmount"), value: appraisal ? <strong>{formatMoney(appraisal.recommendedAmount)}</strong> : null, hidden: !appraisal },
              { label: t("mf.appraisalNotes"), value: appraisal?.notes, hidden: !appraisal?.notes },
              { label: t("mf.appraisedBy"), value: appraisal ? `${appraisal.appraisedBy ?? "—"} · ${date(appraisal.appraisedOn)}` : null, hidden: !appraisal },
              { label: t("mf.approvedAmount"), value: formatMoney(l.principal), hidden: !l.approvedOn },
              { label: t("mf.approvedBy"), value: l.approvedOn ? `${l.approvedBy ?? "—"} · ${date(l.approvedOn)}` : null, hidden: !l.approvedOn },
              { label: t("mf.committeeReference"), value: l.committeeReference, hidden: !l.committeeReference },
              { label: t("mf.approvalNote"), value: l.approvalNote, hidden: !l.approvalNote },
              { label: t("mf.agreement"), value: l.agreementSignedOn ? `${l.agreementReference ?? "—"} · ${date(l.agreementSignedOn)}` : null, hidden: !l.agreementSignedOn },
              { label: t("mf.enteredBy"), value: l.enteredBy, hidden: !l.enteredBy },
            ]} />
          ) },
          { id: "guarantors", title: t("mf.guarantors"), content: l.guarantors.length ? (
            <Fields items={l.guarantors.map((g) => ({ label: g.memberNumber, value: <><Link to="/savings-loans/members/$id" params={{ id: g.memberId }}>{g.memberName}</Link>
              {" · "}{g.amount != null ? formatMoney(g.amount) : t("mf.wholeLoan")}</> }))} />
          ) : <div className="empty">{t("mf.noGuarantors")}</div> },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("mf.member"), value: <Link to="/savings-loans/members/$id" params={{ id: l.memberId }}>{l.memberNumber} · {l.memberName}</Link> },
              { label: t("mf.branch"), value: l.branchName },
              { label: t("mf.loanOfficer"), value: l.loanOfficerName, hidden: !l.loanOfficerName },
              { label: t("mf.purpose"), value: l.purpose },
              { label: t("mf.appliedOn"), value: date(l.appliedOn) },
              { label: t("mf.method"), value: t(`mf.methods.${l.method}`) },
              { label: t("mf.serviceFee"), value: formatMoney(l.serviceFee) },
              { label: t("mf.disbursedOn"), value: l.disbursedOn ? date(l.disbursedOn) : null, hidden: !l.disbursedOn },
              { label: t("mf.paidFrom"), value: l.disbursedFromAccountCode, hidden: !l.disbursedFromAccountCode },
              { label: t("mf.principalRepaid"), value: formatMoney(l.principalRepaid), hidden: !paidOut },
              { label: t("mf.interestRepaid"), value: formatMoney(l.interestRepaid), hidden: !paidOut },
              { label: t("mf.penaltyRepaid"), value: formatMoney(l.penaltyRepaid), hidden: !paidOut || !penalties },
              { label: t("mf.penaltyRule"), value: t("mf.penaltyTerms", { rate: pct(l.penaltyRate), days: l.penaltyGraceDays }), hidden: l.penaltyRate === 0 },
              { label: t("mf.capitalisedInterest"), value: formatMoney(l.capitalisedInterest), hidden: l.capitalisedInterest === 0 },
            ]} />
          ) },
          ...attachmentsSection(t, me, id),
          ...historySection(t, me, id, "Loan"),
        ]}
      />
      {followingUp && <FollowUpDialog loanId={l.id} title={`${t("mf.recordFollowUp")} · ${l.number ?? ""}`} onClose={() => setFollowingUp(false)} />}
      <DecisionDialog key={`${deciding}-${l.status}`} loan={l} acting={deciding} onClose={() => setDeciding(null)} onDone={(x) => { done(x); setDeciding(null); }} />
      <Dialog open={acting !== null} wide={acting === "reschedule"} title={acting ? t(`mf.acts.${acting}`) : ""} onClose={() => setActing(null)} footer={<>
        {act.isError && <span className="error">{act.error.message}</span>}
        <button type="submit" form="act-form" className={acting === "write-off" ? "danger" : undefined} disabled={act.isPending}>{acting ? t(`mf.acts.${acting}`) : ""}</button>
        <button className="secondary" onClick={() => setActing(null)}>{t("common.cancel")}</button>
      </>}>
        <form id="act-form" className="form-columns" key={acting ?? "none"} onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          if (acting === "disburse") act.mutate({ action: "disburse", body: { on: f.on, fromAccountCode: f.account ?? null, firstRepaymentOn: f.firstRepaymentOn ?? null } });
          if (acting === "repay") act.mutate({ action: "repay", body: { on: f.on, amount: Number(f.amount), cashAccountCode: f.account ?? null, reference: f.reference ?? null } });
          if (acting === "write-off") act.mutate({ action: "write-off", body: { on: f.on, reference: f.reference } });
          if (acting === "recover") act.mutate({ action: "recover", body: { on: f.on, amount: Number(f.amount), cashAccountCode: f.account ?? null, reference: f.reference ?? null } });
          if (acting === "reschedule") act.mutate({ action: "reschedule", body: { on: f.on, termMonths: Number(f.termMonths), frequency: f.frequency, annualRate: f.annualRate ? Number(f.annualRate) / 100 : null,
            capitaliseInterest: f.capitalise === "on", firstRepaymentOn: f.firstRepaymentOn ?? null, reason: f.reason } });
        }}>
          <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="on" required defaultValue={todayIso()} /></label>
          {acting === "recover" && <label>{t("fields.amount")}<span className="required" aria-hidden>*</span>
            <input type="number" name="amount" step="0.01" min="0.01" max={toRecover} required autoFocus /></label>}
          {acting === "reschedule" && <>
            <label>{t("mf.newTermMonths")}<span className="required" aria-hidden>*</span><input type="number" name="termMonths" min="1" max="120" required autoFocus
              defaultValue={Math.max(1, l.schedule.filter((x) => x.left > 0).length)} /></label>
            <label>{t("mf.frequency")}<select name="frequency" defaultValue={l.frequency}>{FREQUENCIES.map((x) => <option key={x} value={x}>{t(`mf.frequencies.${x}`)}</option>)}</select></label>
            <label>{t("mf.annualRatePct")}<input type="number" name="annualRate" step="0.01" min="0" placeholder={pct(l.annualRate).replace("%", "")} /></label>
            <label>{t("mf.firstRepayment")}<DateField name="firstRepaymentOn" title={t("mf.firstRepaymentHint")} /></label>
            <label className="check wide"><input type="checkbox" name="capitalise" defaultChecked />{t("mf.capitalise")}</label>
            <label className="wide">{t("mf.rescheduleReason")}<span className="required" aria-hidden>*</span><input name="reason" required placeholder={t("mf.rescheduleReasonHint")} /></label>
          </>}
          {acting === "repay" && <label>{t("fields.amount")}<span className="required" aria-hidden>*</span>
            <input type="number" name="amount" step="0.01" min="0.01" max={l.payoffToday ?? undefined} required autoFocus
              defaultValue={l.overdue > 0 ? l.overdue : l.schedule.find((x) => x.left > 0)?.left ?? ""} /></label>}
          {(acting === "disburse" || acting === "repay" || acting === "recover") && <label>{t(acting === "disburse" ? "mf.paidFrom" : "mf.receivedInto")}
            <AccountPicker name="account" kind="paidFrom" placeholder="1110" /></label>}
          {acting === "disburse" && <label>{t("mf.firstRepayment")}<DateField name="firstRepaymentOn" title={t("mf.firstRepaymentHint")} /></label>}
          {acting !== "disburse" && acting !== "reschedule" && <label className={acting === "write-off" ? "wide" : undefined}>{t(acting === "write-off" ? "mf.decision" : "mf.reference")}
            {acting === "write-off" && <span className="required" aria-hidden>*</span>}
            <input name="reference" required={acting === "write-off"} placeholder={t(acting === "write-off" ? "mf.decisionHint" : "mf.referenceHint")} /></label>}
        </form>
        {acting === "disburse" && <p className="muted small">{t("mf.disburseHint", { net: formatMoney(l.principal - l.serviceFee), fee: formatMoney(l.serviceFee) })}</p>}
        {acting === "repay" && <p className="muted small">{t("mf.repayHint", { overdue: formatMoney(l.overdue), payoff: formatMoney(l.payoffToday ?? 0) })}</p>}
        {acting === "repay" && l.penaltyToday > 0 && <p className="muted small">{t("mf.penaltyFirst", { amount: formatMoney(l.penaltyToday) })}</p>}
        {acting === "recover" && <p className="muted small">{t("mf.recoverHint", { amount: formatMoney(toRecover) })}</p>}
        {acting === "reschedule" && <p className="muted small">{t("mf.rescheduleHint", { outstanding: formatMoney(l.outstanding) })}</p>}
        {acting === "write-off" && <p className="muted small">{t("mf.writeOffHint", { amount: formatMoney(l.outstanding) })}</p>}
      </Dialog>
    </>
  );
}
