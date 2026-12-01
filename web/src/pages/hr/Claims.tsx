import { Link } from "@tanstack/react-router";
import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { useEmployees } from "../../lib/hooks";
import { useBankAccounts } from "../../lib/queries";
import { can, type EmployeeAdvanceDto, type EmployeeGradeDto, type PerDiemClaimDto, type PerDiemGradeDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";

const TONE: Record<PerDiemClaimDto["state"], Tone> = { Draft: "critical", Pending: "information", Approved: "positive", Rejected: "negative", Paid: "positive", Cancelled: "neutral" };

function useGrades() {
  const { company } = useSession();
  return useQuery({ queryKey: ["per-diem-grades", company?.id], queryFn: () => api<PerDiemGradeDto[]>(`/api/hr/per-diem-grades?companyId=${company!.id}`), enabled: !!company });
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

/** Per diem and expense claims: made for employees, approved or rejected, and paid from a cash or bank account (posted to the ledger). */
export function Claims() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const employees = useEmployees();
  const grades = useEmployeeGrades();
  const bankAccounts = useBankAccounts();
  const [state, setState] = useState("open");
  const [employeeId, setEmployeeId] = useState("");
  const [creating, setCreating] = useState<"PerDiem" | "Expense" | null>(null);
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
  const create = useMutation({ mutationFn: (body: object) => post<PerDiemClaimDto>("/api/hr/claims", body),
    onSuccess: (c) => { setCreating(null); refresh(c, t("claims.created", { number: c.number, total: formatMoney(c.total) })); setOpenId(c.id); } });
  const act = useMutation({ mutationFn: ({ id, action, body }: { id: string; action: string; body?: object }) => post<PerDiemClaimDto>(`/api/hr/claims/${id}/${action}`, body),
    onSuccess: (c) => refresh(c, `${c.number}: ${t(`claims.states.${c.state}`)}`) });
  const rows = useMemo(() => (claims.data ?? []).filter((c) => (!employeeId || c.employeeId === employeeId)
    && (state === "all" || (state === "open" && ["Draft", "Pending", "Approved"].includes(c.state)) || c.state === state)), [claims.data, employeeId, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const gradeOf = (id: string) => grades.data?.find((g) => g.employeeId === id)?.gradeCode;
  const c = open.data;

  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({
      employeeId: newEmployee, kind: creating, date: f.get("date") || null, purpose: f.get("purpose"), destination: f.get("destination") || null,
      fromDate: f.get("fromDate") || null, toDate: f.get("toDate") || null, hotelReceipts: money(f.get("hotelReceipts")) ?? 0,
      amount: money(f.get("amount")) ?? 0, accountCode: f.get("accountCode") || null,
    });
  };
  const onStep = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    if (!c) return;
    act.mutate(step === "reject"
      ? { id: c.id, action: "reject", body: { reason: f.get("reason") } }
      : { id: c.id, action: "pay", body: { date: f.get("date"), fromAccountCode: f.get("fromAccountCode") || null, reference: f.get("reference") || null, advanceId: advanceId || null } });
  };

  return (
    <>
      <ListReport
        title={t("nav.claims")}
        filters={
          <FilterBar>
            <FilterField label={t("fields.employee")}>
              <select value={employeeId} onChange={(e) => setEmployeeId(e.target.value)}>
                <option value="">{t("ui.all")}</option>
                {employees.data?.map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}
              </select>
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
          <button onClick={() => { setNewEmployee(""); setCreating("PerDiem"); }}>{t("claims.newPerDiem")}</button>
          <button className="secondary" onClick={() => { setNewEmployee(""); setCreating("Expense"); }}>{t("claims.newExpense")}</button>
        </>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("fields.type")}</th><th>{t("attendance.date")}</th><th>{t("claims.purpose")}</th>
              <th className="num">{t("claims.total")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} className="navigable" tabIndex={0} onClick={() => { setStep(null); setOpenId(r.id); }}
                onKeyDown={(e) => { if (e.key === "Enter") setOpenId(r.id); }}>
                <td data-label={t("fields.number")} className="mono">{r.number}</td>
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

      <Dialog open={!!creating} title={t(creating === "Expense" ? "claims.newExpense" : "claims.newPerDiem")} onClose={() => setCreating(null)}
        footer={<><button type="submit" form="claim-new" disabled={create.isPending || !newEmployee}>{t("common.save")}</button>
          <button className="secondary" onClick={() => setCreating(null)}>{t("common.cancel")}</button></>}>
        <form id="claim-new" className="dialog-form" onSubmit={onCreate}>
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <select value={newEmployee} onChange={(e) => setNewEmployee(e.target.value)} required>
              <option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active").map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}{gradeOf(x.id) ? ` · ${gradeOf(x.id)}` : ""}</option>)}
            </select>
          </label>
          {newEmployee && !gradeOf(newEmployee) && <MessageStrip tone="critical">{t("claims.noGrade")}</MessageStrip>}
          <label>{t("claims.purpose")}<span className="required" aria-hidden>*</span><input name="purpose" maxLength={300} required /></label>
          {creating === "PerDiem" ? <>
            <label>{t("claims.destination")}<input name="destination" maxLength={140} /></label>
            <label>{t("claims.from")}<span className="required" aria-hidden>*</span><input type="date" name="fromDate" required /></label>
            <label>{t("claims.to")}<span className="required" aria-hidden>*</span><input type="date" name="toDate" required /></label>
            <label>{t("claims.hotelReceipts")}<input type="number" name="hotelReceipts" step="0.01" min="0" defaultValue="0" /></label>
            <label>{t("attendance.date")}<input type="date" name="date" defaultValue={todayIso()} /></label>
            <p className="muted small">{t("claims.perDiemHint")}</p>
          </> : <>
            <label>{t("claims.spentOn")}<span className="required" aria-hidden>*</span><input type="date" name="date" defaultValue={todayIso()} required /></label>
            <label>{t("cash.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" step="0.01" min="0.01" required /></label>
            <label>{t("claims.account")}<input name="accountCode" placeholder="6900" maxLength={20} /></label>
            <p className="muted small">{t("claims.expenseHint")}</p>
          </>}
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!openId && !!c} title={c ? `${c.number} · ${t(`claims.kind.${c.kind}`)}` : ""} onClose={() => { setOpenId(null); setStep(null); }}
        footer={c && <>
          {c.state === "Draft" && can(me, "hr.claims.create") && <button onClick={() => act.mutate({ id: c.id, action: "submit" })} disabled={act.isPending}>{t("claims.submit")}</button>}
          {c.state === "Pending" && can(me, "hr.claims.approve") && <>
            <button onClick={() => act.mutate({ id: c.id, action: "approve" })} disabled={act.isPending}>{t("claims.approve")}</button>
            <button className="secondary" onClick={() => setStep("reject")}>{t("claims.reject")}</button></>}
          {c.state === "Approved" && can(me, "hr.claims.pay") && <button onClick={() => {
            setAdvanceId(advances.data?.find((a) => a.employeeId === c.employeeId && a.outstanding > 0)?.id ?? ""); setStep("pay");
          }}>{t("claims.pay")}</button>}
          {c.status === "Submitted" && can(me, "hr.claims.approve") && <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate({ id: c.id, action: "cancel" })} disabled={act.isPending}>
            {t(c.state === "Paid" ? "claims.cancelPaid" : "common.cancel")}</button>}
          {c?.id && <Link to="/print/claim/$id" params={{ id: c.id }} className="button secondary">{t("print.print")}</Link>}
        </>}>
        {c && <>
          <Fields items={[
            { label: t("fields.employee"), value: `${c.employeeName} · ${c.gradeCode}` },
            { label: t("fields.status"), value: <ObjectStatus tone={TONE[c.state]}>{t(`claims.states.${c.state}`)}</ObjectStatus> },
            { label: t("claims.purpose"), value: c.purpose },
            { label: t("claims.destination"), value: c.destination, hidden: !c.destination },
            { label: t("claims.trip"), value: c.fromDate && `${date(c.fromDate)} – ${date(c.toDate!)} · ${t("claims.daysNights", { days: c.days, nights: c.nights })}`, hidden: c.kind !== "PerDiem" },
            { label: t("claims.perDiem"), value: `${c.days} × ${formatMoney(c.dailyRate)} = ${formatMoney(c.perDiemAmount)}`, hidden: c.kind !== "PerDiem" },
            { label: t("claims.hotel"), value: `${formatMoney(c.hotelReceipts)} → ${formatMoney(c.hotelRefund)}${c.bedLimitPerNight ? ` (${t("claims.bedLimit", { limit: formatMoney(c.bedLimitPerNight), nights: c.nights })})` : ""}`,
              hidden: c.kind !== "PerDiem" || c.hotelReceipts === 0 },
            { label: t("claims.spentOn"), value: date(c.date), hidden: c.kind !== "Expense" },
            { label: t("claims.monthlyLimit"), value: c.monthlyLimit != null ? t("claims.limitUse", { limit: formatMoney(c.monthlyLimit), used: formatMoney(c.usedThisMonth ?? 0) }) : t("claims.noLimit"),
              hidden: c.kind !== "Expense" },
            { label: t("claims.account"), value: <span className="mono">{c.accountCode}</span> },
            { label: t("claims.total"), value: <strong>{formatMoney(c.total)}</strong> },
            { label: t("claims.approvedBy"), value: c.approvedBy && `${c.approvedBy}${c.approvedAt ? ` · ${new Date(c.approvedAt).toLocaleString(am ? "am-ET" : "en-GB")}` : ""}`, hidden: !c.approvedBy },
            { label: t("claims.rejectReason"), value: c.rejectReason, hidden: !c.rejectReason },
            { label: t("claims.paid"), value: c.paidOn && `${date(c.paidOn)}${c.paidFromAccountCode ? ` · ${c.paidFromAccountCode}` : ""}${c.paymentReference ? ` · ${c.paymentReference}` : ""}`, hidden: !c.paidOn },
            { label: t("advances.fromAdvance"), value: c.advanceNumber && `${c.advanceNumber} · ${formatMoney(c.fromAdvance ?? 0)}`, hidden: !c.advanceNumber },
          ]} />
          {step && (
            <form id="claim-step" className="dialog-form" onSubmit={onStep}>
              {step === "reject"
                ? <label>{t("claims.rejectReason")}<span className="required" aria-hidden>*</span><input name="reason" maxLength={300} required autoFocus /></label>
                : <>
                  <label>{t("attendance.date")}<input type="date" name="date" defaultValue={todayIso()} min={c.date} required /></label>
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

/** Per diem grades (daily rate, hotel bed limit, monthly expense limit) and which grade each employee is on. */
export function PerDiemGrades() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const grades = useGrades();
  const assigned = useEmployeeGrades();
  const employees = useEmployees();
  const [editing, setEditing] = useState<PerDiemGradeDto | "new" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const manage = can(me, "hr.grades.manage");
  const save = useMutation({
    mutationFn: (body: object) => editing === "new"
      ? post<PerDiemGradeDto>("/api/hr/per-diem-grades", { companyId: company!.id, grade: body })
      : put<PerDiemGradeDto>(`/api/hr/per-diem-grades/${(editing as PerDiemGradeDto).id}`, body),
    onSuccess: (g) => { setEditing(null); setNotice(t("ui.saved")); void queryClient.invalidateQueries({ queryKey: ["per-diem-grades"] }); void g; },
  });
  const assign = useMutation({
    mutationFn: ({ employeeId, gradeId }: { employeeId: string; gradeId: string }) => put<EmployeeGradeDto>(`/api/hr/employees/${employeeId}/per-diem-grade`, { gradeId }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["employee-grades"] }),
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const current = editing && editing !== "new" ? editing : null;
  const onSave = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    save.mutate({ code: f.get("code"), name: f.get("name"), dailyRate: Number(f.get("dailyRate")), bedLimitPerNight: money(f.get("bedLimitPerNight")),
      monthlyExpenseLimit: money(f.get("monthlyExpenseLimit")), isActive: f.get("isActive") === "on" || editing === "new" });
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
        toolbar={manage && <button onClick={() => setEditing("new")}>{t("ui.create")}</button>}
      >
        {grades.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("grades.code")}</th><th>{t("fields.name")}</th><th className="num">{t("grades.dailyRate")}</th><th className="num">{t("grades.bedLimit")}</th>
              <th className="num">{t("grades.monthlyLimit")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{grades.data.map((g) => (
              <tr key={g.id} className={manage ? "navigable" : ""} onClick={() => manage && setEditing(g)}>
                <td data-label={t("grades.code")} className="mono">{g.code}</td><td data-label={t("fields.name")}>{g.name}</td>
                <td data-label={t("grades.dailyRate")} className="num">{formatMoney(g.dailyRate)}</td>
                <td data-label={t("grades.bedLimit")} className="num">{g.bedLimitPerNight != null ? formatMoney(g.bedLimitPerNight) : t("claims.noLimit")}</td>
                <td data-label={t("grades.monthlyLimit")} className="num">{g.monthlyExpenseLimit != null ? formatMoney(g.monthlyExpenseLimit) : t("claims.noLimit")}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={g.isActive ? "positive" : "neutral"}>{t(g.isActive ? "grades.active" : "grades.inactive")}</ObjectStatus></td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{grades.isPending ? t("common.loading") : t("common.empty")}</div>}

        <h2>{t("grades.employees")}</h2>
        {employees.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("grades.grade")}</th></tr></thead>
            <tbody>{employees.data.filter((x) => x.status === "Active").map((x) => {
              const mine = assigned.data?.find((a) => a.employeeId === x.id);
              return (
                <tr key={x.id}>
                  <td data-label={t("fields.number")} className="mono">{x.number}</td><td data-label={t("fields.employee")}>{x.fullName}</td>
                  <td data-label={t("grades.grade")}>{manage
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
        <form id="grade" className="dialog-form" onSubmit={onSave} key={current?.id ?? "new"}>
          <label>{t("grades.code")}<span className="required" aria-hidden>*</span><input name="code" defaultValue={current?.code} maxLength={20} required /></label>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" defaultValue={current?.name} maxLength={140} required /></label>
          <label>{t("grades.dailyRate")}<span className="required" aria-hidden>*</span><input type="number" name="dailyRate" step="0.01" min="0.01" defaultValue={current?.dailyRate} required /></label>
          <label>{t("grades.bedLimit")}<input type="number" name="bedLimitPerNight" step="0.01" min="0.01" defaultValue={current?.bedLimitPerNight ?? ""} placeholder={t("claims.noLimit")} /></label>
          <label>{t("grades.monthlyLimit")}<input type="number" name="monthlyExpenseLimit" step="0.01" min="0.01" defaultValue={current?.monthlyExpenseLimit ?? ""} placeholder={t("claims.noLimit")} /></label>
          {current && <label className="check"><input type="checkbox" name="isActive" defaultChecked={current.isActive} /> {t("grades.active")}</label>}
          {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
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
  const [openId, setOpenId] = useState<string | null>(null);
  const [step, setStep] = useState<"reject" | "pay" | "return" | "salary" | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const open = advances.data?.find((a) => a.id === openId);
  const done = (a: EmployeeAdvanceDto) => {
    void queryClient.invalidateQueries({ queryKey: ["advances"] });
    setNotice(`${a.number}: ${t(`advances.states.${a.state}`)}`);
    setStep(null);
  };
  const create = useMutation({ mutationFn: (body: object) => post<EmployeeAdvanceDto>("/api/hr/advances", body),
    onSuccess: (a) => { setCreating(false); done(a); setOpenId(a.id); } });
  const act = useMutation({ mutationFn: ({ action, body }: { action: string; body?: object }) => post<EmployeeAdvanceDto>(`/api/hr/advances/${openId}/${action}`, body), onSuccess: done });
  const rows = useMemo(() => (advances.data ?? []).filter((a) => state === "all" || (state === "open" && !["Settled", "Cancelled", "Rejected"].includes(a.state))
    || (state === "overdue" && a.overdue) || a.state === state).sort((a, b) => Number(b.overdue) - Number(a.overdue)), [advances.data, state]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const date = (iso: string) => formatDate(iso, me.calendar, am);
  const outstanding = (advances.data ?? []).reduce((s, a) => s + a.outstanding, 0);
  const overdue = (advances.data ?? []).filter((a) => a.overdue).length;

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
        toolbar={can(me, "hr.claims.create") && <button onClick={() => setCreating(true)}>{t("ui.create")}</button>}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("fields.employee")}</th><th>{t("claims.purpose")}</th><th>{t("advances.settleBy")}</th>
              <th className="num">{t("cash.amount")}</th><th className="num">{t("advances.outstanding")}</th><th>{t("fields.status")}</th></tr></thead>
            <tbody>{rows.map((a) => (
              <tr key={a.id} className="navigable" tabIndex={0} onClick={() => { setStep(null); setOpenId(a.id); }} onKeyDown={(e) => { if (e.key === "Enter") setOpenId(a.id); }}>
                <td data-label={t("fields.number")} className="mono">{a.number}</td>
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

      <Dialog open={creating} title={t("advances.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="advance-new" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="advance-new" className="dialog-form" onSubmit={onCreate}>
          <label>{t("fields.employee")}<span className="required" aria-hidden>*</span>
            <select name="employeeId" required defaultValue=""><option value="" disabled>—</option>
              {employees.data?.filter((x) => x.status === "Active").map((x) => <option key={x.id} value={x.id}>{x.number} · {x.fullName}</option>)}</select>
          </label>
          <label>{t("claims.purpose")}<span className="required" aria-hidden>*</span><input name="purpose" maxLength={300} required /></label>
          <label>{t("cash.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" step="0.01" min="0.01" required /></label>
          <label>{t("attendance.date")}<input type="date" name="date" defaultValue={todayIso()} /></label>
          <label>{t("advances.settleBy")}<span className="required" aria-hidden>*</span><input type="date" name="settleBy" required /></label>
          <p className="muted small">{t("advances.hint")}</p>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>

      <Dialog open={!!open} title={open ? `${open.number} · ${open.employeeName}` : ""} onClose={() => { setOpenId(null); setStep(null); }}
        footer={open && <>
          {open.state === "Draft" && can(me, "hr.claims.create") && <button onClick={() => act.mutate({ action: "submit" })} disabled={act.isPending}>{t("claims.submit")}</button>}
          {open.state === "Pending" && can(me, "hr.claims.approve") && <>
            <button onClick={() => act.mutate({ action: "approve" })} disabled={act.isPending}>{t("claims.approve")}</button>
            <button className="secondary" onClick={() => setStep("reject")}>{t("claims.reject")}</button></>}
          {open.state === "Approved" && can(me, "hr.claims.pay") && <button onClick={() => setStep("pay")}>{t("claims.pay")}</button>}
          {open.state === "Outstanding" && can(me, "hr.claims.pay") && <button className="secondary" onClick={() => setStep("return")}>{t("advances.return")}</button>}
          {open.state === "Outstanding" && can(me, "hr.claims.approve") && <button className="secondary" onClick={() => setStep("salary")}>{t("advances.fromSalary")}</button>}
          {open.status === "Submitted" && open.settlements.length === 0 && can(me, "hr.claims.approve") &&
            <button data-confirm={t("ui.confirmCancel")} className="secondary" onClick={() => act.mutate({ action: "cancel" })} disabled={act.isPending}>{t("common.cancel")}</button>}
          {open?.id && <Link to="/print/advance/$id" params={{ id: open.id }} className="button secondary">{t("print.print")}</Link>}
        </>}>
        {open && <>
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
              {(step === "pay" || step === "return" || step === "salary") && <label>{t("attendance.date")}<input type="date" name="date" defaultValue={todayIso()} required /></label>}
              {step === "return" && <label>{t("cash.amount")}<input type="number" name="amount" step="0.01" min="0.01" max={open.outstanding} defaultValue={open.outstanding} required /></label>}
              {(step === "pay" || step === "return") && <>
                <label>{t(step === "pay" ? "claims.paidFrom" : "advances.returnedTo")}<select name="account" defaultValue="1110"><PayAccountOptions /></select></label>
                <label>{t("inv.reference")}<input name="reference" maxLength={60} /></label>
              </>}
              {step === "salary" && <>
                <p className="muted small">{t("advances.salaryHint", { amount: formatMoney(open.outstanding) })}</p>
                <label>{t("advances.instalment")}<input type="number" name="instalment" step="0.01" min="0.01" max={open.outstanding} defaultValue={open.outstanding} required /></label>
                <label>{t("advances.startMonth")}<input type="date" name="startMonth" defaultValue={todayIso()} required /></label>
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
