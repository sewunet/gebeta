import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, useNavigate } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { ChevronRight, CircleAlert, CircleCheck, Star } from "lucide-react";
import { APPS, GROUPS, fitsCompany, type AppEntry } from "../app/apps";
import { useSession } from "../app/context";
import { api } from "../lib/api";
import { formatEthiopian, formatMoney, toEthiopian, todayIso } from "../lib/ethiopian";
import { can, type AgeingReportDto, type StockBalanceDto, type VatReportDto } from "../lib/types";
import { favourites, recentVisits, setFavourites } from "../lib/visits";
import { Dialog, MessageStrip, Tile } from "../ui/fiori";
import { useWaiting } from "./home/useWaiting";
import { SHOWN } from "./home/waiting";
import { monthRange, currentMonth } from "./payroll/month";

/** Someone with this many screens or fewer (an employee's own pages, a cashier) sees them all as tiles instead of choosing favourites. */
const ALL_SHOWN = 12;

/** The home page: what waits for the reader, the figures of the company, their favourite screens and the last pages they opened. The menu lists every screen. */
export function Home() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const { me, modules, company } = useSession();
  const am = i18n.language === "am";
  const today = todayIso();
  const e = toEthiopian(today);
  const fiscalYear = e.month >= 11 ? e.year + 1 : e.year;
  const apps = APPS.filter((a) => (!a.module || modules.some((m) => m.id === a.module)) && can(me, a.permission) && fitsCompany(a, company));
  const few = apps.length <= ALL_SHOWN;
  const [chosen, setChosen] = useState(() => favourites(me.username));
  const [choosing, setChoosing] = useState(false);
  const shown = few ? apps : chosen.map((id) => apps.find((a) => a.id === id)).filter((a): a is AppEntry => !!a);
  const choose = (id: string) => {
    const next = chosen.includes(id) ? chosen.filter((x) => x !== id) : [...chosen, id];
    setChosen(next);
    setFavourites(me.username, next);
  };
  const recent = company ? recentVisits(me.username, company.id).map((v) => {
    const app = apps.filter((a) => v.path === a.path || v.path.startsWith(`${a.path}/`)).sort((a, b) => b.path.length - a.path.length)[0];
    return app && { path: v.path, label: v.title ?? t(app.title), hint: v.title ? t(app.title) : t(`nav.${app.group}`) }; // no app: a page they may no longer open
  }).filter((v) => !!v) : [];

  return (
    <div className="launchpad">
      <div className="launchpad-head">
        <h1>{t("dashboard.welcome", { name: me.fullName ?? me.username })}</h1>
        <p className="muted">
          {formatEthiopian(today, am)} · {t("dashboard.fiscalYearValue", { year: fiscalYear })}{company ? ` · ${company.name}` : ""}
        </p>
      </div>

      <Waiting />
      <Figures />

      <section className="home-section">
        <div className="home-head"><h2>{t(few ? "home.screens" : "home.favourites")}</h2>
          {!few && <button type="button" className="link-button" onClick={() => setChoosing(true)}>{t("home.choose")}</button>}</div>
        {shown.length ? <div className="tiles">{shown.map((a) => (
          <Tile key={a.id} title={t(a.title)} subtitle={a.subtitle ? t(a.subtitle) : undefined} onOpen={() => void navigate({ to: a.path })} />))}</div>
          : <p className="muted home-hint"><Star size={16} aria-hidden /> {t("home.noFavourites")}</p>}
      </section>

      {recent.length > 0 && <section className="home-section">
        <div className="home-head"><h2>{t("home.recent")}</h2></div>
        <ul className="home-list recent">{recent.map((v) => (
          <li key={v.path}><Link to={v.path as never}><span>{v.label}</span><span className="muted small">{v.hint}</span></Link></li>))}</ul>
      </section>}

      <Dialog open={choosing} title={t("home.chooseTitle")} onClose={() => setChoosing(false)} footer={<button onClick={() => setChoosing(false)}>{t("common.close")}</button>}>
        {GROUPS.map((g) => ({ g, list: apps.filter((a) => a.group === g) })).filter((x) => x.list.length).map(({ g, list }) => (
          <fieldset key={g} className="favourite-group"><legend>{t(`nav.${g}`)}</legend>
            {list.map((a) => <label key={a.id} className="check"><input type="checkbox" checked={chosen.includes(a.id)} onChange={() => choose(a.id)} /> {t(a.title)}</label>)}
          </fieldset>))}
      </Dialog>
    </div>
  );
}

/** What waits for the reader, each record one click away. */
function Waiting() {
  const { t } = useTranslation();
  const { groups, loading, incomplete } = useWaiting();
  return (
    <section className="home-section" aria-busy={loading}>
      <div className="home-head"><h2>{t("home.waiting")}</h2></div>
      {incomplete && <MessageStrip tone="critical">{t("home.incomplete")}</MessageStrip>}
      {groups.length > 0 && <div className="waiting">{groups.map((g) => (
        <article key={g.id} className={`waiting-card ${g.urgent ? "urgent" : ""}`}>
          <h3><Link to={g.to as never} search={(g.search ?? {}) as never}>{g.urgent && <CircleAlert size={16} aria-hidden />}<span>{t(`home.groups.${g.id}`)}</span><span className="waiting-count">{g.count}</span></Link></h3>
          <ul className="home-list">{g.rows.map((r) => (
            <li key={r.key}><Link to={r.to as never} search={(r.search ?? {}) as never}><span>{r.label}</span>{r.hint && <span className="muted small">{r.hint}</span>}</Link></li>))}</ul>
          {g.count > SHOWN && <Link className="waiting-all" to={g.to as never} search={(g.search ?? {}) as never}>{t("home.all", { count: g.count })}<ChevronRight size={14} aria-hidden /></Link>}
        </article>))}</div>}
      {loading ? <p className="muted">{t("common.loading")}</p>
        : groups.length === 0 && !incomplete && <p className="muted home-hint"><CircleCheck size={16} aria-hidden /> {t("home.nothing")}</p>}
    </section>
  );
}

/** The company's figures of today, each opening the report behind it. */
function Figures() {
  const { t } = useTranslation();
  const { me, modules, company } = useSession();
  const today = todayIso();
  const month = monthRange(currentMonth());
  const id = company?.id;
  const on = (permission: string, module: string) => !!id && can(me, permission) && modules.some((m) => m.id === module);
  const books = on("accounting.reports.read", "accounting");
  const ageing = (kind: "Sales" | "Purchase") => `/api/accounting/reports/ageing?companyId=${id}&kind=${kind}&asOf=${today}`;
  // The same keys as "waiting for you": asked for once.
  const receivables = useQuery({ queryKey: ["waiting", ageing("Sales")], enabled: books, staleTime: 60_000, queryFn: () => api<AgeingReportDto>(ageing("Sales")) });
  const payables = useQuery({ queryKey: ["waiting", ageing("Purchase")], enabled: books, staleTime: 60_000, queryFn: () => api<AgeingReportDto>(ageing("Purchase")) });
  const vat = useQuery({ queryKey: ["tax-reports", "vat", id, currentMonth()], enabled: books,
    queryFn: () => api<VatReportDto>(`/api/accounting/reports/vat?companyId=${id}&from=${month.start}&to=${month.end}`) });
  const stock = useQuery({ queryKey: ["stock-balance", id, today], enabled: on("stock.reports.read", "stock"),
    queryFn: () => api<StockBalanceDto>(`/api/stock/reports/balance?companyId=${id}&asOf=${today}`) });
  const figures = [
    receivables.data && { label: t("home.owedToUs"), value: receivables.data.totals.total, to: "/accounting/ageing" },
    payables.data && { label: t("home.weOwe"), value: payables.data.totals.total, to: "/accounting/ageing", search: { list: "tab=1" } },
    vat.data && { label: t(vat.data.netPayable >= 0 ? "home.vatToPay" : "home.vatCredit"), value: Math.abs(vat.data.netPayable), to: "/accounting/tax" },
    stock.data && { label: t("home.stockValue"), value: stock.data.totalValue, to: "/stock/balance" },
  ].filter((f) => !!f);
  if (!figures.length) return null;
  return (
    <section className="home-section">
      <div className="home-head"><h2>{t("home.figures")}</h2></div>
      <div className="figures">{figures.map((f) => (
        <Link key={f.label} className="figure" to={f.to as never} search={("search" in f ? f.search : {}) as never}><span className="muted small">{f.label}</span><strong>{formatMoney(f.value)}</strong></Link>))}</div>
    </section>
  );
}
