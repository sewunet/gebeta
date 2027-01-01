import { Link } from "@tanstack/react-router";
import { documentSteps } from "../../lib/lifecycle";
import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { useBankAccounts } from "../../lib/queries";
import { can, rightsOn, type EmployeeAdvanceDto, type EmployeeGradeDto, type ExpenseCategoryDto, type PerDiemClaimDto, type PerDiemComponentDto, type PerDiemGradeDto,
  type TripRule } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectStatus, type Tone } from "../../ui/fiori";
import { ChildTable, movedRow, withoutRows } from "../../ui/DocForm";
import { DateField } from "../../app/DateField";
import { AmendmentNotes, AmendmentTag, FormModeNote, LifecycleActions } from "../../app/Lifecycle";
import { SearchSelect } from "../../ui/SearchSelect";

const TONE: Record<PerDiemClaimDto["state"], Tone> = { Draft: "critical", Pending: "information", Approved: "positive", Rejected: "negative", Paid: "positive", Cancelled: "neutral" };

function useGrades() {
  const { company } = useSession();
  return useQuery({ queryKey: ["per-diem-grades", company?.id], queryFn: () => api<PerDiemGradeDto[]>(`/api/hr/per-diem-grades?companyId=${company!.id}`), enabled: !!company });
}

function useCategories() {
  const { company } = useSession();
  return useQuery({ queryKey: ["expense-categories", company?.id], queryFn: () => api<ExpenseCategoryDto[]>(`/api/hr/expense-categories?companyId=${company!.id}`),
    enabled: !!company });
}

function useEmployeeGrades() {
  const { company } = useSession();
  return useQuery({ queryKey: ["employee-grades", company?.id], queryFn: () => api<EmployeeGradeDto[]>(`/api/hr/employee-grades?companyId=${company!.id}`), enabled: !!company });
}

function useAdvances() {
  const { company } = useSession();
  return useQuery({ queryKey: ["advances", company?.id], queryFn: () => api<EmployeeAdvanceDto[]>(`/api/hr/advances?companyId=${company!.id}`), enabled: !!company });
}

/** Cash or bank accounts to pay from or return to: cash on hand and the company's bank accounts (1120 when none is set up). */
function PayAccountOptions() {
  const { t } = useTranslation();
  const bankAccounts = useBankAccounts();
  return <>
    <option value="1110">1110 · {t("claims.cash")}</option>
    {bankAccounts.data?.length
      ? bankAccounts.data.map((b) => <option key={b.id} value={b.ledgerAccountCode}>{b.ledgerAccountCode} · {b.bankName} · {b.name}</option>)
      : <option value="1120">1120 · {t("claims.bank")}</option>}
  </>;
}

const money = (v: FormDataEntryValue | null) => (v === null || v === "" ? null : Number(v));

/** The grade's daily basis and trip rules in one line, for the claim form and the grade list. */
function gradeRule(t: (key: string, o?: Record<string, unknown>) => string, g: PerDiemGradeDto) {
  const daily = g.basis === "SalaryPercent" ? t("grades.percentOfSalary", { percent: g.salaryPercent }) : formatMoney(g.dailyRate);
  const rules = [g.departureAfter && t("grades.noBreakfast", { time: g.departureAfter.slice(0, 5) }), g.returnBefore && t("grades.noDinner", { time: g.returnBefore.slice(0, 5) })]
    .filter(Boolean).join("; ");
  return `${t("grades.dailyRate")}: ${daily}${rules ? ` · ${rules}` : ""}`;
}

const TRIP_RULES: TripRule[] = ["None", "Breakfast", "Dinner"];

/** A grade's form: basis, limits, trip rules, components (shares of the daily amount) and category limits. */
function GradeForm({ current, categories, onSubmit }: { current: PerDiemGradeDto | null; categories: ExpenseCategoryDto[]; onSubmit: (body: object) => void }) {
  const { t } = useTranslation();
  const [basis, setBasis] = useState<PerDiemGradeDto["basis"]>(current?.basis ?? "FixedRate");
  const [components, setComponents] = useState<PerDiemComponentDto[]>(current?.components ?? []);
  const share = components.reduce((sum, x) => sum + (Number(x.sharePercent) || 0), 0);
  const setComponent = (i: number, patch: Partial<PerDiemComponentDto>) => setComponents((cs) => cs.map((x, j) => (j === i ? { ...x, ...patch } : x)));
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    onSubmit({
      code: f.get("code"), name: f.get("name"), dailyRate: basis === "FixedRate" ? Number(f.get("dailyRate")) : 0, bedLimitPerNight: money(f.get("bedLimitPerNight")),
      monthlyExpenseLimit: money(f.get("monthlyExpenseLimit")), isActive: current ? f.get("isActive") === "on" : true, basis,
      salaryPercent: basis === "SalaryPercent" ? Number(f.get("salaryPercent")) : null,
      components: components.filter((x) => x.name.trim()).map((x) => ({ ...x, sharePercent: Number(x.sharePercent) })),
      departureAfter: f.get("departureAfter") || null, returnBefore: f.get("returnBefore") || null,
      categoryLimits: categories.map((x) => ({ categoryId: x.id, monthlyLimit: money(f.get(`limit:${x.id}`)) })).filter((x) => x.monthlyLimit),
    });
  };
  return (
    <form id="grade" className="dialog-form" onSubmit={onSave}>
      <label>{t("grades.code")}<span className="required" aria-hidden>*</span><input name="code" defaultValue={current?.code} maxLength={20} required /></label>
      <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" defaultValue={current?.name} maxLength={140} required /></label>
      <label>{t("grades.basis")}
        <select value={basis} onChange={(e) => setBasis(e.target.value as PerDiemGradeDto["basis"])}>
          <option value="FixedRate">{t("grades.bases.FixedRate")}</option><option value="SalaryPercent">{t("grades.bases.SalaryPercent")}</option>
        </select>
      </label>
      {basis === "FixedRate"
        ? <label>{t("grades.dailyRate")}<span className="required" aria-hidden>*</span><input type="number" name="dailyRate" step="0.01" min="0.01" defaultValue={current?.dailyRate || ""} required /></label>
        : <label>{t("grades.salaryPercent")}<span className="required" aria-hidden>*</span><input type="number" name="salaryPercent" step="0.01" min="0.01" max="500" defaultValue={current?.salaryPercent ?? ""} required /></label>}
      {basis === "SalaryPercent" && <p className="muted small">{t("grades.salaryPercentHint")}</p>}
      <label>{t("grades.bedLimit")}<input type="number" name="bedLimitPerNight" step="0.01" min="0.01" defaultValue={current?.bedLimitPerNight ?? ""} placeholder={t("claims.noLimit")} /></label>
      <label>{t("grades.monthlyLimit")}<input type="number" name="monthlyExpenseLimit" step="0.01" min="0.01" defaultValue={current?.monthlyExpenseLimit ?? ""} placeholder={t("claims.noLimit")} /></label>
      <label>{t("grades.departureAfter")}<input type="time" name="departureAfter" defaultValue={current?.departureAfter?.slice(0, 5) ?? ""} /></label>
      <label>{t("grades.returnBefore")}<input type="time" name="returnBefore" defaultValue={current?.returnBefore?.slice(0, 5) ?? ""} /></label>
      <p className="muted small">{t("grades.tripRulesHint")}</p>
      <fieldset className="dialog-form">
        <legend>{t("grades.components")}</legend>
        {components.length > 0 && (
          <ChildTable label={t("grades.components")} rows={components}
            onRemove={(gone) => setComponents((cs) => withoutRows(cs, gone))}
            onMove={(from, to) => setComponents((cs) => movedRow(cs, from, to))}
            columns={[
              { key: "name", label: t("fields.name"), required: true, cell: (x, i) =>
                <input value={x.name} onChange={(e) => setComponent(i, { name: e.target.value })} maxLength={60} aria-label={t("fields.name")} required /> },
              { key: "share", label: t("grades.share"), num: true, required: true, cell: (x, i) =>
                <input className="num" type="number" min={0.01} max={100} step={0.01} value={x.sharePercent} aria-label={t("grades.share")}
                  onChange={(e) => setComponent(i, { sharePercent: e.target.value as unknown as number })} required /> },
              { key: "trip", label: t("grades.tripRule"), cell: (x, i) => (
                <select value={x.tripRule} onChange={(e) => setComponent(i, { tripRule: e.target.value as TripRule })} aria-label={t("grades.tripRule")}>
                  {TRIP_RULES.map((r) => <option key={r} value={r}>{t(`grades.tripRules.${r}`)}</option>)}</select>) },
            ]} />
        )}
        <div>
          <button type="button" className="secondary" onClick={() => setComponents((cs) => [...cs, { name: "", sharePercent: 0, tripRule: "None" }])}>{t("ui.add")}</button>
          {components.length === 0 && (
            <>{" "}<button type="button" className="secondary" onClick={() => setComponents([
              { name: t("grades.meals.breakfast"), sharePercent: 20, tripRule: "Breakfast" }, { name: t("grades.meals.lunch"), sharePercent: 35, tripRule: "None" },
              { name: t("grades.meals.dinner"), sharePercent: 35, tripRule: "Dinner" }, { name: t("grades.meals.incidentals"), sharePercent: 10, tripRule: "None" },
            ])}>{t("grades.mealsTemplate")}</button></>
          )}
        </div>
        {components.length > 0 && share !== 100 && <MessageStrip tone="critical">{t("grades.shareTotal", { total: share })}</MessageStrip>}
        <p className="muted small">{t("grades.componentsHint")}</p>
      </fieldset>
      {categories.length > 0 && (
        <fieldset className="dialog-form">
          <legend>{t("grades.categoryLimits")}</legend>
          {categories.map((x) => (
            <label key={x.id}>{x.name}<input type="number" name={`limit:${x.id}`} step="0.01" min="0.01" placeholder={t("claims.noLimit")}
              defaultValue={current?.categoryLimits.find((l) => l.categoryId === x.id)?.monthlyLimit ?? ""} /></label>
          ))}
        </fieldset>
      )}
      {current && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current.isActive} /> {t("grades.active")}</label>}
    </form>
  );
}

/** Per diem and expense claims: made for employees, approved or rejected, and paid from a cash or bank account (posted to the ledger). */
export function Claims() {
  const { t, i18n } = useTranslation();
  const { me, company, modules } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const grades = useEmployeeGrades();
  const gradeList = useGrades();
  const categories = useCategories();
  const bankAccounts = useBankAccounts();
  const [withSalary, setWithSalary] = useState(false);
  const [categoryId, setCategoryId] = useState("");
  const payroll = modules.some((m) => m.id === "payroll");
  const [state, setState] = useState("open");
  const [employeeId, setEmployeeId] = useState("");
  const [creating, setCreating] = useState<"PerDiem" | "Expense" | null>(null);
  // Claiming anew, editing a draft claim (same number), or claiming a cancelled one again (a new number that shows what it replaces).
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; c: PerDiemClaimDto } | null>(null);
  const was = basis?.c;
  const [newEmployee, setNewEmployee] = useState("");
  const [openId, setOpenId] = useState<string | null>(null);
  const [step, setStep] = useState<"reject" | "pay" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const claims = useQuery({ queryKey: ["claims", company?.id], queryFn: () => api<PerDiemClaimDto[]>(`/api/hr/claims?companyId=${company!.id}`), enabled: !!company });
  const open = useQuery({ queryKey: ["claim", openId], queryFn: () => api<PerDiemClaimDto>(`/api/hr/claims/${openId}`), enabled: !!openId });
  const advances = useAdvances();
  const [advanceId, setAdvanceId] = useState("");
  const refresh = (c: PerDiemClaimDto, message: string) => {
    queryClient.setQueryData(["claim", c.id], c);
    void queryClient.invalidateQueries({ queryKey: ["claims"] });
    void queryClient.invalidateQueries({ queryKey: ["advances"] });
    setNotice(message);
    setStep(null);
  };
  const create = useMutation({ mutationFn: (body: object) => (basis?.mode === "edit" ? put<PerDiemClaimDto>(`/api/hr/claims/${basis.c.id}`, body)
    : post<PerDiemClaimDto>("/api/hr/claims", basis?.mode === "amend" ? { ...body, amendedFromId: basis.c.id } : body)),
    onSuccess: (c) => { setCreating(null); refresh(c, t("claims.created", { number: c.number, total: formatMoney(c.total) })); setOpenId(c.id); } });
  const act = useMutation({ mutationFn: ({ id, action, body }: { id: string; action: string; body?: object }) => post<PerDiemClaimDto>(`/api/hr/claims/${id}/${action}`, body),
    onSuccess: (c) => refresh(c, `${c.number}: ${t(`claims.states.${c.state}`)}`) });
  const rows = useMemo(() => (claims.data ?? []).filter((c) => (!employeeId || c.employeeId === employeeId)
    && (state === "all" || (state === "open" && ["Draft", "Pending", "Approved"].includes(c.state)) || c.state === state)), [claims.data, employeeId, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const gradeOf = (id: string) => grades.data?.find((g) => g.employeeId === id)?.gradeCode;
  const newGrade = gradeList.data?.find((g) => g.id === grades.data?.find((x) => x.employeeId === newEmployee)?.gradeId);
  const category = categories.data?.find((x) => x.id === categoryId);
  const c = open.data;

  const startForm = (kind: "PerDiem" | "Expense", from?: { mode: "edit" | "amend"; c: PerDiemClaimDto }) => {
    create.reset();
    setBasis(from ?? null);
    setNewEmployee(from?.c.employeeId ?? "");
    setCategoryId(from?.c.categoryId ?? "");
    setOpenId(null);
    setCreating(kind);
  };
  const freeOf = (name: string) => was?.lines?.find((l) => l.name === name)?.providedFree ?? 0;
  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    const providedFree = Object.fromEntries((newGrade?.components ?? []).map((x) => [x.name, Number(f.get(`free:${x.name}`) || 0)]).filter(([, n]) => Number(n) > 0));
    create.mutate({
      employeeId: newEmployee, kind: creating, date: f.get("date") || null, purpose: f.get("purpose"), destination: f.get("destination") || null,
      fromDate: f.get("fromDate") || null, toDate: f.get("toDate") || null, hotelReceipts: money(f.get("hotelReceipts")) ?? 0,
      amount: money(f.get("amount")) ?? 0, accountCode: f.get("accountCode") || null,
      departureTime: f.get("departureTime") || null, returnTime: f.get("returnTime") || null, providedFree, categoryId: categoryId || null,
    });
  };
  const onStep = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    if (!c) return;
    act.mutate(step === "reject"
      ? { id: c.id, action: "reject", body: { reason: f.get("reason") } }
      : withSalary
        ? { id: c.id, action: "pay", body: { date: f.get("date"), withSalary: true } }
        : { id: c.id, action: "pay", body: { date: f.get("date"), fromAccountCode: f.get("fromAccountCode") || null, reference: f.get("reference") || null, advanceId: advanceId || null } });
  };

  return (
    <>
      <ListReport
        title={t("nav.claims")}
        filters={
          <FilterBar>
            <FilterField label={t("fields.employee")}>
              <SearchSelect value={employeeId} onChange={(e) => setEmployeeId(e.target.value)}>
                <option value="">{t("ui.all")}</option>
                {employees.data?.map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}
              </SearchSelect>
            </FilterField>
            <FilterField label={t("fields.status")}>
              <select value={state} onChange={(e) => setState(e.target.value)}>
                <option value="open">{t("claims.open")}</option><option value="all">{t("ui.all")}</option>
                {(Object.keys(TONE) as PerDiemClaimDto["state"][]).map((s) => <option key={s} value={s}>{t(`claims.states.${s}`)}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
        tableTitle={t("nav.claims")}
        count={rows.length}
        toolbar={can(me, "hr.claims.create") && <>
          <button onClick={() => startForm("PerDiem")}>{t("claims.newPerDiem")}</button>
          <button className="secondary" onClick={() => startForm("Expense")}>{t("claims.newExpense")}</button>
        </>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("fields.type")}</th><th>{t("attendance.date")}</th><th>{t("claims.purpose")}</th>
              <th className="num">{t("claims.total")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} className="navigable" tabIndex={0} onClick={() => { setStep(null); setOpenId(r.id); }}
                onKeyDown={(e) => { if (e.key === "Enter") setOpenId(r.id); }}>
                <td data-label={t("fields.number")} className="mono">{r.number}<AmendmentTag doc={r} /></td>
                <td data-label={t("fields.employee")}>{r.employeeName}<div className="muted small">{r.gradeCode}</div></td>
                <td data-label={t("fields.type")}>{t(`claims.kind.${r.kind}`)}</td>
                <td data-label={t("attendance.date")}>{r.kind === "PerDiem" && r.fromDate ? `${date(r.fromDate)} – ${date(r.toDate!)}` : date(r.date)}</td>
                <td data-label={t("claims.purpose")}>{r.purpose}{r.destination && <div className="muted small">{r.destination}</div>}</td>
                <td data-label={t("claims.total")} className="num strong">{formatMoney(r.total)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={TONE[r.state]}>{t(`claims.states.${r.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{claims.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={!!creating} title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t(creating === "Expense" ? "claims.newExpense" : "claims.newPerDiem")} onClose={() => setCreating(null)}
        footer={<><button type="submit" form="claim-new" disabled={create.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setCreating(null)}>{t("common.cancel")}</button></>}>
        <form id="claim-new" className="dialog-form" onSubmit={onCreate} key={`${creating ?? ""}-${was?.id ?? "new"}`}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <SearchSelect value={newEmployee} onChange={(e) => setNewEmployee(e.target.value)} required>
              <option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active" || x.id === was?.employeeId).map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}{gradeOf(x.id) ? ` · ${gradeOf(x.id)}` : ""}</option>)}
            </SearchSelect>
          </label>
          {newEmployee && !gradeOf(newEmployee) && <MessageStrip tone="critical">{t("claims.noGrade")}</MessageStrip>}
          <label>{t("claims.purpose")}<span className="required" aria-hidden>*</span><input name="purpose" maxLength={300} required defaultValue={was?.purpose ?? ""} /></label>
          {creating === "PerDiem" ? <>
            <label>{t("claims.destination")}<input name="destination" maxLength={140} defaultValue={was?.destination ?? ""} /></label>
            <label>{t("claims.from")}<span className="required" aria-hidden>*</span><DateField name="fromDate" required defaultValue={was?.fromDate} /></label>
            <label>{t("claims.to")}<span className="required" aria-hidden>*</span><DateField name="toDate" required defaultValue={was?.toDate} /></label>
            <label>{t("claims.departure")}<input type="time" name="departureTime" defaultValue={was?.departureTime?.slice(0, 5) ?? ""} /></label>
            <label>{t("claims.return")}<input type="time" name="returnTime" defaultValue={was?.returnTime?.slice(0, 5) ?? ""} /></label>
            <label>{t("claims.hotelReceipts")}<input type="number" name="hotelReceipts" step="0.01" min="0" defaultValue={was?.hotelReceipts ?? "0"} /></label>
            <label>{t("attendance.date")}<DateField name="date" defaultValue={was?.date ?? todayIso()} /></label>
            {newGrade && newGrade.components.length > 0 && (
              <fieldset className="dialog-form">
                <legend>{t("claims.providedFree")}</legend>
                {newGrade.components.map((x) => (
                  <label key={x.name}>{x.name} ({x.sharePercent}%)<input type="number" name={`free:${x.name}`} min={0} step={1} defaultValue={freeOf(x.name)} /></label>
                ))}
              </fieldset>
            )}
            {newGrade && <p className="muted small">{gradeRule(t, newGrade)}</p>}
            <p className="muted small">{t("claims.perDiemHint")}</p>
          </> : <>
            <label>{t("claims.spentOn")}<span className="required" aria-hidden>*</span><DateField name="date" defaultValue={was?.date ?? todayIso()} required /></label>
            <label>{t("cash.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" step="0.01" min="0.01" required defaultValue={was?.expenseAmount ?? ""} /></label>
            {(categories.data?.some((x) => x.isActive) ?? false) && (
              <label>{t("claims.category")}
                <select value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
                  <option value="">—</option>
                  {categories.data!.filter((x) => x.isActive).map((x) => <option key={x.id} value={x.id}>{x.name} · {x.accountCode}</option>)}
                </select>
              </label>
            )}
            <label>{t("claims.account")}<input name="accountCode" placeholder={category?.accountCode ?? "6900"} maxLength={20} defaultValue={was && !was.categoryId ? was.accountCode : ""} /></label>
            <p className="muted small">{t("claims.expenseHint")}</p>
          </>}
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog steps={c ? documentSteps(t, c.status) : undefined} open={!!openId && !!c} title={c ? `${c.number} · ${t(`claims.kind.${c.kind}`)}` : ""} onClose={() => { setOpenId(null); setStep(null); }}
        footer={c && <>
          <LifecycleActions doc={c} canWrite={can(me, "hr.claims.create")} open={(mode) => startForm(c.kind, { mode, c })} deletePath={`/api/hr/claims/${c.id}`}
            onDeleted={() => { setOpenId(null); void queryClient.invalidateQueries({ queryKey: ["claims"] }); }} />
          {c.state === "Draft" && can(me, "hr.claims.create") && <button onClick={() => act.mutate({ id: c.id, action: "submit" })} disabled={act.isPending}>{t("claims.submit")}</button>}
          {c.state === "Pending" && can(me, "hr.claims.approve") && <>
            <button onClick={() => act.mutate({ id: c.id, action: "approve" })} disabled={act.isPending}>{t("claims.approve")}</button>
            <button className="secondary" onClick={() => setStep("reject")}>{t("claims.reject")}</button></>}
          {c.state === "Approved" && can(me, "hr.claims.pay") && <button onClick={() => {
            setAdvanceId(advances.data?.find((a) => a.employeeId === c.employeeId && a.outstanding > 0)?.id ?? ""); setWithSalary(false); setStep("pay");
          }}>{t("claims.pay")}</button>}
          <More>{c.status === "Submitted" && !c.paidWithSalary && can(me, "hr.claims.cancel") && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate({ id: c.id, action: "cancel" })} disabled={act.isPending}>
            {t(c.state === "Paid" ? "claims.cancelPaid" : "cancelDoc.claim")}</button>}</More>
          {c?.id && <Link to="/print/claim/$id" params={{ id: c.id }} className="button secondary">{t("print.print")}</Link>}
        </>}>
        {c && <>
          <AmendmentNotes doc={c} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <Fields items={[
            { label: t("fields.employee"), value: `${c.employeeName} · ${c.gradeCode}` },
            { label: t("fields.status"), value: <ObjectStatus tone={TONE[c.state]}>{t(`claims.states.${c.state}`)}</ObjectStatus> },
            { label: t("claims.purpose"), value: c.purpose },
            { label: t("claims.destination"), value: c.destination, hidden: !c.destination },
            { label: t("claims.trip"), value: c.fromDate && `${date(c.fromDate)} – ${date(c.toDate!)} · ${t("claims.daysNights", { days: c.days, nights: c.nights })}`, hidden: c.kind !== "PerDiem" },
            { label: t("claims.perDiem"), value: c.lines?.length ? formatMoney(c.perDiemAmount) : `${c.days} × ${formatMoney(c.dailyRate)} = ${formatMoney(c.perDiemAmount)}`,
              hidden: c.kind !== "PerDiem" },
            { label: t("claims.dailyFromSalary"), value: t("claims.salaryRate", { percent: c.salaryPercent, salary: formatMoney(c.salaryBase ?? 0), daily: formatMoney(c.dailyRate) }),
              hidden: c.kind !== "PerDiem" || c.basis !== "SalaryPercent" },
            { label: t("claims.times"), value: `${c.departureTime?.slice(0, 5) ?? "—"} → ${c.returnTime?.slice(0, 5) ?? "—"}`,
              hidden: c.kind !== "PerDiem" || (!c.departureTime && !c.returnTime) },
            { label: t("claims.hotel"), value: `${formatMoney(c.hotelReceipts)} → ${formatMoney(c.hotelRefund)}${c.bedLimitPerNight ? ` (${t("claims.bedLimit", { limit: formatMoney(c.bedLimitPerNight), nights: c.nights })})` : ""}`,
              hidden: c.kind !== "PerDiem" || c.hotelReceipts === 0 },
            { label: t("claims.spentOn"), value: date(c.date), hidden: c.kind !== "Expense" },
            { label: t("claims.monthlyLimit"), value: c.monthlyLimit != null ? t("claims.limitUse", { limit: formatMoney(c.monthlyLimit), used: formatMoney(c.usedThisMonth ?? 0) }) : t("claims.noLimit"),
              hidden: c.kind !== "Expense" },
            { label: t("claims.category"), value: c.categoryName && (c.categoryLimit != null
              ? `${c.categoryName} · ${t("claims.limitUse", { limit: formatMoney(c.categoryLimit), used: formatMoney(c.usedInCategory ?? 0) })}` : c.categoryName),
              hidden: !c.categoryName },
            { label: t("claims.account"), value: <span className="mono">{c.accountCode}</span> },
            { label: t("claims.total"), value: <strong>{formatMoney(c.total)}</strong> },
            { label: t("claims.approvedBy"), value: c.approvedBy && `${c.approvedBy}${c.approvedAt ? ` · ${new Date(c.approvedAt).toLocaleString(am ? "am-ET" : "en-GB")}` : ""}`, hidden: !c.approvedBy },
            { label: t("claims.rejectReason"), value: c.rejectReason, hidden: !c.rejectReason },
            { label: t("claims.paid"), value: c.paidOn && `${date(c.paidOn)}${c.paidWithSalary ? ` · ${t("claims.withSalary")}` : ""}${c.paidFromAccountCode ? ` · ${c.paidFromAccountCode}` : ""}${c.paymentReference ? ` · ${c.paymentReference}` : ""}`, hidden: !c.paidOn },
            { label: t("advances.fromAdvance"), value: c.advanceNumber && `${c.advanceNumber} · ${formatMoney(c.fromAdvance ?? 0)}`, hidden: !c.advanceNumber },
          ]} />
          {c.kind === "PerDiem" && !!c.lines?.length && (
            <table className="table">
              <thead><tr><th>{t("claims.component")}</th><th className="num">{t("claims.rate")}</th><th className="num">{t("claims.days")}</th>
                <th className="num">{t("claims.free")}</th><th className="num">{t("claims.ruleOff")}</th><th className="num">{t("claims.total")}</th></tr></thead>
              <tbody>{c.lines.map((l) => (
                <tr key={l.name}><td>{l.name} <span className="muted small">{l.sharePercent}%</span></td><td className="num">{formatMoney(l.rate)}</td><td className="num">{l.days}</td>
                  <td className="num">{l.providedFree || ""}</td><td className="num">{l.tripRuleOff || ""}</td><td className="num">{formatMoney(l.amount)}</td></tr>
              ))}</tbody>
            </table>
          )}
          {step && (
            <form id="claim-step" className="dialog-form" onSubmit={onStep}>
              {step === "reject"
                ? <label>{t("claims.rejectReason")}<span className="required" aria-hidden>*</span><input name="reason" maxLength={300} required autoFocus /></label>
                : <>
                  {payroll && <label className="check"><input type="checkbox" checked={withSalary} onChange={(e) => setWithSalary(e.target.checked)} /> {t("claims.payWithSalary")}</label>}
                  <label>{t(withSalary ? "claims.payrollMonth" : "attendance.date")}<DateField name="date" defaultValue={todayIso()} min={c.date} required /></label>
                  {withSalary && <p className="muted small">{t("claims.withSalaryHint")}</p>}
                  {!withSalary && <>
                  {advances.data?.some((a) => a.employeeId === c.employeeId && a.outstanding > 0) && (
                    <label>{t("advances.payOutOf")}
                      <select value={advanceId} onChange={(e) => setAdvanceId(e.target.value)}>
                        <option value="">{t("advances.none")}</option>
                        {advances.data.filter((a) => a.employeeId === c.employeeId && a.outstanding > 0).map((a) =>
                          <option key={a.id} value={a.id}>{a.number} · {t("advances.outstanding")} {formatMoney(a.outstanding)}</option>)}
                      </select>
                    </label>
                  )}
                  <label>{t(advanceId ? "advances.restFrom" : "claims.paidFrom")}
                    <select name="fromAccountCode" defaultValue={bankAccounts.data?.[0]?.ledgerAccountCode ?? "1110"}><PayAccountOptions /></select>
                  </label>
                  <label>{t("inv.reference")}<input name="reference" maxLength={60} placeholder="CHQ / TRF" /></label>
                  </>}
                </>}
              <div><button type="submit" disabled={act.isPending}>{t(step === "reject" ? "claims.reject" : "claims.pay")}</button>{" "}
                <button type="button" className="secondary" onClick={() => setStep(null)}>{t("common.cancel")}</button></div>
            </form>
          )}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>
    </>
  );
}

/** Per diem grades (daily rate or share of salary, components, trip rules, limits), expense categories, and which grade each employee is on. */
export function PerDiemGrades() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const grades = useGrades();
  const assigned = useEmployeeGrades();
  const employees = useEmployees();
  const categories = useCategories();
  const [editing, setEditing] = useState<PerDiemGradeDto | "new" | null>(null);
  const [editingCategory, setEditingCategory] = useState<ExpenseCategoryDto | "new" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const may = rightsOn(me, "hr.grades");
  const save = useMutation({
    mutationFn: (body: object) => editing === "new"
      ? post<PerDiemGradeDto>("/api/hr/per-diem-grades", { companyId: company!.id, grade: body })
      : put<PerDiemGradeDto>(`/api/hr/per-diem-grades/${(editing as PerDiemGradeDto).id}`, body),
    onSuccess: (g) => { setEditing(null); setNotice(t("ui.saved")); void queryClient.invalidateQueries({ queryKey: ["per-diem-grades"] }); void g; },
  });
  const saveCategory = useMutation({
    mutationFn: (body: { name: string; accountCode: string; isActive: boolean }) => editingCategory === "new"
      ? post<ExpenseCategoryDto>("/api/hr/expense-categories", { companyId: company!.id, ...body })
      : put<ExpenseCategoryDto>(`/api/hr/expense-categories/${(editingCategory as ExpenseCategoryDto).id}`, body),
    onSuccess: () => { setEditingCategory(null); setNotice(t("ui.saved")); void queryClient.invalidateQueries({ queryKey: ["expense-categories"] }); },
  });
  const assign = useMutation({
    mutationFn: ({ employeeId, gradeId }: { employeeId: string; gradeId: string }) => put<EmployeeGradeDto>(`/api/hr/employees/${employeeId}/per-diem-grade`, { gradeId }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["employee-grades"] }),
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const current = editing && editing !== "new" ? editing : null;
  const currentCategory = editingCategory && editingCategory !== "new" ? editingCategory : null;
  const onSaveCategory = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    saveCategory.mutate({ name: String(f.get("name")), accountCode: String(f.get("accountCode")), isActive: currentCategory ? f.get("isActive") === "on" : true });
  };
  const active = grades.data?.filter((g) => g.isActive) ?? [];

  return (
    <>
      <ListReport
        title={t("nav.perDiemGrades")}
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {assign.isError && <MessageStrip tone="negative">{assign.error.message}</MessageStrip>}
          <MessageStrip tone="information">{t("grades.hint")}</MessageStrip>
        </>}
        tableTitle={t("nav.perDiemGrades")}
        count={grades.data?.length ?? 0}
        toolbar={may.create && <button onClick={() => setEditing("new")}>{t("grades.new")}</button>}
      >
        {grades.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("grades.code")}</th><th>{t("fields.name")}</th><th className="num">{t("grades.dailyRate")}</th><th className="num">{t("grades.bedLimit")}</th>
              <th className="num">{t("grades.monthlyLimit")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{grades.data.map((g) => (
              <tr key={g.id} className={may.edit ? "navigable" : ""} onClick={() => may.edit && setEditing(g)}>
                <td data-label={t("grades.code")} className="mono">{g.code}</td><td data-label={t("fields.name")}>{g.name}</td>
                <td data-label={t("grades.dailyRate")} className="num">{g.basis === "SalaryPercent" ? t("grades.percentOfSalary", { percent: g.salaryPercent }) : formatMoney(g.dailyRate)}
                  {g.components.length > 0 && <div className="muted small">{g.components.map((x) => `${x.name} ${x.sharePercent}%`).join(" · ")}</div>}</td>
                <td data-label={t("grades.bedLimit")} className="num">{g.bedLimitPerNight != null ? formatMoney(g.bedLimitPerNight) : t("claims.noLimit")}</td>
                <td data-label={t("grades.monthlyLimit")} className="num">{g.monthlyExpenseLimit != null ? formatMoney(g.monthlyExpenseLimit) : t("claims.noLimit")}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={g.isActive ? "positive" : "neutral"}>{t(g.isActive ? "grades.active" : "grades.inactive")}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{grades.isPending ? t("common.loading") : t("common.empty")}</div>}

        <h2>{t("grades.categories")}</h2>
        {may.create && <p><button className="secondary" onClick={() => setEditingCategory("new")}>{t("grades.newCategory")}</button></p>}
        {categories.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.name")}</th><th>{t("claims.account")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{categories.data.map((x) => (
              <tr key={x.id} className={may.edit ? "navigable" : ""} onClick={() => may.edit && setEditingCategory(x)}>
                <td data-label={t("fields.name")}>{x.name}</td><td data-label={t("claims.account")} className="mono">{x.accountCode}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={x.isActive ? "positive" : "neutral"}>{t(x.isActive ? "grades.active" : "grades.inactive")}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <p className="muted small">{t("grades.categoriesHint")}</p>}

        <h2>{t("grades.employees")}</h2>
        {employees.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("grades.grade")}</th></tr></thead>
            <tbody>{employees.data.filter((x) => x.status === "Active").map((x) => {
              const mine = assigned.data?.find((a) => a.employeeId === x.id);
              return (
                <tr key={x.id}>
                  <td data-label={t("fields.number")} className="mono">{x.number}</td><td data-label={t("fields.employee")}>{x.fullName}</td>
                  <td data-label={t("grades.grade")}>{may.edit
                    ? <select aria-label={`${t("grades.grade")} · ${x.fullName}`} value={mine?.gradeId ?? ""} disabled={assign.isPending}
                        onChange={(e) => e.target.value && assign.mutate({ employeeId: x.id, gradeId: e.target.value })}>
                        <option value="">—</option>{active.map((g) => <option key={g.id} value={g.id}>{g.code} · {g.name}</option>)}
                      </select>
                    : mine?.gradeCode ?? "—"}</td>
                </tr>
              );
            })}</tbody>
          </table>
        ) : null}
      </ListReport>

      <Dialog open={!!editing} title={current ? `${current.code} · ${current.name}` : t("grades.new")} onClose={() => setEditing(null)}
        footer={<><button type="submit" form="grade" disabled={save.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</button></>}>
        {editing && <GradeForm key={current?.id ?? "new"} current={current} categories={categories.data?.filter((x) => x.isActive) ?? []} onSubmit={(body) => save.mutate(body)} />}
        {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
      </Dialog>

      <Dialog open={!!editingCategory} title={currentCategory ? currentCategory.name : t("grades.newCategory")} onClose={() => setEditingCategory(null)}
        footer={<><button type="submit" form="expense-category" disabled={saveCategory.isPending}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setEditingCategory(null)}>{t("common.cancel")}</button></>}>
        <form id="expense-category" className="dialog-form" onSubmit={onSaveCategory} key={currentCategory?.id ?? "new"}>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" defaultValue={currentCategory?.name} maxLength={80} required placeholder={t("grades.categoryExample")} /></label>
          <label>{t("claims.account")}<span className="required" aria-hidden>*</span><input name="accountCode" defaultValue={currentCategory?.accountCode ?? "6900"} maxLength={20} required /></label>
          {currentCategory && <label className="check"><input type="checkbox" name="isActive" defaultChecked={currentCategory.isActive} /> {t("grades.active")}</label>}
          {saveCategory.isError && <MessageStrip tone="negative">{saveCategory.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </>
  );
}

const ADVANCE_TONE: Record<EmployeeAdvanceDto["state"], Tone> = {
  Draft: "critical", Pending: "information", Approved: "information", Rejected: "negative", Outstanding: "critical", Settled: "positive", Cancelled: "neutral",
};

/** Employee advances: given before a trip or a purchase, then accounted for by the claim, cash returned, or deduction from salary. */
export function Advances() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const advances = useAdvances();
  const [state, setState] = useState("open");
  const [creating, setCreating] = useState(false);
  // Requesting anew, editing a draft request (same number), or requesting a cancelled one again (a new number that shows what it replaces).
  const [basis, setBasis] = useState<{ mode: "edit" | "amend"; a: EmployeeAdvanceDto } | null>(null);
  const was = basis?.a;
  const [openId, setOpenId] = useState<string | null>(null);
  const [step, setStep] = useState<"reject" | "pay" | "return" | "salary" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const open = advances.data?.find((a) => a.id === openId);
  const done = (a: EmployeeAdvanceDto) => {
    void queryClient.invalidateQueries({ queryKey: ["advances"] });
    setNotice(`${a.number}: ${t(`advances.states.${a.state}`)}`);
    setStep(null);
  };
  const create = useMutation({ mutationFn: (body: object) => (basis?.mode === "edit" ? put<EmployeeAdvanceDto>(`/api/hr/advances/${basis.a.id}`, body)
    : post<EmployeeAdvanceDto>("/api/hr/advances", basis?.mode === "amend" ? { ...body, amendedFromId: basis.a.id } : body)),
    onSuccess: (a) => { setCreating(false); done(a); setOpenId(a.id); } });
  const act = useMutation({ mutationFn: ({ action, body }: { action: string; body?: object }) => post<EmployeeAdvanceDto>(`/api/hr/advances/${openId}/${action}`, body), onSuccess: done });
  const rows = useMemo(() => (advances.data ?? []).filter((a) => state === "all" || (state === "open" && !["Settled", "Cancelled", "Rejected"].includes(a.state))
    || (state === "overdue" && a.overdue) || a.state === state).sort((a, b) => Number(b.overdue) - Number(a.overdue)), [advances.data, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const outstanding = (advances.data ?? []).reduce((s, a) => s + a.outstanding, 0);
  const overdue = (advances.data ?? []).filter((a) => a.overdue).length;

  const startForm = (from?: { mode: "edit" | "amend"; a: EmployeeAdvanceDto }) => { create.reset(); setBasis(from ?? null); setOpenId(null); setCreating(true); };
  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({ employeeId: f.get("employeeId"), date: f.get("date") || null, purpose: f.get("purpose"), amount: Number(f.get("amount")), settleBy: f.get("settleBy") });
  };
  const onStep = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    if (step === "reject") act.mutate({ action: "reject", body: { reason: f.get("reason") } });
    if (step === "pay") act.mutate({ action: "pay", body: { date: f.get("date"), fromAccountCode: f.get("account"), reference: f.get("reference") || null } });
    if (step === "return") act.mutate({ action: "return", body: { date: f.get("date"), amount: Number(f.get("amount")), toAccountCode: f.get("account"), reference: f.get("reference") || null } });
    if (step === "salary") act.mutate({ action: "recover-from-salary", body: { date: f.get("date"), instalment: Number(f.get("instalment")), startMonth: f.get("startMonth") } });
  };

  return (
    <>
      <ListReport
        title={t("nav.advances")}
        filters={
          <FilterBar>
            <FilterField label={t("fields.status")}>
              <select value={state} onChange={(e) => setState(e.target.value)}>
                <option value="open">{t("claims.open")}</option><option value="overdue">{t("advances.overdue")}</option><option value="all">{t("ui.all")}</option>
                {(Object.keys(ADVANCE_TONE) as EmployeeAdvanceDto["state"][]).map((s) => <option key={s} value={s}>{t(`advances.states.${s}`)}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        messages={<>
          {notice && <MessageStrip tone="positive" onClose={() => setNotice(null)}>{notice}</MessageStrip>}
          {outstanding > 0 && <MessageStrip tone={overdue ? "negative" : "information"}>{t("advances.summary", { amount: formatMoney(outstanding), count: overdue })}</MessageStrip>}
        </>}
        tableTitle={t("nav.advances")}
        count={rows.length}
        toolbar={can(me, "hr.claims.create") && <button onClick={() => startForm()}>{t("advances.new")}</button>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("claims.purpose")}</th><th>{t("advances.settleBy")}</th>
              <th className="num">{t("cash.amount")}</th><th className="num">{t("advances.outstanding")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((a) => (
              <tr key={a.id} className="navigable" tabIndex={0} onClick={() => { setStep(null); setOpenId(a.id); }} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(a.id); }}>
                <td data-label={t("fields.number")} className="mono">{a.number}<AmendmentTag doc={a} /></td>
                <td data-label={t("fields.employee")}>{a.employeeName}</td>
                <td data-label={t("claims.purpose")}>{a.purpose}</td>
                <td data-label={t("advances.settleBy")} className={a.overdue ? "neg" : ""}>{date(a.settleBy)}</td>
                <td data-label={t("cash.amount")} className="num">{formatMoney(a.amount)}</td>
                <td data-label={t("advances.outstanding")} className="num strong">{formatMoney(a.outstanding)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={a.overdue ? "negative" : ADVANCE_TONE[a.state]}>{a.overdue ? t("advances.overdue") : t(`advances.states.${a.state}`)}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{advances.isPending ? t("common.loading") : t("common.empty")}</div>}
      </ListReport>

      <Dialog open={creating} title={was && basis ? t(`lifecycle.${basis.mode}Title`, { number: was.number ?? "" }) : t("advances.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="advance-new" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="advance-new" className="dialog-form" onSubmit={onCreate} key={was ? `${basis?.mode}-${was.id}` : "new"}>
          {was && basis && <FormModeNote mode={basis.mode} number={was.number} />}
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <SearchSelect name="employeeId" required defaultValue={was?.employeeId ?? ""}><option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active" || x.id === was?.employeeId).map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</SearchSelect>
          </label>
          <label>{t("claims.purpose")}<span className="required" aria-hidden>*</span><input name="purpose" maxLength={300} required defaultValue={was?.purpose ?? ""} /></label>
          <label>{t("cash.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" step="0.01" min="0.01" required defaultValue={was?.amount ?? ""} /></label>
          <label>{t("attendance.date")}<DateField name="date" defaultValue={was?.date ?? todayIso()} /></label>
          <label>{t("advances.settleBy")}<span className="required" aria-hidden>*</span><DateField name="settleBy" required defaultValue={was?.settleBy} /></label>
          <p className="muted small">{t("advances.hint")}</p>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!open} title={open ? `${open.number} · ${open.employeeName}` : ""} onClose={() => { setOpenId(null); setStep(null); }}
        footer={open && <>
          <LifecycleActions doc={open} canWrite={can(me, "hr.claims.create")} open={(mode) => startForm({ mode, a: open })} deletePath={`/api/hr/advances/${open.id}`}
            onDeleted={() => { setOpenId(null); void queryClient.invalidateQueries({ queryKey: ["advances"] }); }} />
          {open.state === "Draft" && can(me, "hr.claims.create") && <button onClick={() => act.mutate({ action: "submit" })} disabled={act.isPending}>{t("claims.submit")}</button>}
          {open.state === "Pending" && can(me, "hr.claims.approve") && <>
            <button onClick={() => act.mutate({ action: "approve" })} disabled={act.isPending}>{t("claims.approve")}</button>
            <button className="secondary" onClick={() => setStep("reject")}>{t("claims.reject")}</button></>}
          {open.state === "Approved" && can(me, "hr.claims.pay") && <button onClick={() => setStep("pay")}>{t("claims.pay")}</button>}
          {open.state === "Outstanding" && can(me, "hr.claims.pay") && <button className="secondary" onClick={() => setStep("return")}>{t("advances.return")}</button>}
          {open.state === "Outstanding" && can(me, "hr.claims.approve") && <button className="secondary" onClick={() => setStep("salary")}>{t("advances.fromSalary")}</button>}
          <More>{open.status === "Submitted" && open.settlements.length === 0 && can(me, "hr.claims.cancel") &&
            <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate({ action: "cancel" })} disabled={act.isPending}>{t("cancelDoc.advance")}</button>}</More>
          {open?.id && <Link to="/print/advance/$id" params={{ id: open.id }} className="button secondary">{t("print.print")}</Link>}
        </>}>
        {open && <>
          <AmendmentNotes doc={open} link={(to, number) => <button type="button" className="link-button" onClick={() => setOpenId(to)}>{number}</button>} />
          <Fields items={[
            { label: t("fields.status"), value: <ObjectStatus tone={open.overdue ? "negative" : ADVANCE_TONE[open.state]}>{open.overdue ? t("advances.overdue") : t(`advances.states.${open.state}`)}</ObjectStatus> },
            { label: t("claims.purpose"), value: open.purpose },
            { label: t("cash.amount"), value: formatMoney(open.amount) },
            { label: t("advances.settleBy"), value: date(open.settleBy) },
            { label: t("claims.approvedBy"), value: open.approvedBy, hidden: !open.approvedBy },
            { label: t("claims.rejectReason"), value: open.rejectReason, hidden: !open.rejectReason },
            { label: t("claims.paid"), value: open.paidOn && `${date(open.paidOn)} · ${open.paidFromAccountCode}${open.paymentReference ? ` · ${open.paymentReference}` : ""}`, hidden: !open.paidOn },
            { label: t("advances.outstanding"), value: <strong>{formatMoney(open.outstanding)}</strong>, hidden: !open.paidOn },
          ]} />
          {open.settlements.length > 0 && (
            <table className="table">
              <thead><tr><th>{t("attendance.date")}</th><th>{t("advances.accountedFor")}</th><th>{t("inv.reference")}</th><th className="num">{t("cash.amount")}</th></tr></thead>
              <tbody>{open.settlements.map((s) => (
                <tr key={s.id}><td>{date(s.date)}</td><td>{t(`advances.kinds.${s.kind}`)}</td><td className="mono">{s.reference}</td><td className="num">{formatMoney(s.amount)}</td></tr>
              ))}</tbody>
            </table>
          )}
          {step && (
            <form className="dialog-form" onSubmit={onStep}>
              {step === "reject" && <label>{t("claims.rejectReason")}<span className="required" aria-hidden>*</span><input name="reason" maxLength={300} required autoFocus /></label>}
              {(step === "pay" || step === "return" || step === "salary") && <label>{t("attendance.date")}<DateField name="date" defaultValue={todayIso()} required /></label>}
              {step === "return" && <label>{t("cash.amount")}<input type="number" name="amount" step="0.01" min="0.01" max={open.outstanding} defaultValue={open.outstanding} required /></label>}
              {(step === "pay" || step === "return") && <>
                <label>{t(step === "pay" ? "claims.paidFrom" : "advances.returnedTo")}<select name="account" defaultValue="1110"><PayAccountOptions /></select></label>
                <label>{t("inv.reference")}<input name="reference" maxLength={60} /></label>
              </>}
              {step === "salary" && <>
                <p className="muted small">{t("advances.salaryHint", { amount: formatMoney(open.outstanding) })}</p>
                <label>{t("advances.instalment")}<input type="number" name="instalment" step="0.01" min="0.01" max={open.outstanding} defaultValue={open.outstanding} required /></label>
                <label>{t("advances.startMonth")}<DateField name="startMonth" defaultValue={todayIso()} required /></label>
              </>}
              <div><button type="submit" disabled={act.isPending}>{t("common.save")}</button>{" "}
                <button type="button" className="secondary" onClick={() => setStep(null)}>{t("common.cancel")}</button></div>
            </form>
          )}
          {act.isError && <MessageStrip tone="negative">{act.error.message}</MessageStrip>}
        </>}
      </Dialog>
    </>
  );
}
