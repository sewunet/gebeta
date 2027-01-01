import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, post } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { readTakeOn, TAKE_ON_COLUMNS, type TakeOnKind, type TakeOnRow } from "../../lib/takeOn";
import {
  can, type DividendRunDto, type LoanDto, type MicrofinanceSettingsDto, type ReminderRunDto, type SavingsAccountDto, type SharesDto, type ShareTransactionDto, type SmsMessageDto,
} from "../../lib/types";
import { Dialog, DynamicPage, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { AccountPicker } from "../fleet/shared";
import { FREQUENCIES } from "./Loans";
import { fieldsOf, invalidateMicrofinance, pct, useLoanProducts, useMembers, useSavingsProducts } from "./shared";

type Past = { date: string; amount: string; reference: string; kind?: "Deposit" | "Withdrawal" };
type Posted = { line: number; member: string; ok: boolean; text: string; link?: { to: "loan" | "account"; id: string } };

/**
 * Moving over from an old system: on the take-on date each loan comes in with what is still owed and its past repayments, each savings account with its
 * entries, and each member's shares; all against the take-on account (3900), which is zero once the old system's balances are all in.
 */
export function TakeOn() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const members = useMembers("Active");
  const loanProducts = useLoanProducts();
  const savingsProducts = useSavingsProducts();
  const [takenOnOn, setTakenOnOn] = useState(todayIso());
  const [kind, setKind] = useState<TakeOnKind>("loans");
  const [text, setText] = useState("");
  const [posted, setPosted] = useState<Posted[]>([]);
  const [posting, setPosting] = useState(false);
  const [single, setSingle] = useState<"loan" | "savings" | null>(null);
  const [history, setHistory] = useState<Past[]>([]);
  const one = useMutation({
    mutationFn: (body: object): Promise<{ id: string }> => (single === "loan" ? post<LoanDto>("/api/microfinance/take-on/loans", body)
      : post<SavingsAccountDto>("/api/microfinance/take-on/savings", body)),
    onSuccess: (x) => {
      invalidateMicrofinance(queryClient);
      void (single === "loan" ? navigate({ to: "/savings-loans/loans/$id", params: { id: x.id } }) : navigate({ to: "/savings-loans/accounts/$id", params: { id: x.id } }));
    },
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const lookups = { members: members.data ?? [], loanProducts: loanProducts.data ?? [], savingsProducts: savingsProducts.data ?? [] };
  const file = text.trim() ? readTakeOn(kind, text, takenOnOn, lookups) : null;
  const good = file?.rows.filter((r) => r.body) ?? [];

  const postAll = async () => {
    setPosting(true);
    const results: Posted[] = [];
    for (const row of good) {
      try {
        const path = kind === "loans" ? "/api/microfinance/take-on/loans" : kind === "savings" ? "/api/microfinance/take-on/savings" : "/api/microfinance/take-on/shares";
        const x = await post<{ id: string; number?: string | null }>(path, row.body!);
        results.push({ line: row.line, member: row.member, ok: true, text: x.number ?? "", link: kind === "shares" ? undefined : { to: kind === "loans" ? "loan" : "account", id: x.id } });
      } catch (e) {
        results.push({ line: row.line, member: row.member, ok: false, text: e instanceof Error ? e.message : String(e) });
      }
      setPosted([...results]);
    }
    setPosting(false);
    setText("");
    invalidateMicrofinance(queryClient);
  };

  const onSingle = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    const past = history.filter((h) => h.date && Number(h.amount) > 0);
    if (single === "loan") {
      one.mutate({ memberId: f.memberId, productId: f.productId, disbursedOn: f.disbursedOn, principal: Number(f.principal), termMonths: Number(f.termMonths),
        annualRate: f.annualRate ? Number(f.annualRate) / 100 : null, frequency: f.frequency ?? null, firstRepaymentOn: f.firstRepaymentOn ?? null, takenOnOn,
        oldNumber: f.oldNumber ?? null, purpose: f.purpose ?? null, loanOfficerId: null,
        history: past.map((h) => ({ date: h.date, amount: Number(h.amount), reference: h.reference || null })) });
    } else {
      one.mutate({ memberId: f.memberId, productId: f.productId, openedOn: f.openedOn, takenOnOn,
        history: past.map((h) => ({ date: h.date, kind: h.kind ?? "Deposit", amount: Number(h.amount), reference: h.reference || null })) });
    }
  };
  const setRow = (i: number, p: Partial<Past>) => setHistory(history.map((h, j) => (j === i ? { ...h, ...p } : h)));
  const openSingle = (which: "loan" | "savings") => { one.reset(); setHistory([]); setSingle(which); };
  const reason = (r: TakeOnRow) => t(`mf.takeOnErrors.${r.error}`);

  return (
    <DynamicPage title={t("nav.mfTakeOn")} subtitle={t("mf.takeOnSubtitle")}
      actions={<>
        <button className="secondary" onClick={() => openSingle("loan")}>{t("mf.takeOnLoan")}</button>
        <button className="secondary" onClick={() => openSingle("savings")}>{t("mf.takeOnSavings")}</button>
      </>}>
      <MessageStrip tone="information">{t("mf.takeOnHint")}</MessageStrip>
      <section className="object-section">
        <h2>{t("mf.takeOnFile")}</h2>
        <div className="form-columns">
          <label>{t("mf.takeOnDate")}<span className="required" aria-hidden>*</span><DateField value={takenOnOn} onChange={(e) => setTakenOnOn(e.target.value)} required /></label>
          <label>{t("mf.takeOnWhat")}
            <select value={kind} onChange={(e) => { setKind(e.target.value as TakeOnKind); setPosted([]); }}>
              {(["loans", "savings", "shares"] as const).map((k) => <option key={k} value={k}>{t(`mf.takeOnKinds.${k}`)}</option>)}
            </select>
          </label>
          <label>{t("mf.chooseFile")}<input type="file" accept=".csv,text/csv,text/plain" onChange={(e) => {
            const f = e.target.files?.[0];
            if (f) void f.text().then((x) => { setText(x); setPosted([]); });
          }} /></label>
        </div>
        <p className="muted small">{t("mf.takeOnColumns", { required: TAKE_ON_COLUMNS[kind].required.join(", "), optional: TAKE_ON_COLUMNS[kind].optional.join(", ") })}</p>
        <label className="stacked">{t("mf.orPaste")}<textarea rows={6} value={text} onChange={(e) => { setText(e.target.value); setPosted([]); }} className="mono"
          placeholder={TAKE_ON_COLUMNS[kind].required.join(",")} style={{ display: "block", width: "100%", marginTop: 4 }} /></label>
        {file && file.missing.length > 0 && <MessageStrip tone="negative">{t("mf.missingColumns", { columns: file.missing.join(", ") })}</MessageStrip>}
        {file && file.rows.length > 0 && <>
          <table className="table responsive">
            <thead><tr><th>#</th><th>{t("mf.member")}</th><th className="num">{t(kind === "shares" ? "mf.shares" : kind === "loans" ? "mf.principal" : "mf.balance")}</th><th /></tr></thead>
            <tbody>{file.rows.map((r) => (
              <tr key={r.line}>
                <td data-label="#">{r.line}</td>
                <td data-label={t("mf.member")}>{r.member}</td>
                <td data-label={t("fields.amount")} className="num">{r.body ? (kind === "shares" ? r.amount : formatMoney(r.amount)) : ""}</td>
                <td>{r.error ? <ObjectStatus tone="negative">{reason(r)}</ObjectStatus> : <ObjectStatus tone="positive">{t("mf.ready")}</ObjectStatus>}</td>
              </tr>
            ))}</tbody>
          </table>
          <p>
            <button onClick={() => void postAll()} disabled={posting || !good.length || !can(me, "microfinance.take-on.post")}>
              {t("mf.takeOnPost", { count: good.length, date: date(takenOnOn) })}</button>
          </p>
        </>}
        {posted.length > 0 && <>
          <MessageStrip tone={posted.every((p) => p.ok) ? "positive" : "critical"}>
            {t("mf.takeOnDone", { ok: posted.filter((p) => p.ok).length, failed: posted.filter((p) => !p.ok).length })}</MessageStrip>
          <table className="table responsive">
            <tbody>{posted.map((p) => (
              <tr key={p.line}>
                <td>{p.line}</td><td>{p.member}</td>
                <td>{p.ok ? (p.link ? (p.link.to === "loan"
                  ? <Link to="/savings-loans/loans/$id" params={{ id: p.link.id }}>{p.text}</Link>
                  : <Link to="/savings-loans/accounts/$id" params={{ id: p.link.id }}>{p.text}</Link>) : p.text)
                  : <span className="error">{p.text}</span>}</td>
              </tr>
            ))}</tbody>
          </table>
        </>}
      </section>
      <Dialog open={single !== null} wide title={single === "loan" ? t("mf.takeOnLoan") : t("mf.takeOnSavings")} onClose={() => setSingle(null)} footer={<>
        {one.isError && <span className="error">{one.error.message}</span>}
        <button type="submit" form="take-on-one" disabled={one.isPending}>{t("mf.takeOnOne", { date: date(takenOnOn) })}</button>
        <button className="secondary" onClick={() => setSingle(null)}>{t("common.cancel")}</button>
      </>}>
        <form id="take-on-one" className="form-columns" onSubmit={onSingle} key={single ?? "none"}>
          <label>{t("mf.member")}<span className="required" aria-hidden>*</span>
            <select name="memberId" required defaultValue=""><option value="">—</option>{members.data?.map((m) => <option key={m.id} value={m.id}>{m.number} · {m.fullName}</option>)}</select></label>
          <label>{t("mf.product")}<span className="required" aria-hidden>*</span>
            <select name="productId" required defaultValue=""><option value="">—</option>
              {(single === "loan" ? loanProducts.data : savingsProducts.data)?.filter((p) => p.isActive).map((p) => <option key={p.id} value={p.id}>{p.code} · {p.name}</option>)}</select></label>
          {single === "loan" ? <>
            <label>{t("mf.disbursedOn")}<span className="required" aria-hidden>*</span><DateField name="disbursedOn" required /></label>
            <label>{t("mf.principal")}<span className="required" aria-hidden>*</span><input type="number" name="principal" step="0.01" min="1" required /></label>
            <label>{t("mf.termMonths")}<span className="required" aria-hidden>*</span><input type="number" name="termMonths" min="1" required /></label>
            <label>{t("mf.annualRatePct")}<input type="number" name="annualRate" step="0.01" min="0" title={t("mf.rateHint")} /></label>
            <label>{t("mf.frequency")}<select name="frequency" defaultValue=""><option value="">{t("mf.asProduct")}</option>
              {FREQUENCIES.map((x) => <option key={x} value={x}>{t(`mf.frequencies.${x}`)}</option>)}</select></label>
            <label>{t("mf.firstRepayment")}<DateField name="firstRepaymentOn" /></label>
            <label>{t("mf.oldNumber")}<input name="oldNumber" /></label>
            <label>{t("mf.purpose")}<input name="purpose" /></label>
          </> : <label>{t("mf.openedOn")}<span className="required" aria-hidden>*</span><DateField name="openedOn" required /></label>}
        </form>
        <h3>{t(single === "loan" ? "mf.pastRepayments" : "mf.pastEntries")}</h3>
        {history.length > 0 && <table className="table">
          <thead><tr><th>{t("fleet.date")}</th>{single === "savings" && <th>{t("mf.entry")}</th>}<th className="num">{t("fields.amount")}</th><th>{t("mf.reference")}</th><th /></tr></thead>
          <tbody>{history.map((h, i) => (
            <tr key={i}>
              <td><DateField value={h.date} onChange={(e) => setRow(i, { date: e.target.value })} max={takenOnOn} /></td>
              {single === "savings" && <td><select value={h.kind ?? "Deposit"} onChange={(e) => setRow(i, { kind: e.target.value as Past["kind"] })} aria-label={t("mf.entry")}>
                <option value="Deposit">{t("mf.txn.Deposit")}</option><option value="Withdrawal">{t("mf.txn.Withdrawal")}</option></select></td>}
              <td className="num"><input type="number" step="0.01" min="0.01" value={h.amount} onChange={(e) => setRow(i, { amount: e.target.value })} aria-label={t("fields.amount")} /></td>
              <td><input value={h.reference} onChange={(e) => setRow(i, { reference: e.target.value })} aria-label={t("mf.reference")} /></td>
              <td><button type="button" className="secondary small" onClick={() => setHistory(history.filter((_, j) => j !== i))}>{t("ui.remove")}</button></td>
            </tr>
          ))}</tbody>
        </table>}
        <button type="button" className="secondary" onClick={() => setHistory([...history, { date: "", amount: "", reference: "" }])}>{t("mf.addLine")}</button>
        <p className="muted small">{t(single === "loan" ? "mf.pastRepaymentsHint" : "mf.pastEntriesHint", { date: date(takenOnOn) })}</p>
      </Dialog>
    </DynamicPage>
  );
}

/** Members' shares: who holds how many, buying and redeeming them at the counter, and every share entry. */
export function Shares() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [dealing, setDealing] = useState<"Purchase" | "Redemption" | null>(null);
  const [search, setSearch] = useState("");
  const members = useMembers("Active");
  const shares = useQuery({ queryKey: ["mf-shares", company?.id], queryFn: () => api<SharesDto>(`/api/microfinance/shares?companyId=${company!.id}`), enabled: !!company });
  const entries = useQuery({ queryKey: ["mf-share-transactions", company?.id],
    queryFn: () => api<ShareTransactionDto[]>(`/api/microfinance/share-transactions?companyId=${company!.id}`), enabled: !!company });
  const done = () => { invalidateMicrofinance(queryClient); setDealing(null); };
  const deal = useMutation({ mutationFn: (body: object) => post<ShareTransactionDto>("/api/microfinance/share-transactions", body), onSuccess: done });
  const cancel = useMutation({ mutationFn: (id: string) => post<ShareTransactionDto>(`/api/microfinance/share-transactions/${id}/cancel`), onSuccess: done });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const s = shares.data;
  const mayDeal = can(me, "microfinance.shares.transact");
  const holders = (s?.holders ?? []).filter((h) => !search.trim() || [h.memberName, h.memberNumber].some((x) => x.toLowerCase().includes(search.trim().toLowerCase())));
  const latest = new Map<string, string>();
  for (const x of entries.data ?? []) if (x.status === "Submitted" && !latest.has(x.memberId)) latest.set(x.memberId, x.id); // newest first

  return (
    <>
      <ListReport
        title={t("nav.mfShares")}
        filters={<FilterBar><FilterField label={t("ui.search")}><input type="search" value={search} onChange={(e) => setSearch(e.target.value)} /></FilterField></FilterBar>}
        messages={<>
          {s && <MessageStrip tone="information">{t("mf.sharesTotals", { members: s.members, shares: s.shares, capital: formatMoney(s.capital), value: formatMoney(s.shareValue),
            minimum: s.minimumShares })}</MessageStrip>}
          {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
        </>}
        tableTitle={t("mf.shareholders")}
        count={holders.length}
        toolbar={mayDeal && <>
          <button onClick={() => { deal.reset(); setDealing("Purchase"); }}>{t("mf.buyShares")}</button>
          <button className="secondary" onClick={() => { deal.reset(); setDealing("Redemption"); }}>{t("mf.redeemShares")}</button>
        </>}
      >
        {holders.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("mf.member")}</th><th>{t("mf.branch")}</th><th className="num">{t("mf.shares")}</th><th className="num">{t("mf.value")}</th></tr></thead>
            <tbody>{holders.map((h) => (
              <tr key={h.memberId} className="navigable" onClick={() => void navigate({ to: "/savings-loans/members/$id", params: { id: h.memberId } })}>
                <td data-label={t("mf.member")} className="strong">{h.memberName}<div className="muted small">{h.memberNumber}{h.status === "Exited" && ` · ${t("mf.memberStatus.Exited")}`}</div></td>
                <td data-label={t("mf.branch")}>{h.branchName}</td>
                <td data-label={t("mf.shares")} className="num">{h.shares}</td>
                <td data-label={t("mf.value")} className="num strong">{formatMoney(h.value)}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{shares.isPending ? t("common.loading") : t("mf.noShareholders")}</div>}
      </ListReport>
      <section className="object-section">
        <h2>{t("mf.shareEntries")}</h2>
        {entries.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fleet.date")}</th><th>{t("fields.number")}</th><th>{t("mf.member")}</th><th>{t("mf.entry")}</th><th className="num">{t("mf.shares")}</th>
              <th className="num">{t("fields.amount")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{entries.data.map((x) => (
              <tr key={x.id} className={x.status === "Cancelled" ? "muted" : undefined}>
                <td data-label={t("fleet.date")}>{date(x.date)}</td>
                <td data-label={t("fields.number")} className="mono">{x.number}</td>
                <td data-label={t("mf.member")}>{x.memberName}<div className="muted small">{x.memberNumber}</div></td>
                <td data-label={t("mf.entry")}>{t(`mf.shareKinds.${x.kind}`)}{x.takenOn && ` · ${t("mf.oldSystem")}`}{x.reference && <div className="muted small">{x.reference}</div>}</td>
                <td data-label={t("mf.shares")} className="num">{x.kind === "Redemption" ? -x.shares : x.shares}</td>
                <td data-label={t("fields.amount")} className="num">{formatMoney(x.amount)}<div className="muted small">{x.cashAccountCode}</div></td>
                <td data-label={t("fields.status")}><ObjectStatus tone={x.status === "Submitted" ? "positive" : "negative"}>{t(`status.${x.status}`)}</ObjectStatus></td>
                <td>{latest.get(x.memberId) === x.id && mayDeal && <button className="secondary small" data-confirm={t("ui.confirmCancel")} onClick={() => cancel.mutate(x.id)}
                  disabled={cancel.isPending}>{t("common.cancel")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("common.empty")}</div>}
      </section>
      <Dialog open={dealing !== null} title={dealing === "Redemption" ? t("mf.redeemShares") : t("mf.buyShares")} onClose={() => setDealing(null)} footer={<>
        {deal.isError && <span className="error">{deal.error.message}</span>}
        <button type="submit" form="share-form" disabled={deal.isPending}>{t("common.save")}</button>
        <button className="secondary" onClick={() => setDealing(null)}>{t("common.cancel")}</button>
      </>}>
        <form id="share-form" className="form-columns" key={dealing ?? "none"} onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          deal.mutate({ memberId: f.memberId, kind: dealing, date: f.date, shares: Number(f.shares), cashAccountCode: f.cashAccountCode ?? null, reference: f.reference ?? null });
        }}>
          <label>{t("mf.member")}<span className="required" aria-hidden>*</span>
            <select name="memberId" required defaultValue="">
              <option value="">—</option>{members.data?.filter((m) => dealing !== "Redemption" || m.shares > 0).map((m) => <option key={m.id} value={m.id}>
                {m.number} · {m.fullName}{m.shares ? ` · ${t("mf.sharesCount", { count: m.shares })}` : ""}</option>)}
            </select></label>
          <label>{t("fleet.date")}<span className="required" aria-hidden>*</span><DateField name="date" required defaultValue={todayIso()} /></label>
          <label>{t("mf.shares")}<span className="required" aria-hidden>*</span><input type="number" name="shares" min="1" step="1" required autoFocus /></label>
          <label>{t(dealing === "Redemption" ? "mf.paidFrom" : "mf.receivedInto")}<AccountPicker name="cashAccountCode" kind="paidFrom" placeholder="1110" /></label>
          <label className="wide">{t("mf.reference")}<input name="reference" placeholder={t("mf.referenceHint")} /></label>
        </form>
        {s && <p className="muted small">{t("mf.shareDealHint", { value: formatMoney(s.shareValue), minimum: s.minimumShares })}</p>}
      </Dialog>
    </>
  );
}

/**
 * The dividend the general assembly declares on members' shares: shared out by shares held day by day over the year, less withholding tax, and credited
 * to each member's savings (an account opened where a member has none). Cancelled whole, the latest run only.
 */
export function Dividends() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const savings = useSavingsProducts();
  const [shown, setShown] = useState<string | null>(null);
  const [query, setQuery] = useState<{ from: string; to: string; paidOn: string; declared: string; savingsProductId: string; reference: string } | null>(null);
  const settings = useQuery({ queryKey: ["mf-settings", company?.id], queryFn: () => api<MicrofinanceSettingsDto>(`/api/microfinance/settings?companyId=${company!.id}`),
    enabled: !!company && can(me, "microfinance.settings.edit") });
  const runs = useQuery({ queryKey: ["mf-dividend-runs", company?.id], queryFn: () => api<DividendRunDto[]>(`/api/microfinance/dividend-runs?companyId=${company!.id}`), enabled: !!company });
  const preview = useQuery({
    queryKey: ["mf-dividend-preview", company?.id, query],
    queryFn: () => api<DividendRunDto>(`/api/microfinance/dividend-runs/preview?companyId=${company!.id}&from=${query!.from}&to=${query!.to}&paidOn=${query!.paidOn}`
      + `&declared=${query!.declared}&savingsProductId=${query!.savingsProductId}`),
    enabled: !!company && !!query, retry: false,
  });
  const detail = useQuery({ queryKey: ["mf-dividend-run", shown], queryFn: () => api<DividendRunDto>(`/api/microfinance/dividend-runs/${shown}`), enabled: !!shown });
  const run = useMutation({ mutationFn: () => post<DividendRunDto>("/api/microfinance/dividend-runs", { companyId: company!.id, ...query, declared: Number(query!.declared) }),
    onSuccess: () => { invalidateMicrofinance(queryClient); setQuery(null); } });
  const cancel = useMutation({ mutationFn: (id: string) => post<DividendRunDto>(`/api/microfinance/dividend-runs/${id}/cancel`), onSuccess: () => invalidateMicrofinance(queryClient) });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const mayPost = can(me, "microfinance.dividends.post");
  const voluntary = savings.data?.filter((p) => p.kind === "Voluntary" && p.isActive) ?? [];
  const last = runs.data?.find((r) => r.status === "Submitted");
  const nextFrom = last ? addDay(last.to) : "";

  return (
    <DynamicPage title={t("nav.mfDividends")} subtitle={t("mf.dividendsSubtitle", { rate: pct(settings.data?.dividendTaxRate ?? 0.1) })}>
      <section className="object-section">
        <h2>{t("mf.declareDividend")}</h2>
        <form className="form-columns" onSubmit={(e) => {
          e.preventDefault();
          const f = fieldsOf(e.currentTarget);
          run.reset();
          setQuery({ from: f.from!, to: f.to!, paidOn: f.paidOn!, declared: f.declared!, savingsProductId: f.savingsProductId!, reference: f.reference! });
        }}>
          <label>{t("mf.periodFrom")}<span className="required" aria-hidden>*</span><DateField name="from" required defaultValue={nextFrom} key={nextFrom} /></label>
          <label>{t("mf.periodTo")}<span className="required" aria-hidden>*</span><DateField name="to" required /></label>
          <label>{t("mf.paidOn")}<span className="required" aria-hidden>*</span><DateField name="paidOn" required defaultValue={todayIso()} /></label>
          <label>{t("mf.declared")}<span className="required" aria-hidden>*</span><input type="number" name="declared" step="0.01" min="0.01" required title={t("mf.declaredHint")} /></label>
          <label>{t("mf.creditTo")}<span className="required" aria-hidden>*</span>
            <select name="savingsProductId" required defaultValue={voluntary[0]?.id ?? ""} key={voluntary[0]?.id}>
              {voluntary.map((p) => <option key={p.id} value={p.id}>{p.code} · {p.name}</option>)}</select></label>
          <label>{t("mf.decision")}<span className="required" aria-hidden>*</span><input name="reference" required placeholder={t("mf.gaDecisionHint")} /></label>
          <div className="wide"><button type="submit" className="secondary">{t("mf.preview")}</button></div>
        </form>
        {preview.isError && <MessageStrip tone="negative">{preview.error.message}</MessageStrip>}
        {run.isError && <MessageStrip tone="negative">{run.error.message}</MessageStrip>}
        {query && preview.data && <>
          <MessageStrip tone="information">{t("mf.dividendPreview", { members: preview.data.lines.length, gross: formatMoney(preview.data.gross), tax: formatMoney(preview.data.tax),
            net: formatMoney(preview.data.net), from: date(preview.data.from), to: date(preview.data.to) })}</MessageStrip>
          <DividendLines lines={preview.data.lines} />
          {mayPost && <p><button onClick={() => run.mutate()} disabled={run.isPending || !preview.data.lines.length}>{t("mf.postDividend", { net: formatMoney(preview.data.net) })}</button></p>}
        </>}
      </section>
      <section className="object-section">
        <h2>{t("mf.dividendRuns")}</h2>
        {cancel.isError && <MessageStrip tone="negative">{cancel.error.message}</MessageStrip>}
        {runs.data?.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fields.number")}</th><th>{t("mf.period")}</th><th>{t("mf.paidOn")}</th><th className="num">{t("mf.declared")}</th><th className="num">{t("mf.tax")}</th>
              <th className="num">{t("mf.net")}</th><th className="num">{t("mf.members")}</th><th>{t("fields.status")}</th><th /></tr></thead>
            <tbody>{runs.data.map((r) => (
              <tr key={r.id} className={r.status === "Cancelled" ? "muted navigable" : "navigable"} onClick={() => setShown(r.id!)}>
                <td data-label={t("fields.number")} className="mono">{r.number}<div className="muted small">{r.reference}</div></td>
                <td data-label={t("mf.period")}>{date(r.from)} – {date(r.to)}</td>
                <td data-label={t("mf.paidOn")}>{date(r.paidOn)}</td>
                <td data-label={t("mf.declared")} className="num">{formatMoney(r.gross)}</td>
                <td data-label={t("mf.tax")} className="num">{formatMoney(r.tax)}</td>
                <td data-label={t("mf.net")} className="num strong">{formatMoney(r.net)}</td>
                <td data-label={t("mf.members")} className="num">{r.members}</td>
                <td data-label={t("fields.status")}><ObjectStatus tone={r.status === "Submitted" ? "positive" : "negative"}>{t(`status.${r.status}`)}</ObjectStatus></td>
                <td>{r.id === last?.id && mayPost && <button className="secondary small" data-confirm={t("mf.confirmCancelDividend")}
                  onClick={(e) => { e.stopPropagation(); cancel.mutate(r.id!); }} disabled={cancel.isPending}>{t("common.cancel")}</button>}</td>
              </tr>
            ))}</tbody>
          </table>
        ) : <div className="empty">{t("mf.noDividends")}</div>}
        <p className="muted small">{t("mf.dividendsHint")}</p>
      </section>
      <Dialog open={!!shown} wide title={detail.data?.number ?? ""} onClose={() => setShown(null)}>
        {detail.data && <DividendLines lines={detail.data.lines} />}
      </Dialog>
    </DynamicPage>
  );
}

function DividendLines({ lines }: { lines: DividendRunDto["lines"] }) {
  const { t } = useTranslation();
  return lines.length ? (
    <table className="table responsive">
      <thead><tr><th>{t("mf.member")}</th><th className="num">{t("mf.averageShares")}</th><th className="num">{t("mf.gross")}</th><th className="num">{t("mf.tax")}</th>
        <th className="num">{t("mf.net")}</th></tr></thead>
      <tbody>{lines.map((l) => (
        <tr key={l.memberId}>
          <td data-label={t("mf.member")}>{l.memberName}<div className="muted small">{l.memberNumber}</div></td>
          <td data-label={t("mf.averageShares")} className="num">{l.averageShares.toLocaleString("en-US", { maximumFractionDigits: 2 })}</td>
          <td data-label={t("mf.gross")} className="num">{formatMoney(l.gross)}</td>
          <td data-label={t("mf.tax")} className="num">{formatMoney(l.tax)}</td>
          <td data-label={t("mf.net")} className="num strong">{formatMoney(l.net)}</td>
        </tr>
      ))}</tbody>
    </table>
  ) : <div className="empty">{t("mf.noShareholders")}</div>;
}

const KIND_TONE = { DueSoon: "information", Overdue: "critical", LongOverdue: "negative" } as const;
const STATUS_TONE = { Sent: "positive", Failed: "negative", NotSent: "neutral" } as const;

/** Text-message reminders to borrowers: a few days before an instalment falls due, the day after it is missed, and a week after; sent every morning. */
export function Reminders() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const [from, setFrom] = useState(addDays(todayIso(), -30));
  const [to, setTo] = useState(todayIso());
  const [lastRun, setLastRun] = useState<ReminderRunDto | null>(null);
  const list = useQuery({ queryKey: ["mf-sms", company?.id, from, to], queryFn: () => api<SmsMessageDto[]>(`/api/microfinance/sms-messages?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company });
  const settings = useQuery({ queryKey: ["mf-settings", company?.id], queryFn: () => api<MicrofinanceSettingsDto>(`/api/microfinance/settings?companyId=${company!.id}`),
    enabled: !!company && can(me, "microfinance.settings.edit") });
  const send = useMutation({ mutationFn: () => post<ReminderRunDto>("/api/microfinance/reminders/send", { companyId: company!.id }),
    onSuccess: (r) => { setLastRun(r); void queryClient.invalidateQueries({ queryKey: ["mf-sms"] }); } });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const date = (iso: string) => formatDate(iso, me.calendar, i18n.language === "am");
  const rows = list.data ?? [];
  const s = settings.data;

  return (
    <ListReport
      title={t("nav.mfReminders")}
      filters={<FilterBar>
        <FilterField label={t("mf.periodFrom")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
        <FilterField label={t("mf.periodTo")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
      </FilterBar>}
      messages={<>
        {s && !s.smsGateway && <MessageStrip tone="critical">{t("mf.noGateway")}</MessageStrip>}
        {s && !s.remindersEnabled && <MessageStrip tone="information">{t("mf.remindersOff")} {<Link to="/savings-loans/settings">{t("nav.mfSettings")}</Link>}</MessageStrip>}
        {send.isError && <MessageStrip tone="negative">{send.error.message}</MessageStrip>}
        {lastRun && <MessageStrip tone={lastRun.failed ? "critical" : "positive"}>{t("mf.remindersRun", { sent: lastRun.sent, failed: lastRun.failed, notSent: lastRun.notSent,
          noPhone: lastRun.noPhone })}</MessageStrip>}
      </>}
      tableTitle={t("mf.messages")}
      count={rows.length}
      toolbar={can(me, "microfinance.reminders.send") && <button onClick={() => send.mutate()} disabled={send.isPending}>{t("mf.sendNow")}</button>}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("mf.sentAt")}</th><th>{t("mf.member")}</th><th>{t("fields.number")}</th><th>{t("mf.reminderKind")}</th><th>{t("mf.message")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((m) => (
            <tr key={m.id}>
              <td data-label={t("mf.sentAt")}>{m.sentAt ? new Date(m.sentAt).toLocaleString(i18n.language === "am" ? "am-ET" : "en-GB", { dateStyle: "short", timeStyle: "short" }) : "—"}</td>
              <td data-label={t("mf.member")} className="strong">{m.memberName}<div className="muted small mono">+{m.phone}</div></td>
              <td data-label={t("fields.number")}><Link to="/savings-loans/loans/$id" params={{ id: m.loanId }} className="mono">{m.loanNumber}</Link>
                <div className="muted small">#{m.installmentNumber} · {date(m.dueOn)} · {formatMoney(m.amount)}</div></td>
              <td data-label={t("mf.reminderKind")}><ObjectStatus tone={KIND_TONE[m.kind]}>{t(`mf.reminderKinds.${m.kind}`)}</ObjectStatus></td>
              <td data-label={t("mf.message")} className="small" lang={m.language}>{m.text}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={STATUS_TONE[m.status]}>{t(`mf.smsStatus.${m.status}`)}</ObjectStatus>
                {m.error && <div className="muted small">{m.error}</div>}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{list.isPending ? t("common.loading") : t("mf.noMessages")}</div>}
    </ListReport>
  );
}

function addDays(iso: string, days: number) {
  const d = new Date(`${iso}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

const addDay = (iso: string) => addDays(iso, 1);
