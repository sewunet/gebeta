import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post, put } from "../../lib/api";
import { formatMoney, todayIso } from "../../lib/ethiopian";
import { useCostCenters } from "../../lib/queries";
import { can, rightsOn, type BudgetDto, type BudgetReportDto } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectPage, ObjectStatus } from "../../ui/fiori";
import { historySection } from "../../app/history";
import { parseBudgetPaste } from "./budgetPaste";
import { DateField } from "../../app/DateField";

const pct = (v?: number | null) => (v == null ? "—" : `${v.toLocaleString("en-US", { maximumFractionDigits: 1 })}%`);

/** The company's budgets, newest fiscal year first. */
export function BudgetList() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [creating, setCreating] = useState(false);
  const budgets = useQuery({
    queryKey: ["budgets", company?.id],
    queryFn: () => api<BudgetDto[]>(`/api/accounting/budgets?companyId=${company!.id}`),
    enabled: !!company,
  });
  const create = useMutation({
    mutationFn: (body: { name: string; inYear: string }) => post<BudgetDto>("/api/accounting/budgets", { companyId: company!.id, ...body }),
    onSuccess: (b) => void navigate({ to: "/accounting/budgets/$id", params: { id: b.id } }),
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const onCreate = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = new FormData(e.currentTarget);
    create.mutate({ name: String(f.get("name")), inYear: String(f.get("inYear")) });
  };
  const list = budgets.data ?? [];

  return (
    <ListReport
      title={t("nav.budgets")}
      tableTitle={t("nav.budgets")}
      count={list.length}
      toolbar={can(me, "accounting.budgets.create") && <button onClick={() => setCreating(true)}>{t("budget.new")}</button>}
    >
      {list.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.name")}</th><th>{t("budget.year")}</th><th className="num">{t("budget.lines")}</th><th className="num">{t("budget.total")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{list.map((b) => (
            <tr key={b.id} className="navigable" onClick={() => void navigate({ to: "/accounting/budgets/$id", params: { id: b.id } })}>
              <td data-label={t("fields.name")}><Link to="/accounting/budgets/$id" params={{ id: b.id }} className="row-link" onClick={(e) => e.stopPropagation()}><span className="strong-link">{b.name}</span></Link></td>
              <td data-label={t("budget.year")}>{b.fiscalYear}</td>
              <td data-label={t("budget.lines")} className="num">{b.lines.length}</td>
              <td data-label={t("budget.total")} className="num">{formatMoney(b.total)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={b.status === "Approved" ? "positive" : "critical"}>{t(`budget.status.${b.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{budgets.isPending ? t("common.loading") : t("budget.none")}</div>}

      <Dialog open={creating} title={t("budget.new")} onClose={() => setCreating(false)}
        footer={<><button type="submit" form="budget-form" disabled={create.isPending}>{t("common.save")}</button><button className="secondary" onClick={() => setCreating(false)}>{t("common.cancel")}</button></>}>
        <form id="budget-form" className="dialog-form" onSubmit={onCreate}>
          <label>{t("fields.name")}<span className="required" aria-hidden>*</span><input name="name" required maxLength={140} placeholder={t("budget.namePlaceholder")} /></label>
          <label>{t("budget.inYear")}<DateField name="inYear" required defaultValue={todayIso()} /></label>
          <p className="muted small">{t("budget.yearHint")}</p>
          {create.isError && <MessageStrip tone="negative">{create.error.message}</MessageStrip>}
        </form>
      </Dialog>
    </ListReport>
  );
}

/** One budget: its lines (pasted from a spreadsheet), approval, and the budget against actual report by month and year to date. */
export function BudgetDetail() {
  const { t } = useTranslation();
  const { me } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/accounting/budgets/$id" });
  const centers = useCostCenters();
  const [pasting, setPasting] = useState(false);
  const [pasted, setPasted] = useState("");
  const [period, setPeriod] = useState<number | null>(null);
  const [centre, setCentre] = useState("");
  const budget = useQuery({ queryKey: ["budget", id], queryFn: () => api<BudgetDto>(`/api/accounting/budgets/${id}`) });
  const report = useQuery({
    queryKey: ["budget", id, "report", period, centre],
    queryFn: () => api<BudgetReportDto>(`/api/accounting/budgets/${id}/report?${period ? `period=${period}&` : ""}${centre ? `costCenterId=${centre}` : ""}`),
    enabled: (budget.data?.lines.length ?? 0) > 0,
  });
  const done = (b: BudgetDto) => { queryClient.setQueryData(["budget", id], b); void queryClient.invalidateQueries({ queryKey: ["budgets"] }); void queryClient.invalidateQueries({ queryKey: ["budget", id, "report"] }); };
  const act = useMutation({ mutationFn: (action: "approve" | "reopen") => post<BudgetDto>(`/api/accounting/budgets/${id}/${action}`), onSuccess: done });
  const remove = useMutation({
    mutationFn: () => api<BudgetDto>(`/api/accounting/budgets/${id}`, { method: "DELETE" }),
    onSuccess: () => { void queryClient.invalidateQueries({ queryKey: ["budgets"] }); void navigate({ to: "/accounting/budgets" }); },
  });
  const parsed = parseBudgetPaste(pasted, centers.data ?? []);
  const save = useMutation({
    mutationFn: (replace: boolean) => {
      const keep = replace ? [] : (budget.data?.lines ?? [])
        .filter((l) => !parsed.lines.some((p) => p.accountCode === l.accountCode && (p.costCenterId ?? null) === (l.costCenterId ?? null)))
        .map((l) => ({ accountCode: l.accountCode, costCenterId: l.costCenterId ?? null, months: l.months }));
      return put<BudgetDto>(`/api/accounting/budgets/${id}/lines`, { lines: [...keep, ...parsed.lines] });
    },
    onSuccess: (b) => { done(b); setPasting(false); setPasted(""); },
  });
  if (budget.isPending) return <p className="muted">{t("common.loading")}</p>;
  if (budget.isError) return <MessageStrip tone="negative">{budget.error.message}</MessageStrip>;
  const b = budget.data;
  const draft = b.status === "Draft";
  const may = rightsOn(me, "accounting.budgets");
  const r = report.data;

  return (
    <>
      <Dialog open={pasting} title={t("budget.paste")} onClose={() => setPasting(false)}
        footer={<>
          <button onClick={() => save.mutate(false)} disabled={save.isPending || parsed.lines.length === 0}>{t("budget.addOrReplace", { count: parsed.lines.length })}</button>
          <button className="secondary" onClick={() => save.mutate(true)} disabled={save.isPending || parsed.lines.length === 0}>{t("budget.replaceAll")}</button>
          <button className="secondary" onClick={() => setPasting(false)}>{t("common.cancel")}</button>
        </>}>
        <p className="muted small">{t("budget.pasteHint")}</p>
        <textarea rows={8} className="mono" value={pasted} onChange={(e) => setPasted(e.target.value)} aria-label={t("budget.paste")}
          placeholder={"6200\t540,000\n6300\tPLANT\t10,000\t10,000\t12,000\t…"} />
        {parsed.problems.length > 0 && <MessageStrip tone="critical">{t("budget.unread", { lines: parsed.problems.join(" | ") })}</MessageStrip>}
        {save.isError && <MessageStrip tone="negative">{save.error.message}</MessageStrip>}
      </Dialog>
      <ObjectPage
        breadcrumb={<Link to="/accounting/budgets">{t("nav.budgets")}</Link>}
        title={b.name}
        subtitle={b.fiscalYear}
        status={<ObjectStatus tone={draft ? "critical" : "positive"}>{t(`budget.status.${b.status}`)}</ObjectStatus>}
        kpis={[
          { label: t("budget.total"), value: formatMoney(b.total) },
          { label: t("budget.lines"), value: String(b.lines.length) },
          ...(b.approvedBy ? [{ label: t("budget.approvedBy"), value: b.approvedBy }] : []),
        ]}
        actions={<>
          {draft && may.edit && <button onClick={() => setPasting(true)}>{t("budget.paste")}</button>}
          {draft && can(me, "accounting.budgets.approve") && <button className="secondary" onClick={() => act.mutate("approve")} disabled={act.isPending || b.lines.length === 0}>{t("budget.approve")}</button>}
          {!draft && can(me, "accounting.budgets.approve") && <button className="secondary" onClick={() => act.mutate("reopen")} disabled={act.isPending}>{t("budget.reopen")}</button>}
          {draft && may.delete && <button className="secondary" onClick={() => remove.mutate()} disabled={remove.isPending}>{t("recurring.delete")}</button>}
        </>}
        messages={<>
          {(act.error ?? remove.error) && <MessageStrip tone="negative">{(act.error ?? remove.error)!.message}</MessageStrip>}
          {!draft && <MessageStrip tone="information">{t("budget.lockedHint")}</MessageStrip>}
        </>}
        sections={[
          { id: "report", title: t("budget.report"), hidden: b.lines.length === 0, content: (
            <>
              <FilterBar>
                <FilterField label={t("budget.month")}>
                  <select value={period ?? r?.period.index ?? ""} onChange={(e) => setPeriod(Number(e.target.value))}>
                    {b.periods.map((p) => <option key={p.index} value={p.index}>{p.label}</option>)}
                  </select>
                </FilterField>
                <FilterField label={t("nav.costCenters")}>
                  <select value={centre} onChange={(e) => setCentre(e.target.value)}>
                    <option value="">{t("budget.wholeCompany")}</option>
                    {centers.data?.map((c) => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}
                  </select>
                </FilterField>
              </FilterBar>
              {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
              {r?.sections.map((s) => (
                <div key={s.name} className="table-card">
                  <h3>{t(`budget.section.${s.name}`)}</h3>
                  <table className="table responsive">
                    <thead><tr>
                      <th>{t("acc.code")}</th><th>{t("fields.name")}</th><th className="num">{t("budget.budgetMonth")}</th><th className="num">{t("budget.actualMonth")}</th>
                      <th className="num">{t("budget.budgetToDate")}</th><th className="num">{t("budget.actualToDate")}</th><th className="num">{t("budget.variance")}</th>
                      <th className="num">{t("budget.annual")}</th><th className="num">{t("budget.used")}</th>
                    </tr></thead>
                    <tbody>{s.rows.map((row) => (
                      <tr key={`${row.accountCode}${row.costCenterCode ?? ""}${row.unbudgeted}`} className={row.over ? "warning-row" : undefined}>
                        <td data-label={t("acc.code")} className="mono">{row.accountCode}{row.costCenterCode && <span className="muted"> · {row.costCenterCode}</span>}</td>
                        <td data-label={t("fields.name")}>{row.accountName}{row.unbudgeted && <> <ObjectStatus tone="negative">{t("budget.unbudgeted")}</ObjectStatus></>}</td>
                        <td data-label={t("budget.budgetMonth")} className="num">{formatMoney(row.budgetMonth)}</td>
                        <td data-label={t("budget.actualMonth")} className="num">{formatMoney(row.actualMonth)}</td>
                        <td data-label={t("budget.budgetToDate")} className="num">{formatMoney(row.budgetToDate)}</td>
                        <td data-label={t("budget.actualToDate")} className="num">{formatMoney(row.actualToDate)}</td>
                        <td data-label={t("budget.variance")} className={`num ${row.over ? "neg" : ""}`}>{formatMoney(row.variance)}</td>
                        <td data-label={t("budget.annual")} className="num">{formatMoney(row.annual)}</td>
                        <td data-label={t("budget.used")} className="num">{pct(row.percentUsed)}</td>
                      </tr>
                    ))}</tbody>
                    <tfoot><tr>
                      <td colSpan={2}>{t("common.total")}</td><td className="num">{formatMoney(s.budgetMonth)}</td><td className="num">{formatMoney(s.actualMonth)}</td>
                      <td className="num">{formatMoney(s.budgetToDate)}</td><td className="num">{formatMoney(s.actualToDate)}</td><td className="num">{formatMoney(s.actualToDate - s.budgetToDate)}</td>
                      <td className="num">{formatMoney(s.annual)}</td><td className="num">{pct(s.percentUsed)}</td>
                    </tr></tfoot>
                  </table>
                </div>
              ))}
            </>
          ) },
          { id: "lines", title: t("budget.lines"), content: b.lines.length ? (
            <div className="table-scroll">
              <table className="table">
                <thead><tr><th>{t("acc.code")}</th><th>{t("fields.name")}</th><th>{t("nav.costCenters")}</th>
                  {b.periods.map((p) => <th key={p.index} className="num">{p.label.split(" ")[0]}</th>)}<th className="num">{t("budget.annual")}</th></tr></thead>
                <tbody>{b.lines.map((l) => (
                  <tr key={`${l.accountCode}${l.costCenterId ?? ""}`}>
                    <td className="mono">{l.accountCode}</td><td>{l.accountName}</td><td className="mono">{l.costCenterCode ?? t("budget.wholeCompany")}</td>
                    {l.months.map((m, i) => <td key={i} className="num">{m.toLocaleString("en-US")}</td>)}
                    <td className="num strong">{formatMoney(l.annual)}</td>
                  </tr>
                ))}</tbody>
              </table>
            </div>
          ) : <div className="empty">{t("budget.noLines")}</div> },
          ...historySection(t, me, id, "Budget"),
        ]}
      />
    </>
  );
}
