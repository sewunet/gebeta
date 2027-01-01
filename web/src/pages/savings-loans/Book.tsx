import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { ethiopianMonthOf, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type DueRowDto, type EmployeeDto, type LoanProductDto, type MicrofinanceSettingsDto, type PortfolioDto, type ProvisionRunDto, type SavingsProductDto } from "../../lib/types";
import { Dialog, DynamicPage, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { CLASS_TONE, fieldsOf, invalidateMicrofinance, pct, rateOf, useBranches, useLoanProducts, useSavingsProducts } from "./shared";

/** The loan book on a date: portfolio at risk by branch, the NBE classes with the provision each needs, every loan, and the provision runs. */
export function Portfolio() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [asOf, setAsOf] = useState(todayIso());
  const [branchId, setBranchId] = useState("");
  const branches = useBranches();
  const book = useQuery({
    queryKey: ["mf-portfolio", company?.id, asOf, branchId],
    queryFn: () => api<PortfolioDto>(`/api/microfinance/portfolio?companyId=${company!.id}&asOf=${asOf}${branchId ? `&branchId=${branchId}` : ""}`),
    enabled: !!company,
  });
  const runs = useQuery({ queryKey: ["mf-provisions", company?.id], queryFn: () => api<ProvisionRunDto[]>(`/api/microfinance/provisions?companyId=${company!.id}`), enabled: !!company });
  const provide = useMutation({ mutationFn: () => post<ProvisionRunDto>("/api/microfinance/provisions", { companyId: company!.id, on: asOf }), onSuccess: () => invalidateMicrofinance(queryClient) });
  const cancel = useMutation({ mutationFn: (id: string) => post<ProvisionRunDto>(`/api/microfinance/provisions/${id}/cancel`), onSuccess: () => invalidateMicrofinance(queryClient) });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const p = book.data;
  const latest = runs.data?.find((r) => r.status === "Submitted");

  return (
    <DynamicPage
      title={t("nav.portfolio")}
      subtitle={p && t("mf.portfolioSubtitle", { count: p.count, outstanding: formatMoney(p.outstanding), par: pct(p.par30), date: date(p.asOf) })}
      actions={can(me, "microfinance.provision.post") && !branchId && p && p.adjustment !== 0 && <button onClick={() => provide.mutate()} disabled={provide.isPending}>
        {t(p.adjustment > 0 ? "mf.raiseProvision" : "mf.releaseProvision", { amount: formatMoney(Math.abs(p.adjustment)) })}</button>}
    >
      <FilterBar>
        <FilterField label={t("mf.asOf")}><DateField value={asOf} onChange={(e) => setAsOf(e.target.value)} /></FilterField>
        <FilterField label={t("mf.branch")}>
          <select value={branchId} onChange={(e) => setBranchId(e.target.value)}>
            <option value="">{t("ui.all")}</option>{branches.data?.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
          </select>
        </FilterField>
      </FilterBar>
      {book.isError && <MessageStrip tone="negative">{book.error.message}</MessageStrip>}
      {provide.isError && <MessageStrip tone="negative">{provide.error.message}</MessageStrip>}
      {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
      {!p ? <p className="muted">{t("common.loading")}</p> : <>
        <MessageStrip tone={p.adjustment === 0 ? "positive" : "critical"}>{t("mf.provisionState", { required: formatMoney(p.required), booked: formatMoney(p.booked),
          adjustment: formatMoney(p.adjustment) })}</MessageStrip>
        <section className="object-section">
          <h2>{t("mf.byClass")}</h2>
          <table className="table responsive">
            <thead><tr><th>{t("mf.class")}</th><th>{t("mf.daysLateFrom")}</th><th className="num">{t("mf.loans")}</th><th className="num">{t("mf.outstanding")}</th>
              <th className="num">{t("mf.rate")}</th><th className="num">{t("mf.provision")}</th></tr></thead>
            <tbody>{p.classes.map((c) => (
              <tr key={c.classification}>
                <td data-label={t("mf.class")}><ObjectStatus tone={CLASS_TONE[c.classification]}>{t(`mf.classes.${c.classification}`)}</ObjectStatus></td>
                <td data-label={t("mf.daysLateFrom")}>{c.fromDays === 0 ? t("mf.current") : `${c.fromDays}+`}</td>
                <td data-label={t("mf.loans")} className="num">{c.loans}</td>
                <td data-label={t("mf.outstanding")} className="num">{formatMoney(c.outstanding)}</td>
                <td data-label={t("mf.rate")} className="num">{pct(c.rate)}</td>
                <td data-label={t("mf.provision")} className="num strong">{formatMoney(c.provision)}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={2} className="strong">{t("common.total")}</td><td className="num strong">{p.count}</td><td className="num strong">{formatMoney(p.outstanding)}</td>
              <td /><td className="num strong">{formatMoney(p.required)}</td></tr></tfoot>
          </table>
        </section>
        <section className="object-section">
          <h2>{t("mf.byBranch")}</h2>
          <table className="table responsive">
            <thead><tr><th>{t("mf.branch")}</th><th className="num">{t("mf.loans")}</th><th className="num">{t("mf.outstanding")}</th><th className="num">{t("mf.atRisk30")}</th>
              <th className="num">PAR 30</th><th className="num">{t("mf.provision")}</th></tr></thead>
            <tbody>{p.branches.map((b) => (
              <tr key={b.branchId}>
                <td data-label={t("mf.branch")} className="strong">{b.branchName}</td>
                <td data-label={t("mf.loans")} className="num">{b.loans}</td>
                <td data-label={t("mf.outstanding")} className="num">{formatMoney(b.outstanding)}</td>
                <td data-label={t("mf.atRisk30")} className="num">{formatMoney(b.atRisk30)}</td>
                <td data-label="PAR 30" className="num"><ObjectStatus tone={b.par30 > 0.05 ? "negative" : b.par30 > 0 ? "critical" : "positive"}>{pct(b.par30)}</ObjectStatus></td>
                <td data-label={t("mf.provision")} className="num">{formatMoney(b.provision)}</td>
              </tr>
            ))}</tbody>
          </table>
        </section>
        <section className="object-section">
          <h2>{t("mf.loansInBook")}</h2>
          {p.loans.length ? <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("mf.member")}</th><th>{t("mf.disbursedOn")}</th><th className="num">{t("mf.principal")}</th><th className="num">{t("mf.outstanding")}</th>
              <th className="num">{t("mf.overdue")}</th><th>{t("mf.class")}</th><th className="num">{t("mf.provision")}</th></tr></thead>
            <tbody>{p.loans.map((l) => (
              <tr key={l.loanId} className="navigable" onClick={() => void navigate({ to: "/savings-loans/loans/$id", params: { id: l.loanId } })}>
                <td data-label={t("fields.number")} className="mono">{l.number}</td>
                <td data-label={t("mf.member")}>{l.memberName}<div className="muted small">{l.branchName}{l.loanOfficerName ? ` · ${l.loanOfficerName}` : ""}</div></td>
                <td data-label={t("mf.disbursedOn")}>{date(l.disbursedOn)}</td>
                <td data-label={t("mf.principal")} className="num">{formatMoney(l.principal)}</td>
                <td data-label={t("mf.outstanding")} className="num strong">{formatMoney(l.outstanding)}</td>
                <td data-label={t("mf.overdue")} className="num">{l.overdue > 0 ? formatMoney(l.overdue) : "—"}</td>
                <td data-label={t("mf.class")}><ObjectStatus tone={CLASS_TONE[l.classification]}>{t(`mf.classes.${l.classification}`)}</ObjectStatus>
                  {l.daysInArrears > 0 && <div className="muted small">{t("mf.daysLate", { count: l.daysInArrears })}</div>}
                  {l.reschedules > 0 && <div className="muted small">{t("mf.rescheduledShort")}</div>}</td>
                <td data-label={t("mf.provision")} className="num">{formatMoney(l.provision)}</td>
              </tr>
            ))}</tbody>
          </table> : <div className="empty">{t("common.empty")}</div>}
          {p.writtenOff > 0 && <p className="muted small">{t("mf.writtenOffTotal", { amount: formatMoney(p.writtenOff) })}{p.recovered > 0 && ` ${t("mf.recoveredTotal", { amount: formatMoney(p.recovered) })}`}</p>}
          {p.rescheduled > 0 && <p className="muted small">{t("mf.rescheduledTotal", { amount: formatMoney(p.rescheduled) })}</p>}
        </section>
      </>}
      <section className="object-section">
        <h2>{t("mf.provisionRuns")}</h2>
        {runs.data?.length ? <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th className="num">{t("mf.portfolioTotal")}</th><th className="num">{t("mf.required")}</th>
            <th className="num">{t("mf.bookedBefore")}</th><th className="num">{t("mf.adjustment")}</th><th>{t("fields.status")}</th><th /></tr></thead>
          <tbody>{runs.data.map((r) => (
            <tr key={r.id}>
              <td data-label={t("fields.number")} className="mono">{r.number}</td>
              <td data-label={t("fleet.date")}>{date(r.date)}</td>
              <td data-label={t("mf.portfolioTotal")} className="num">{formatMoney(r.portfolio)}</td>
              <td data-label={t("mf.required")} className="num">{formatMoney(r.required)}</td>
              <td data-label={t("mf.bookedBefore")} className="num">{formatMoney(r.bookedBefore)}</td>
              <td data-label={t("mf.adjustment")} className="num strong">{formatMoney(r.adjustment)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={r.status === "Submitted" ? "positive" : "negative"}>{t(`status.${r.status}`)}</ObjectStatus></td>
              <td>{r.id === latest?.id && can(me, "microfinance.provision.post") && <button className="secondary small" data-confirm={t("ui.confirmCancel")}
                onClick={() => cancel.mutate(r.id)} disabled={cancel.isPending}>{t("common.cancel")}</button>}</td>
            </tr>
          ))}</tbody>
        </table> : <div className="empty">{t("common.empty")}</div>}
        <p className="muted small">{t("mf.provisionHint")}</p>
      </section>
    </DynamicPage>
  );
}

/** The collection sheet: what falls due in a period, and what is already late, by loan officer, with the member's phone to call. */
export function CollectionSheet() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const month = ethiopianMonthOf(todayIso());
  const [from, setFrom] = useState(todayIso());
  const [to, setTo] = useState(month.to);
  const [branchId, setBranchId] = useState("");
  const [officerId, setOfficerId] = useState("");
  const branches = useBranches();
  const officers = useQuery({ queryKey: ["employees", company?.id], queryFn: () => api<EmployeeDto[]>(`/api/core/employees?companyId=${company!.id}`),
    enabled: !!company && can(me, "core.employees.read") });
  const due = useQuery({
    queryKey: ["mf-due", company?.id, from, to, branchId, officerId],
    queryFn: () => api<DueRowDto[]>(`/api/microfinance/due?companyId=${company!.id}&from=${from}&to=${to}${branchId ? `&branchId=${branchId}` : ""}${officerId ? `&loanOfficerId=${officerId}` : ""}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const rows = due.data ?? [];
  const late = rows.filter((r) => r.daysLate > 0);
  const total = rows.reduce((s, r) => s + r.left + r.penalty, 0);

  return (
    <ListReport
      title={t("nav.collectionSheet")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          <FilterField label={t("mf.branch")}>
            <select value={branchId} onChange={(e) => setBranchId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{branches.data?.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
            </select>
          </FilterField>
          {officers.data && <FilterField label={t("mf.loanOfficer")}>
            <select value={officerId} onChange={(e) => setOfficerId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{officers.data.map((e) => <option key={e.id} value={e.id}>{e.fullName}</option>)}
            </select>
          </FilterField>}
        </FilterBar>
      }
      messages={rows.length > 0 && <MessageStrip tone={late.length ? "critical" : "information"}>{t("mf.dueTotals", { count: rows.length, total: formatMoney(total), late: late.length,
        lateAmount: formatMoney(late.reduce((s, r) => s + r.left + r.penalty, 0)) })}</MessageStrip>}
      tableTitle={t("nav.collectionSheet")}
      count={rows.length}
      actions={<button className="secondary" onClick={() => window.print()}>{t("mf.print")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("mf.dueOn")}</th><th>{t("mf.member")}</th><th>{t("mf.phone")}</th><th>{t("fields.number")}</th><th>#</th><th className="num">{t("mf.principal")}</th>
            <th className="num">{t("mf.interest")}</th><th className="num">{t("mf.toCollect")}</th><th>{t("mf.collected")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={`${r.loanId}-${r.installment}`} className="navigable" onClick={() => void navigate({ to: "/savings-loans/loans/$id", params: { id: r.loanId } })}>
              <td data-label={t("mf.dueOn")}>{formatDate(r.dueOn, me.calendar, am)}{r.daysLate > 0 && <div><ObjectStatus tone="negative">{t("mf.daysLate", { count: r.daysLate })}</ObjectStatus></div>}</td>
              <td data-label={t("mf.member")} className="strong">{r.memberName}<div className="muted small">{r.branchName}{r.loanOfficerName ? ` · ${r.loanOfficerName}` : ""}</div></td>
              <td data-label={t("mf.phone")}>{r.phone ? <a href={`tel:${r.phone}`} onClick={(e) => e.stopPropagation()}>{r.phone}</a> : "—"}</td>
              <td data-label={t("fields.number")} className="mono">{r.loanNumber}</td>
              <td data-label="#">{r.installment}</td>
              <td data-label={t("mf.principal")} className="num">{formatMoney(r.principal)}</td>
              <td data-label={t("mf.interest")} className="num">{formatMoney(r.interest)}</td>
              <td data-label={t("mf.toCollect")} className="num strong">{formatMoney(r.left + r.penalty)}
                {r.penalty > 0 && <div className="muted small">{t("mf.withPenalty", { amount: formatMoney(r.penalty) })}</div>}</td>
              <td data-label={t("mf.collected")} className="signature-cell" />
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{due.isPending ? t("common.loading") : t("mf.nothingDue")}</div>}
    </ListReport>
  );
}

type Editing<T> = T | "new" | null;

/** Savings and loan products: rates, limits, the share of savings and the guarantors a loan needs, and the ledger accounts they post to. */
export function Products() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const savings = useSavingsProducts();
  const loans = useLoanProducts();
  const [saving, setSaving] = useState<Editing<SavingsProductDto>>(null);
  const [lending, setLending] = useState<Editing<LoanProductDto>>(null);
  const [kind, setKind] = useState<string | null>(null);
  const done = () => { invalidateMicrofinance(queryClient); setSaving(null); setLending(null); setKind(null); };
  const setUp = useMutation({ mutationFn: () => post<string[]>(`/api/microfinance/companies/${company!.id}/accounts`) });
  const saveSavings = useMutation({
    mutationFn: (body: object) => (saving && saving !== "new" ? put(`/api/microfinance/savings-products/${saving.id}`, body) : post("/api/microfinance/savings-products", body)),
    onSuccess: done,
  });
  const saveLoan = useMutation({
    mutationFn: (body: object) => (lending && lending !== "new" ? put(`/api/microfinance/loan-products/${lending.id}`, body) : post("/api/microfinance/loan-products", body)),
    onSuccess: done,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const mayEdit = can(me, "microfinance.products.edit");
  const sp = saving && saving !== "new" ? saving : null;
  const lp = lending && lending !== "new" ? lending : null;
  const savingsKind = kind ?? sp?.kind ?? "Voluntary";
  const onSavings = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    saveSavings.mutate({ companyId: company.id, code: f.code, name: f.name, kind: f.kind, annualRate: rateOf(f.annualRate), minimumBalance: Number(f.minimumBalance ?? 0),
      termMonths: f.kind === "FixedTerm" ? Number(f.termMonths) : null, earlyRate: f.kind === "FixedTerm" ? rateOf(f.earlyRate) : null,
      interestTaxRate: f.interestTaxRate !== undefined ? rateOf(f.interestTaxRate) : null, accountCode: f.accountCode ?? null, interestExpenseAccountCode: f.interestExpenseAccountCode ?? null,
      taxAccountCode: f.taxAccountCode ?? null, isActive: f.isActive !== "false" });
  };
  const onLoan = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    saveLoan.mutate({ companyId: company.id, code: f.code, name: f.name, annualRate: rateOf(f.annualRate), method: f.method, minAmount: Number(f.minAmount ?? 0),
      maxAmount: f.maxAmount ? Number(f.maxAmount) : null, maxTermMonths: Number(f.maxTermMonths), serviceFeeRate: rateOf(f.serviceFeeRate), requiredSavingsRate: rateOf(f.requiredSavingsRate),
      guarantorsRequired: Number(f.guarantorsRequired ?? 0), portfolioAccountCode: f.portfolioAccountCode ?? null, interestIncomeAccountCode: f.interestIncomeAccountCode ?? null,
      feeIncomeAccountCode: f.feeIncomeAccountCode ?? null, isActive: f.isActive !== "false", frequency: f.frequency, penaltyRate: rateOf(f.penaltyRate),
      penaltyGraceDays: Number(f.penaltyGraceDays ?? 0), penaltyIncomeAccountCode: f.penaltyIncomeAccountCode ?? null,
      maxDebtServiceRatio: f.maxDebtServiceRatio ? rateOf(f.maxDebtServiceRatio) : null, minMembershipMonths: Number(f.minMembershipMonths ?? 0) });
  };
  const num = (v: number) => (v * 100).toLocaleString("en-US", { maximumFractionDigits: 4, useGrouping: false });

  return (
    <DynamicPage title={t("nav.mfProducts")} actions={mayEdit && <button className="secondary" onClick={() => setUp.mutate()} disabled={setUp.isPending}>{t("mf.setUpAccounts")}</button>}>
      {setUp.isError && <MessageStrip tone="negative">{setUp.error.message}</MessageStrip>}
      {setUp.data && <MessageStrip tone="positive">{setUp.data.length ? t("mf.accountsAdded", { codes: setUp.data.join(", ") }) : t("mf.accountsThere")}</MessageStrip>}
      <section className="object-section">
        <h2>{t("mf.savingsProducts")} {mayEdit && <button className="small" onClick={() => setSaving("new")}>{t("mf.newProduct")}</button>}</h2>
        {savings.data?.length ? <table className="table responsive">
          <thead><tr><th>{t("mf.code")}</th><th>{t("fields.name")}</th><th>{t("mf.kind")}</th><th className="num">{t("mf.annualRate")}</th><th className="num">{t("mf.minimumBalance")}</th>
            <th className="num">{t("mf.tax")}</th><th>{t("mf.ledgerAccount")}</th></tr></thead>
          <tbody>{savings.data.map((p) => (
            <tr key={p.id} className={mayEdit ? "navigable" : undefined} onClick={() => mayEdit && setSaving(p)}>
              <td data-label={t("mf.code")} className="mono strong">{p.code}</td>
              <td data-label={t("fields.name")}>{p.name}{!p.isActive && <span className="muted small"> · {t("mf.inactive")}</span>}</td>
              <td data-label={t("mf.kind")}>{t(`mf.kinds.${p.kind}`)}{p.termMonths && <div className="muted small">{t("mf.fixedTerms", { count: p.termMonths, early: pct(p.earlyRate ?? 0) })}</div>}</td>
              <td data-label={t("mf.annualRate")} className="num">{pct(p.annualRate)}</td>
              <td data-label={t("mf.minimumBalance")} className="num">{formatMoney(p.minimumBalance)}</td>
              <td data-label={t("mf.tax")} className="num">{pct(p.interestTaxRate)}</td>
              <td data-label={t("mf.ledgerAccount")} className="mono">{p.accountCode}</td>
            </tr>
          ))}</tbody>
        </table> : <div className="empty">{t("mf.noProducts")}</div>}
      </section>
      <section className="object-section">
        <h2>{t("mf.loanProducts")} {mayEdit && <button className="small" onClick={() => setLending("new")}>{t("mf.newProduct")}</button>}</h2>
        {loans.data?.length ? <table className="table responsive">
          <thead><tr><th>{t("mf.code")}</th><th>{t("fields.name")}</th><th className="num">{t("mf.annualRate")}</th><th>{t("mf.method")}</th><th className="num">{t("mf.limits")}</th>
            <th className="num">{t("mf.serviceFee")}</th><th className="num">{t("mf.savingsNeeded")}</th><th className="num">{t("mf.guarantors")}</th></tr></thead>
          <tbody>{loans.data.map((p) => (
            <tr key={p.id} className={mayEdit ? "navigable" : undefined} onClick={() => mayEdit && setLending(p)}>
              <td data-label={t("mf.code")} className="mono strong">{p.code}</td>
              <td data-label={t("fields.name")}>{p.name}{!p.isActive && <span className="muted small"> · {t("mf.inactive")}</span>}</td>
              <td data-label={t("mf.annualRate")} className="num">{pct(p.annualRate)}{p.penaltyRate > 0 && <div className="muted small">{t("mf.penaltyShort", { rate: pct(p.penaltyRate) })}</div>}</td>
              <td data-label={t("mf.method")}>{t(`mf.methods.${p.method}`)}<div className="muted small">{t(`mf.frequencies.${p.frequency}`)}</div></td>
              <td data-label={t("mf.limits")} className="num">{formatMoney(p.minAmount)} – {p.maxAmount ? formatMoney(p.maxAmount) : "…"}<div className="muted small">{t("mf.upToMonths", { count: p.maxTermMonths })}</div></td>
              <td data-label={t("mf.serviceFee")} className="num">{pct(p.serviceFeeRate)}</td>
              <td data-label={t("mf.savingsNeeded")} className="num">{pct(p.requiredSavingsRate)}</td>
              <td data-label={t("mf.guarantors")} className="num">{p.guarantorsRequired}</td>
            </tr>
          ))}</tbody>
        </table> : <div className="empty">{t("mf.noProducts")}</div>}
        <p className="muted small">{t("mf.productsHint")}</p>
      </section>
      <Dialog open={saving !== null} wide title={sp ? `${sp.code} · ${sp.name}` : t("mf.newSavingsProduct")} onClose={() => { setSaving(null); setKind(null); }} footer={<>
        {saveSavings.isError && <span className="error">{saveSavings.error.message}</span>}
        <button type="submit" form="savings-product" disabled={saveSavings.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => setSaving(null)}>{t("common.cancel")}</button>
      </>}>
        <form id="savings-product" className="form-columns" onSubmit={onSavings} key={sp?.id ?? String(saving)}>
          <label>{t("mf.code")}<span className="required" aria-hidden>*</span><input name="code" required defaultValue={sp?.code} maxLength={20} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required defaultValue={sp?.name} /></label>
          <label>{t("mf.kind")}<select name="kind" value={savingsKind} onChange={(e) => setKind(e.target.value)} disabled={!!sp}>
            <option value="Voluntary">{t("mf.kinds.Voluntary")}</option><option value="Compulsory">{t("mf.kinds.Compulsory")}</option>
            <option value="FixedTerm">{t("mf.kinds.FixedTerm")}</option></select>
            {sp && <input type="hidden" name="kind" value={sp.kind} />}</label>
          <label>{t("mf.annualRatePct")}<span className="required" aria-hidden>*</span><input type="number" name="annualRate" step="0.01" min="0" required defaultValue={sp ? num(sp.annualRate) : "7"} /></label>
          {savingsKind === "FixedTerm" && <>
            <label>{t("mf.termMonths")}<span className="required" aria-hidden>*</span><input type="number" name="termMonths" min="1" max="120" required defaultValue={sp?.termMonths ?? 12} /></label>
            <label>{t("mf.earlyRatePct")}<input type="number" name="earlyRate" step="0.01" min="0" defaultValue={sp?.earlyRate != null ? num(sp.earlyRate) : "0"} title={t("mf.earlyRateHint")} /></label>
          </>}
          <label>{t(savingsKind === "FixedTerm" ? "mf.minimumDeposit" : "mf.minimumBalance")}<input type="number" name="minimumBalance" step="0.01" min="0" defaultValue={sp?.minimumBalance ?? 0} /></label>
          <label>{t("mf.taxPct")}<input type="number" name="interestTaxRate" step="0.01" min="0" max="100" defaultValue={sp ? num(sp.interestTaxRate) : ""} placeholder="5" title={t("mf.taxHint")} /></label>
          <label>{t("mf.ledgerAccount")}<input name="accountCode" defaultValue={sp?.accountCode ?? ""} placeholder={t("mf.savingsAccountHint")} inputMode="numeric" /></label>
          <label>{t("mf.expenseAccount")}<input name="interestExpenseAccountCode" defaultValue={sp?.interestExpenseAccountCode ?? ""} placeholder="6800" inputMode="numeric" /></label>
          <label>{t("mf.taxAccount")}<input name="taxAccountCode" defaultValue={sp?.taxAccountCode ?? ""} placeholder="2400" inputMode="numeric" /></label>
          {sp && <label>{t("fields.status")}<select name="isActive" defaultValue={String(sp.isActive)}><option value="true">{t("mf.active")}</option><option value="false">{t("mf.inactive")}</option></select></label>}
        </form>
        <p className="muted small">{t(savingsKind === "FixedTerm" ? "mf.fixedProductHint" : "mf.savingsProductHint")}</p>
      </Dialog>
      <Dialog open={lending !== null} wide title={lp ? `${lp.code} · ${lp.name}` : t("mf.newLoanProduct")} onClose={() => setLending(null)} footer={<>
        {saveLoan.isError && <span className="error">{saveLoan.error.message}</span>}
        <button type="submit" form="loan-product" disabled={saveLoan.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => setLending(null)}>{t("common.cancel")}</button>
      </>}>
        <form id="loan-product" className="form-columns" onSubmit={onLoan} key={lp?.id ?? String(lending)}>
          <label>{t("mf.code")}<span className="required" aria-hidden>*</span><input name="code" required defaultValue={lp?.code} maxLength={20} /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required defaultValue={lp?.name} /></label>
          <label>{t("mf.annualRatePct")}<span className="required" aria-hidden>*</span><input type="number" name="annualRate" step="0.01" min="0" required defaultValue={lp ? num(lp.annualRate) : "18"} /></label>
          <label>{t("mf.method")}<select name="method" defaultValue={lp?.method ?? "DecliningBalance"}>
            <option value="DecliningBalance">{t("mf.methods.DecliningBalance")}</option><option value="Flat">{t("mf.methods.Flat")}</option></select></label>
          <label>{t("mf.minAmount")}<input type="number" name="minAmount" step="0.01" min="0" defaultValue={lp?.minAmount ?? 1000} /></label>
          <label>{t("mf.maxAmount")}<input type="number" name="maxAmount" step="0.01" min="0" defaultValue={lp?.maxAmount ?? ""} /></label>
          <label>{t("mf.maxTerm")}<span className="required" aria-hidden>*</span><input type="number" name="maxTermMonths" min="1" required defaultValue={lp?.maxTermMonths ?? 24} /></label>
          <label>{t("mf.feePct")}<input type="number" name="serviceFeeRate" step="0.01" min="0" defaultValue={lp ? num(lp.serviceFeeRate) : "2"} /></label>
          <label>{t("mf.savingsPct")}<input type="number" name="requiredSavingsRate" step="0.01" min="0" defaultValue={lp ? num(lp.requiredSavingsRate) : "25"} title={t("mf.savingsPctHint")} /></label>
          <label>{t("mf.guarantorsRequired")}<input type="number" name="guarantorsRequired" min="0" defaultValue={lp?.guarantorsRequired ?? 1} /></label>
          <label>{t("mf.frequency")}<select name="frequency" defaultValue={lp?.frequency ?? "Monthly"}>
            {(["Monthly", "Fortnightly", "Weekly"] as const).map((x) => <option key={x} value={x}>{t(`mf.frequencies.${x}`)}</option>)}</select></label>
          <label>{t("mf.penaltyPct")}<input type="number" name="penaltyRate" step="0.01" min="0" defaultValue={lp ? num(lp.penaltyRate) : "0"} title={t("mf.penaltyPctHint")} /></label>
          <label>{t("mf.graceDays")}<input type="number" name="penaltyGraceDays" min="0" max="90" defaultValue={lp?.penaltyGraceDays ?? 0} /></label>
          <label>{t("mf.maxDsrPct")}<input type="number" name="maxDebtServiceRatio" step="0.01" min="0.01" max="100" defaultValue={lp?.maxDebtServiceRatio != null ? num(lp.maxDebtServiceRatio) : ""}
            placeholder={t("mf.noLimit")} title={t("mf.maxDsrHint")} /></label>
          <label>{t("mf.minMembershipMonths")}<input type="number" name="minMembershipMonths" min="0" max="120" defaultValue={lp?.minMembershipMonths ?? 0}
            title={t("mf.minMembershipMonthsHint")} /></label>
          <label>{t("mf.penaltyAccount")}<input name="penaltyIncomeAccountCode" defaultValue={lp?.penaltyIncomeAccountCode ?? ""} placeholder="4350" inputMode="numeric" /></label>
          <label>{t("mf.portfolioAccount")}<input name="portfolioAccountCode" defaultValue={lp?.portfolioAccountCode ?? ""} placeholder="1600" inputMode="numeric" /></label>
          <label>{t("mf.interestAccount")}<input name="interestIncomeAccountCode" defaultValue={lp?.interestIncomeAccountCode ?? ""} placeholder="4320" inputMode="numeric" /></label>
          <label>{t("mf.feeAccount")}<input name="feeIncomeAccountCode" defaultValue={lp?.feeIncomeAccountCode ?? ""} placeholder="4330" inputMode="numeric" /></label>
          {lp && <label>{t("fields.status")}<select name="isActive" defaultValue={String(lp.isActive)}><option value="true">{t("mf.active")}</option><option value="false">{t("mf.inactive")}</option></select></label>}
        </form>
        <p className="muted small">{t("mf.loanProductHint")}</p>
      </Dialog>
    </DynamicPage>
  );
}

/** The provisioning classes: how many days late puts a loan in each, and the share of it to provide (NBE directive defaults). */
export function MicrofinanceSettings() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const settings = useQuery({ queryKey: ["mf-settings", company?.id], queryFn: () => api<MicrofinanceSettingsDto>(`/api/microfinance/settings?companyId=${company!.id}`), enabled: !!company });
  const save = useMutation({ mutationFn: (body: object) => put<MicrofinanceSettingsDto>("/api/microfinance/settings", body),
    onSuccess: (s) => { queryClient.setQueryData(["mf-settings", company?.id], s); invalidateMicrofinance(queryClient); } });
  if (!company) return <p>{t("common.noCompany")}</p>;
  if (!settings.data) return settings.isError ? <MessageStrip tone="negative">{settings.error.message}</MessageStrip> : <p className="muted">{t("common.loading")}</p>;
  const s = settings.data;
  const mayEdit = can(me, "microfinance.settings.edit");
  const num = (v: number) => (v * 100).toLocaleString("en-US", { maximumFractionDigits: 4, useGrouping: false });
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    save.mutate({ companyId: company.id, specialMentionDays: Number(f.specialMentionDays), substandardDays: Number(f.substandardDays), doubtfulDays: Number(f.doubtfulDays),
      lossDays: Number(f.lossDays), passRate: rateOf(f.passRate), specialMentionRate: rateOf(f.specialMentionRate), substandardRate: rateOf(f.substandardRate),
      doubtfulRate: rateOf(f.doubtfulRate), lossRate: rateOf(f.lossRate), provisionAccountCode: f.provisionAccountCode ?? null, provisionExpenseAccountCode: f.provisionExpenseAccountCode ?? null,
      recoveryIncomeAccountCode: f.recoveryIncomeAccountCode ?? null, takeOnAccountCode: f.takeOnAccountCode ?? null, shareValue: f.shareValue ? Number(f.shareValue) : null,
      minimumShares: Number(f.minimumShares ?? 0), shareCapitalAccountCode: f.shareCapitalAccountCode ?? null, dividendTaxRate: f.dividendTaxRate !== undefined ? rateOf(f.dividendTaxRate) : null,
      dividendTaxAccountCode: f.dividendTaxAccountCode ?? null, dividendSourceAccountCode: f.dividendSourceAccountCode ?? null, remindersEnabled: f.remindersEnabled === "on",
      reminderDaysBefore: Number(f.reminderDaysBefore ?? 2), smsSignature: f.smsSignature ?? "",
      approval: { requireAppraisal: f.requireAppraisal === "on", allowSelfApproval: f.allowSelfApproval === "on", requireSignedAgreement: f.requireSignedAgreement === "on",
        committeeThreshold: f.committeeThreshold ? Number(f.committeeThreshold) : null },
      eligibility: { requireKyc: f.requireKyc === "on", requireMinimumShares: f.requireMinimumShares === "on",
        maxDaysInArrears: f.maxDaysInArrears ? Number(f.maxDaysInArrears) : null, maxOpenLoans: f.maxOpenLoans ? Number(f.maxOpenLoans) : null } });
  };
  const rows: [string, string | null, string][] = [
    ["Pass", null, "passRate"], ["SpecialMention", "specialMentionDays", "specialMentionRate"], ["Substandard", "substandardDays", "substandardRate"],
    ["Doubtful", "doubtfulDays", "doubtfulRate"], ["Loss", "lossDays", "lossRate"],
  ];
  const value = (k: string) => (s as unknown as Record<string, number>)[k] ?? 0;

  return (
    <DynamicPage title={t("nav.mfSettings")} footer={mayEdit && <>
      {save.isError && <span className="error">{save.error.message}</span>}
      {save.isSuccess && <span className="muted">{t("mf.saved")}</span>}
      <button type="submit" form="mf-settings" disabled={save.isPending}>{t("common.save")}</button>
    </>}>
      <form id="mf-settings" onSubmit={onSubmit} key={JSON.stringify(s)}>
        <section className="object-section">
          <h2>{t("mf.classesTitle")}</h2>
          <table className="table">
            <thead><tr><th>{t("mf.class")}</th><th>{t("mf.fromDaysLate")}</th><th>{t("mf.provisionPct")}</th></tr></thead>
            <tbody>{rows.map(([c, days, rate]) => (
              <tr key={c}>
                <td><ObjectStatus tone={CLASS_TONE[c as keyof typeof CLASS_TONE]}>{t(`mf.classes.${c}`)}</ObjectStatus></td>
                <td>{days ? <input type="number" name={days} min="1" required defaultValue={value(days)} disabled={!mayEdit} aria-label={t("mf.fromDaysLate")} /> : t("mf.current")}</td>
                <td><input type="number" name={rate} step="0.01" min="0" max="100" required defaultValue={num(value(rate))} disabled={!mayEdit} aria-label={t("mf.provisionPct")} /></td>
              </tr>
            ))}</tbody>
          </table>
          <p className="muted small">{t("mf.classesHint")}</p>
        </section>
        <section className="object-section">
          <h2>{t("mf.provisionAccounts")}</h2>
          <div className="form-columns">
            <label>{t("mf.provisionAccount")}<input name="provisionAccountCode" defaultValue={s.provisionAccountCode} disabled={!mayEdit} inputMode="numeric" /></label>
            <label>{t("mf.provisionExpense")}<input name="provisionExpenseAccountCode" defaultValue={s.provisionExpenseAccountCode} disabled={!mayEdit} inputMode="numeric" /></label>
            <label>{t("mf.recoveryAccount")}<input name="recoveryIncomeAccountCode" defaultValue={s.recoveryIncomeAccountCode} disabled={!mayEdit} inputMode="numeric" /></label>
            <label>{t("mf.takeOnAccount")}<input name="takeOnAccountCode" defaultValue={s.takeOnAccountCode} disabled={!mayEdit} inputMode="numeric" title={t("mf.takeOnAccountHint")} /></label>
          </div>
        </section>
        <section className="object-section">
          <h2>{t("mf.eligibilityRules")}</h2>
          <div className="form-columns">
            <label className="check wide"><input type="checkbox" name="requireKyc" defaultChecked={s.requireKyc} disabled={!mayEdit} />{t("mf.requireKyc")}</label>
            <label className="check wide"><input type="checkbox" name="requireMinimumShares" defaultChecked={s.requireMinimumShares} disabled={!mayEdit} />
              {t("mf.requireMinimumShares", { count: s.minimumShares })}</label>
            <label>{t("mf.maxDaysInArrears")}<input type="number" name="maxDaysInArrears" min="0" max="365" defaultValue={s.maxDaysInArrears ?? ""} disabled={!mayEdit}
              placeholder={t("mf.noCheck")} title={t("mf.maxDaysInArrearsHint")} /></label>
            <label>{t("mf.maxOpenLoans")}<input type="number" name="maxOpenLoans" min="1" max="20" defaultValue={s.maxOpenLoans ?? ""} disabled={!mayEdit}
              placeholder={t("mf.noLimit")} /></label>
          </div>
          <p className="muted small">{t("mf.eligibilityRulesHint")}</p>
        </section>
        <section className="object-section">
          <h2>{t("mf.approvalRules")}</h2>
          <div className="form-columns">
            <label className="check wide"><input type="checkbox" name="requireAppraisal" defaultChecked={s.requireAppraisal} disabled={!mayEdit} />{t("mf.requireAppraisal")}</label>
            <label className="check wide"><input type="checkbox" name="allowSelfApproval" defaultChecked={s.allowSelfApproval} disabled={!mayEdit} />{t("mf.allowSelfApproval")}</label>
            <label className="check wide"><input type="checkbox" name="requireSignedAgreement" defaultChecked={s.requireSignedAgreement} disabled={!mayEdit} />{t("mf.requireSignedAgreement")}</label>
            <label>{t("mf.committeeThreshold")}<input type="number" name="committeeThreshold" step="0.01" min="0.01" defaultValue={s.committeeThreshold ?? ""} disabled={!mayEdit}
              placeholder={t("mf.noThreshold")} /></label>
          </div>
          <p className="muted small">{t("mf.approvalRulesHint")}</p>
        </section>
        <section className="object-section">
          <h2>{t("mf.sharesTitle")}</h2>
          <div className="form-columns">
            <label>{t("mf.shareValue")}<input type="number" name="shareValue" step="0.01" min="0.01" defaultValue={s.shareValue} disabled={!mayEdit} title={t("mf.shareValueHint")} /></label>
            <label>{t("mf.minimumShares")}<input type="number" name="minimumShares" min="0" defaultValue={s.minimumShares} disabled={!mayEdit} /></label>
            <label>{t("mf.shareCapitalAccount")}<input name="shareCapitalAccountCode" defaultValue={s.shareCapitalAccountCode} disabled={!mayEdit} inputMode="numeric" /></label>
            <label>{t("mf.dividendTaxPct")}<input type="number" name="dividendTaxRate" step="0.01" min="0" max="100" defaultValue={num(s.dividendTaxRate)} disabled={!mayEdit} title={t("mf.dividendTaxHint")} /></label>
            <label>{t("mf.dividendTaxAccount")}<input name="dividendTaxAccountCode" defaultValue={s.dividendTaxAccountCode} disabled={!mayEdit} inputMode="numeric" /></label>
            <label>{t("mf.dividendSource")}<input name="dividendSourceAccountCode" defaultValue={s.dividendSourceAccountCode} disabled={!mayEdit} inputMode="numeric" /></label>
          </div>
          <p className="muted small">{t("mf.sharesSettingsHint")}</p>
        </section>
        <section className="object-section">
          <h2>{t("mf.remindersTitle")}</h2>
          {!s.smsGateway && <MessageStrip tone="critical">{t("mf.noGateway")}</MessageStrip>}
          <div className="form-columns">
            <label className="check"><input type="checkbox" name="remindersEnabled" defaultChecked={s.remindersEnabled} disabled={!mayEdit} />{t("mf.remindersEnabled")}</label>
            <label>{t("mf.reminderDaysBefore")}<input type="number" name="reminderDaysBefore" min="1" max="14" defaultValue={s.reminderDaysBefore} disabled={!mayEdit} /></label>
            <label>{t("mf.smsSignature")}<input name="smsSignature" maxLength={40} defaultValue={s.smsSignature ?? ""} disabled={!mayEdit} placeholder={company.name} /></label>
          </div>
          <p className="muted small">{t("mf.remindersHint")}</p>
        </section>
      </form>
      <p className="muted small"><Link to="/savings-loans/portfolio">{t("nav.portfolio")}</Link></p>
    </DynamicPage>
  );
}
