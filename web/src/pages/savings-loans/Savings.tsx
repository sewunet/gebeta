import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type InterestRunDto, type SavingsAccountDto, type SavingsStatementDto, type SavingsTransactionDto } from "../../lib/types";
import { Dialog, Fields, FilterBar, FilterField, ListReport, MessageStrip, More, ObjectPage, ObjectStatus, PageLoading } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { historySection } from "../../app/history";
import { AccountPicker } from "../fleet/shared";
import { fieldsOf, invalidateMicrofinance, pct, useBranches, useSavingsProducts } from "./shared";

/** Every savings account with its balance; compulsory and voluntary savings are the institution's deposits (2510, 2500). */
export function SavingsAccountList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [productId, setProductId] = useState("");
  const [branchId, setBranchId] = useState("");
  const [status, setStatus] = useState("Open");
  const [search, setSearch] = useState("");
  const products = useSavingsProducts();
  const branches = useBranches();
  const accounts = useQuery({
    queryKey: ["mf-accounts", company?.id, productId, branchId, status],
    queryFn: () => api<SavingsAccountDto[]>(`/api/microfinance/savings-accounts?companyId=${company!.id}${productId ? `&productId=${productId}` : ""}`
      + `${branchId ? `&branchId=${branchId}` : ""}${status ? `&status=${status}` : ""}`),
    enabled: !!company,
  });
  const rows = useMemo(() => (accounts.data ?? []).filter((a) => !search.trim()
    || [a.memberName, a.memberNumber, a.number].some((x) => x.toLowerCase().includes(search.trim().toLowerCase()))), [accounts.data, search]);
  const total = rows.reduce((s, a) => s + a.balance, 0);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.savingsAccounts")}
      filters={
        <FilterBar>
          <FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} /></FilterField>
          <FilterField label={t("mf.product")}>
            <select value={productId} onChange={(e) => setProductId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{products.data?.map((p) => <option key={p.id} value={p.id}>{p.code} · {p.name}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("mf.branch")}>
            <select value={branchId} onChange={(e) => setBranchId(e.target.value)}>
              <option value="">{t("ui.all")}</option>{branches.data?.map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fields.status")}>
            <select value={status} onChange={(e) => setStatus(e.target.value)}>
              <option value="">{t("ui.all")}</option><option value="Open">{t("mf.accountStatus.Open")}</option><option value="Closed">{t("mf.accountStatus.Closed")}</option>
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={rows.length > 0 && <MessageStrip tone="information">{t("mf.accountTotals", { count: rows.length, total: formatMoney(total) })}</MessageStrip>}
      tableTitle={t("nav.savingsAccounts")}
      count={rows.length}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("mf.member")}</th><th>{t("mf.product")}</th><th>{t("mf.branch")}</th><th>{t("mf.openedOn")}</th>
            <th className="num">{t("mf.balance")}</th></tr></thead>
          <tbody>{rows.map((a) => (
            <tr key={a.id} className="navigable" onClick={() => void navigate({ to: "/savings-loans/accounts/$id", params: { id: a.id } })}>
              <td data-label={t("fields.number")}><Link to="/savings-loans/accounts/$id" params={{ id: a.id }} className="row-link" onClick={(e) => e.stopPropagation()}>
                <span className="mono strong-link">{a.number}</span></Link></td>
              <td data-label={t("mf.member")} className="strong">{a.memberName}<div className="muted small mono">{a.memberNumber}</div></td>
              <td data-label={t("mf.product")}>{a.productCode} · {t(`mf.kinds.${a.kind}`)}</td>
              <td data-label={t("mf.branch")}>{a.branchName}</td>
              <td data-label={t("mf.openedOn")}>{formatDate(a.openedOn, me.calendar, am)}{a.status === "Closed" && <div className="muted small">{t("mf.accountStatus.Closed")}</div>}</td>
              <td data-label={t("mf.balance")} className="num strong">{formatMoney(a.balance)}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{accounts.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

type Counter = { kind: "Deposit" | "Withdrawal"; amends?: SavingsTransactionDto };

/** A savings account: its statement with the balance after each entry, deposits and withdrawals at the counter, and closing it. */
export function SavingsAccountDetail() {
  const { t, i18n } = useTranslation();
  const { me } = useSession();
  const queryClient = useQueryClient();
  const { id } = useParams({ from: "/savings-loans/accounts/$id" });
  const [counter, setCounter] = useState<Counter | null>(null);
  const [closing, setClosing] = useState(false);
  const [payingOut, setPayingOut] = useState(false);
  const statement = useQuery({ queryKey: ["mf-statement", id], queryFn: () => api<SavingsStatementDto>(`/api/microfinance/savings-accounts/${id}`) });
  const done = () => { invalidateMicrofinance(queryClient); setCounter(null); setClosing(false); setPayingOut(false); };
  const transact = useMutation({ mutationFn: (body: object) => post<SavingsTransactionDto>("/api/microfinance/savings-transactions", body), onSuccess: done });
  const close = useMutation({ mutationFn: (body: object) => post<SavingsAccountDto>(`/api/microfinance/savings-accounts/${id}/close`, body), onSuccess: done });
  const cancel = useMutation({ mutationFn: (txn: string) => post<SavingsTransactionDto>(`/api/microfinance/savings-transactions/${txn}/cancel`), onSuccess: done });
  const payOut = useMutation({ mutationFn: (body: object) => post<SavingsAccountDto>(`/api/microfinance/savings-accounts/${id}/pay-out`, body), onSuccess: done });
  const untake = useMutation({ mutationFn: () => post<SavingsAccountDto>(`/api/microfinance/take-on/savings/${id}/cancel`), onSuccess: done });
  const companyId = statement.data?.account.companyId;
  const memberId = statement.data?.account.memberId;
  const others = useQuery({
    queryKey: ["mf-accounts", companyId, "member", memberId],
    queryFn: () => api<SavingsAccountDto[]>(`/api/microfinance/savings-accounts?companyId=${companyId}&memberId=${memberId}`),
    enabled: payingOut && !!memberId,
  });
  if (statement.isPending) return <PageLoading />;
  if (statement.isError) return <MessageStrip tone="negative">{statement.error.message}</MessageStrip>;
  const { account: a, transactions } = statement.data;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const open = a.status === "Open";
  const mayTransact = can(me, "microfinance.savings.transact");
  const mayCancel = can(me, "microfinance.savings.cancel");
  const fixed = a.kind === "FixedTerm";
  const deposited = fixed && !!a.depositedOn;
  const { payoutToday, matured } = statement.data;

  return (
    <>
      <ObjectPage
        breadcrumb={<Link to="/savings-loans/accounts">{t("nav.savingsAccounts")}</Link>}
        title={a.number}
        subtitle={<><Link to="/savings-loans/members/$id" params={{ id: a.memberId }}>{a.memberName}</Link> · {a.productCode} · {a.branchName}</>}
        status={<ObjectStatus tone={open ? "positive" : "neutral"}>{t(`mf.accountStatus.${a.status}`)}</ObjectStatus>}
        kpis={[
          { label: t("mf.balance"), value: formatMoney(a.balance) },
          { label: t("mf.deposits"), value: formatMoney(statement.data.deposits) },
          { label: t("mf.withdrawals"), value: formatMoney(statement.data.withdrawals) },
          { label: t("mf.interestNet"), value: formatMoney(statement.data.interest) },
          ...(statement.data.dividends > 0 ? [{ label: t("mf.dividends"), value: formatMoney(statement.data.dividends) }] : []),
          ...(deposited && open && payoutToday != null ? [{ label: t(matured ? "mf.payoutMatured" : "mf.payoutEarly"), value: formatMoney(payoutToday) }] : []),
        ]}
        actions={open && mayTransact && <>
          {!deposited && <button onClick={() => setCounter({ kind: "Deposit" })}>{t("mf.deposit")}</button>}
          {a.kind === "Voluntary" && <button className="secondary" onClick={() => setCounter({ kind: "Withdrawal" })}>{t("mf.withdraw")}</button>}
          {deposited && <button onClick={() => { payOut.reset(); setPayingOut(true); }}>{t("mf.payOut")}</button>}
          <More>
            {can(me, "microfinance.savings.open") && !deposited && <button className="secondary" onClick={() => setClosing(true)}>{t("mf.closeAccount")}</button>}
            {a.takenOn && can(me, "microfinance.take-on.post") && <button className="secondary" data-confirm={t("mf.confirmUntake")} onClick={() => untake.mutate()}
              disabled={untake.isPending}>{t("mf.cancelTakeOn")}</button>}
          </More>
        </>}
        messages={<>
          {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
          {untake.isError && <MessageStrip tone="negative">{untake.error.message}</MessageStrip>}
          {fixed && <MessageStrip tone={matured ? "positive" : "information"}>{a.maturesOn
            ? t(matured ? "mf.fixedMatured" : "mf.fixedNote", { rate: pct(a.fixedRate ?? 0), early: pct(a.earlyRate ?? 0), months: a.termMonths, date: date(a.maturesOn) })
            : t("mf.fixedWaiting", { rate: pct(a.fixedRate ?? 0), months: a.termMonths })}</MessageStrip>}
          {a.takenOn && <MessageStrip tone="information">{t("mf.savingsTakenOn")}</MessageStrip>}
          {a.kind === "Compulsory" && open && <MessageStrip tone="information">{t("mf.compulsoryNote")}</MessageStrip>}
          {a.interestPostedTo && <MessageStrip tone="information">{t("mf.interestPostedTo", { date: date(a.interestPostedTo) })}</MessageStrip>}
        </>}
        sections={[
          { id: "statement", title: t("mf.statement"), content: transactions.length ? (
            <table className="table responsive">
              <thead><tr><th>{t("fleet.date")}</th><th>{t("fields.number")}</th><th>{t("mf.entry")}</th><th className="num">{t("mf.in")}</th><th className="num">{t("mf.out")}</th>
                <th className="num">{t("mf.balance")}</th><th /></tr></thead>
              <tbody>{transactions.map((x) => {
                const cancelled = x.status === "Cancelled";
                const isIn = x.kind !== "Withdrawal";
                const closed = !!a.interestPostedTo && x.date <= a.interestPostedTo; // interest has been worked out on it
                return (
                  <tr key={x.id} className={cancelled ? "muted" : undefined}>
                    <td data-label={t("fleet.date")}>{date(x.date)}</td>
                    <td data-label={t("fields.number")} className="mono">{x.number}{x.amendedFromNumber && <div className="muted small">{t("lifecycle.replaces")} {x.amendedFromNumber}</div>}</td>
                    <td data-label={t("mf.entry")}>{t(`mf.txn.${x.kind}`)}{x.closes && ` · ${t("mf.closing")}`}{x.takenOn && ` · ${t("mf.oldSystem")}`}{x.transferId && ` · ${t("mf.transfer")}`}
                      {x.kind === "Interest" && x.tax != null && <div className="muted small">{t("mf.interestLine", { gross: formatMoney(x.grossInterest ?? 0), tax: formatMoney(x.tax) })}</div>}
                      {x.reference && <div className="muted small">{x.reference}</div>}
                      {cancelled && <div><ObjectStatus tone="negative">{t("status.Cancelled")}</ObjectStatus>{x.amendedByNumber && <span className="muted small"> → {x.amendedByNumber}</span>}</div>}</td>
                    <td data-label={t("mf.in")} className="num">{isIn ? formatMoney(x.amount) : ""}</td>
                    <td data-label={t("mf.out")} className="num">{isIn ? "" : formatMoney(x.amount)}</td>
                    <td data-label={t("mf.balance")} className="num strong">{x.balanceAfter != null ? formatMoney(x.balanceAfter) : ""}</td>
                    <td>
                      {!cancelled && !closed && x.kind !== "Interest" && x.kind !== "Dividend" && !x.takenOn && !x.transferId && mayCancel && open && <button className="secondary small" data-confirm={t("ui.confirmCancel")}
                        onClick={() => cancel.mutate(x.id)} disabled={cancel.isPending}>{t("common.cancel")}</button>}
                      {cancelled && !closed && !x.amendedById && (x.kind === "Deposit" || x.kind === "Withdrawal") && !x.closes && !x.takenOn && mayTransact && open && <button className="small"
                        onClick={() => setCounter({ kind: x.kind as Counter["kind"], amends: x })} title={t("lifecycle.amendHint")}>{t("lifecycle.amend")}</button>}
                    </td>
                  </tr>
                );
              })}</tbody>
            </table>
          ) : <div className="empty">{t("mf.noEntries")}</div> },
          { id: "general", title: t("ui.general"), content: (
            <Fields items={[
              { label: t("mf.member"), value: <Link to="/savings-loans/members/$id" params={{ id: a.memberId }}>{a.memberNumber} · {a.memberName}</Link> },
              { label: t("mf.product"), value: `${a.productCode} · ${t(`mf.kinds.${a.kind}`)}` },
              { label: t("mf.ledgerAccount"), value: a.accountCode },
              { label: t("mf.openedOn"), value: date(a.openedOn) },
              { label: t("mf.depositedOn"), value: a.depositedOn ? date(a.depositedOn) : null, hidden: !a.depositedOn },
              { label: t("mf.maturesOn"), value: a.maturesOn ? date(a.maturesOn) : null, hidden: !a.maturesOn },
              { label: t("mf.closedOn"), value: a.closedOn ? date(a.closedOn) : null, hidden: !a.closedOn },
            ]} />
          ) },
          ...historySection(t, me, id, "SavingsAccount"),
        ]}
      />
      <Dialog open={counter !== null} title={counter ? t(counter.kind === "Deposit" ? "mf.deposit" : "mf.withdraw") : ""} onClose={() => setCounter(null)} footer={<>
        {transact.isError && <span className="error">{transact.error.message}</span>}
        <button type="submit" form="counter-form" disabled={transact.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => setCounter(null)}>{t("common.cancel")}</button>
      </>}>
        {counter?.amends && <MessageStrip tone="information">{t("mf.correcting", { number: counter.amends.number ?? "" })}</MessageStrip>}
        <form id="counter-form" className="form-columns" key={counter ? `${counter.kind}-${counter.amends?.id ?? "new"}` : "none"} onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          transact.mutate({ accountId: id, kind: counter!.kind, date: f.date, amount: Number(f.amount), cashAccountCode: f.cashAccountCode ?? null, reference: f.reference ?? null,
            amendedFromId: counter!.amends?.id ?? null });
        }}>
          <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={counter?.amends?.date ?? todayIso()} /></label>
          <label>{t("fields.amount")}<span className="required" aria-hidden>*</span><input type="number" name="amount" step="0.01" min="0.01" required autoFocus
            defaultValue={counter?.amends?.amount ?? ""} /></label>
          <label>{t(counter?.kind === "Withdrawal" ? "mf.paidFrom" : "mf.receivedInto")}<AccountPicker name="cashAccountCode" kind="paidFrom"
            defaultValue={counter?.amends?.cashAccountCode} placeholder="1110" /></label>
          <label>{t("mf.reference")}<input name="reference" defaultValue={counter?.amends?.reference ?? ""} placeholder={t("mf.referenceHint")} /></label>
        </form>
        {counter?.kind === "Withdrawal" && <p className="muted small">{t("mf.minimumNote", { amount: formatMoney(a.balance) })}</p>}
      </Dialog>
      <Dialog open={closing} title={t("mf.closeAccount")} onClose={() => setClosing(false)} footer={<>
        {close.isError && <span className="error">{close.error.message}</span>}
        <button type="submit" form="close-form" className="danger" disabled={close.isPending}>{t("mf.closeAccount")}</button>
        <button className="secondary" onClick={() => setClosing(false)}>{t("common.cancel")}</button>
      </>}>
        <p>{t("mf.closeHint", { amount: formatMoney(a.balance) })}</p>
        <form id="close-form" className="form-columns" onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          close.mutate({ date: f.date, cashAccountCode: f.cashAccountCode ?? null, reference: f.reference ?? null });
        }}>
          <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={todayIso()} /></label>
          <label>{t("mf.paidFrom")}<AccountPicker name="cashAccountCode" kind="paidFrom" placeholder="1110" /></label>
          <label>{t("mf.reference")}<input name="reference" /></label>
        </form>
      </Dialog>
      <Dialog open={payingOut} title={t("mf.payOut")} onClose={() => setPayingOut(false)} footer={<>
        {payOut.isError && <span className="error">{payOut.error.message}</span>}
        <button type="submit" form="payout-form" disabled={payOut.isPending}>{t("mf.payOut")}</button>
        <button className="secondary" onClick={() => setPayingOut(false)}>{t("common.cancel")}</button>
      </>}>
        <p>{t(matured ? "mf.payOutMaturedHint" : "mf.payOutEarlyHint", { amount: formatMoney(payoutToday ?? a.balance), early: pct(a.earlyRate ?? 0) })}</p>
        <form id="payout-form" className="form-columns" onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          payOut.mutate({ date: f.date, toAccountId: f.toAccountId ?? null, cashAccountCode: f.toAccountId ? null : f.cashAccountCode ?? null, reference: f.reference ?? null });
        }}>
          <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={todayIso()} /></label>
          <label>{t("mf.moveTo")}
            <select name="toAccountId" defaultValue="">
              <option value="">{t("mf.payInCash")}</option>
              {others.data?.filter((x) => x.id !== a.id && x.status === "Open" && x.kind !== "FixedTerm").map((x) => <option key={x.id} value={x.id}>{x.number} · {x.productCode}</option>)}
            </select>
          </label>
          <label>{t("mf.paidFrom")}<AccountPicker name="cashAccountCode" kind="paidFrom" placeholder="1110" /></label>
          <label>{t("mf.reference")}<input name="reference" /></label>
        </form>
      </Dialog>
    </>
  );
}

/** The teller's day: every deposit, withdrawal and interest credit in a period, with the cash in and out. */
export function SavingsTransactionList() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const [from, setFrom] = useState(todayIso());
  const [to, setTo] = useState(todayIso());
  const [kind, setKind] = useState("");
  const list = useQuery({
    queryKey: ["mf-transactions", company?.id, from, to],
    queryFn: () => api<SavingsTransactionDto[]>(`/api/microfinance/savings-transactions?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company,
  });
  const rows = (list.data ?? []).filter((x) => !kind || x.kind === kind);
  const live = rows.filter((x) => x.status === "Submitted");
  const cashIn = live.filter((x) => x.kind === "Deposit").reduce((s, x) => s + x.amount, 0);
  const cashOut = live.filter((x) => x.kind === "Withdrawal").reduce((s, x) => s + x.amount, 0);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";

  return (
    <ListReport
      title={t("nav.savingsTransactions")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          <FilterField label={t("mf.entry")}>
            <select value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">{t("ui.all")}</option>{["Deposit", "Withdrawal", "Interest"].map((k) => <option key={k} value={k}>{t(`mf.txn.${k}`)}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={live.length > 0 && <MessageStrip tone="information">{t("mf.counterTotals", { cashIn: formatMoney(cashIn), cashOut: formatMoney(cashOut), net: formatMoney(cashIn - cashOut) })}</MessageStrip>}
      tableTitle={t("nav.savingsTransactions")}
      count={rows.length}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fields.number")}</th><th>{t("fleet.date")}</th><th>{t("mf.member")}</th><th>{t("mf.account")}</th><th>{t("mf.entry")}</th>
            <th className="num">{t("fields.amount")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((x) => (
            <tr key={x.id} className="navigable" onClick={() => void navigate({ to: "/savings-loans/accounts/$id", params: { id: x.accountId } })}>
              <td data-label={t("fields.number")} className="mono">{x.number}</td>
              <td data-label={t("fleet.date")}>{formatDate(x.date, me.calendar, am)}</td>
              <td data-label={t("mf.member")}>{x.memberName}</td>
              <td data-label={t("mf.account")} className="mono">{x.accountNumber}</td>
              <td data-label={t("mf.entry")}>{t(`mf.txn.${x.kind}`)}{x.reference && <div className="muted small">{x.reference}</div>}</td>
              <td data-label={t("fields.amount")} className="num">{formatMoney(x.amount)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={x.status === "Submitted" ? "positive" : "negative"}>{t(`status.${x.status}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** Interest on savings: worked out on the daily balance, previewed, posted with 5% withholding tax, and cancelled if wrong (the latest run of a product only). */
export function InterestRuns() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const products = useSavingsProducts();
  const [productId, setProductId] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState(todayIso());
  const [shown, setShown] = useState<string | null>(null);
  const runs = useQuery({ queryKey: ["mf-interest-runs", company?.id], queryFn: () => api<InterestRunDto[]>(`/api/microfinance/interest-runs?companyId=${company!.id}`), enabled: !!company });
  const earning = products.data?.filter((p) => p.kind !== "FixedTerm"); // a fixed deposit's interest is paid with it
  const product = earning?.find((p) => p.id === productId) ?? earning?.find((p) => p.annualRate > 0);
  const start = from || (product?.interestPostedTo ? addDay(product.interestPostedTo) : "");
  const preview = useQuery({
    queryKey: ["mf-interest-preview", product?.id, start, to],
    queryFn: () => api<InterestRunDto>(`/api/microfinance/interest-runs/preview?productId=${product!.id}&from=${start}&to=${to}`),
    enabled: !!product && !!start && !!to && start <= to,
  });
  const run = useMutation({ mutationFn: () => post<InterestRunDto>("/api/microfinance/interest-runs", { productId: product!.id, from: start, to }),
    onSuccess: () => { invalidateMicrofinance(queryClient); setFrom(""); } });
  const cancel = useMutation({ mutationFn: (id: string) => post<InterestRunDto>(`/api/microfinance/interest-runs/${id}/cancel`), onSuccess: () => invalidateMicrofinance(queryClient) });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const p = preview.data;
  const detail = runs.data?.find((r) => r.id === shown);
  const latestOf = new Map<string, string>();
  for (const r of runs.data ?? []) if (r.status === "Submitted" && (!latestOf.has(r.productId) || r.to > runs.data!.find((x) => x.id === latestOf.get(r.productId))!.to)) latestOf.set(r.productId, r.id!);

  return (
    <>
      <ListReport
        title={t("nav.interestRuns")}
        filters={
          <FilterBar>
            <FilterField label={t("mf.product")}>
              <select value={product?.id ?? ""} onChange={(e) => { setProductId(e.target.value); setFrom(""); }}>
                {earning?.map((x) => <option key={x.id} value={x.id}>{x.code} · {x.name} · {pct(x.annualRate)}</option>)}
              </select>
            </FilterField>
            <FilterField label={t("fleet.from")}><DateField value={start} onChange={(e) => setFrom(e.target.value)} /></FilterField>
            <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          </FilterBar>
        }
        messages={<>
          {preview.isError && <MessageStrip tone="negative">{preview.error.message}</MessageStrip>}
          {run.isError && <MessageStrip tone="negative">{run.error.message}</MessageStrip>}
          {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
          {p && <MessageStrip tone="information">{t("mf.interestPreview", { accounts: p.accounts, gross: formatMoney(p.gross), tax: formatMoney(p.tax), net: formatMoney(p.net),
            rate: pct(product!.interestTaxRate) })}</MessageStrip>}
        </>}
        tableTitle={p ? t("mf.previewTitle", { from: date(p.from), to: date(p.to) }) : t("nav.interestRuns")}
        count={p?.lines.length}
        toolbar={can(me, "microfinance.savings.interest") && p && p.gross > 0 && <button onClick={() => run.mutate()} disabled={run.isPending}>{t("mf.postInterest")}</button>}
      >
        {p?.lines.length ? <InterestLines lines={p.lines} /> : <div className="empty">{preview.isFetching ? t("common.loading") : t("mf.noInterest")}</div>}
      </ListReport>
      <section className="object-section">
        <h2>{t("mf.postedRuns")}</h2>
        {runs.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("mf.product")}</th><th>{t("mf.period")}</th><th className="num">{t("mf.accounts")}</th><th className="num">{t("mf.gross")}</th>
              <th className="num">{t("mf.tax")}</th><th className="num">{t("mf.net")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{runs.data.map((r) => (
              <tr key={r.id} className="navigable" onClick={() => setShown(r.id!)}>
                <td data-label={t("fields.number")} className="mono">{r.number}</td>
                <td data-label={t("mf.product")}>{r.productCode} · {pct(r.annualRate)}</td>
                <td data-label={t("mf.period")}>{date(r.from)} – {date(r.to)}</td>
                <td data-label={t("mf.accounts")} className="num">{r.accounts}</td>
                <td data-label={t("mf.gross")} className="num">{formatMoney(r.gross)}</td>
                <td data-label={t("mf.tax")} className="num">{formatMoney(r.tax)}</td>
                <td data-label={t("mf.net")} className="num strong">{formatMoney(r.net)}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={r.status === "Submitted" ? "positive" : "negative"}>{t(`status.${r.status}`)}</ObjectStatus></td>
                <td>{latestOf.get(r.productId) === r.id && can(me, "microfinance.savings.interest") && <button className="secondary small" data-confirm={t("ui.confirmCancel")}
                  onClick={(e) => { e.stopPropagation(); cancel.mutate(r.id!); }} disabled={cancel.isPending}>{t("common.cancel")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("common.empty")}</div>}
        <p className="muted small">{t("mf.interestHint")}</p>
      </section>
      <Dialog open={!!detail} wide title={detail?.number ?? ""} onClose={() => setShown(null)}>
        {detail && <InterestLines lines={detail.lines} />}
      </Dialog>
    </>
  );
}

function InterestLines({ lines }: { lines: InterestRunDto["lines"] }) {
  const { t } = useTranslation();
  return (
    <table className="table responsive">
      <thead><tr><th>{t("mf.account")}</th><th>{t("mf.member")}</th><th className="num">{t("mf.averageBalance")}</th><th className="num">{t("mf.gross")}</th>
        <th className="num">{t("mf.tax")}</th><th className="num">{t("mf.net")}</th></tr></thead>
      <tbody>{lines.map((l) => (
        <tr key={l.accountId}>
          <td data-label={t("mf.account")} className="mono">{l.accountNumber}</td>
          <td data-label={t("mf.member")}>{l.memberName}</td>
          <td data-label={t("mf.averageBalance")} className="num">{formatMoney(l.averageBalance)}</td>
          <td data-label={t("mf.gross")} className="num">{formatMoney(l.gross)}</td>
          <td data-label={t("mf.tax")} className="num">{formatMoney(l.tax)}</td>
          <td data-label={t("mf.net")} className="num strong">{formatMoney(l.net)}</td>
        </tr>
      ))}</tbody>
    </table>
  );
}

function addDay(iso: string) {
  const d = new Date(`${iso}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + 1);
  return d.toISOString().slice(0, 10);
}
