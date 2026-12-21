import { useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { MONTHS_AM, MONTHS_EN, fiscalYearOf, formatMoney, todayIso } from "../../lib/ethiopian";
import type { PurchaseAnalysisDto, SalesAnalysisDto } from "../../lib/types";
import { DynamicPage, FilterBar, FilterField, MessageStrip } from "../../ui/fiori";
import { DateField } from "../../app/DateField";

const pct = (part: number, whole: number) => (whole ? `${Math.round((part / whole) * 1000) / 10}%` : "—");

function Kpi({ label, value, sub }: { label: string; value: ReactNode; sub?: ReactNode }) {
  return <div className="kpi"><div className="kpi-label">{label}</div><div className="kpi-value">{value}</div>{sub && <div className="muted small">{sub}</div>}</div>;
}

function Period({ from, to, setFrom, setTo }: { from: string; to: string; setFrom: (v: string) => void; setTo: (v: string) => void }) {
  const { t } = useTranslation();
  return (
    <FilterBar>
      <FilterField label={t("periods.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
      <FilterField label={t("periods.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
    </FilterBar>
  );
}

function usePeriod() {
  const fy = fiscalYearOf(todayIso());
  const [from, setFrom] = useState(fy.from);
  const [to, setTo] = useState(todayIso());
  return { from, to, setFrom, setTo };
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return <section className="table-card"><div className="table-toolbar"><h2>{title}</h2></div>{children}</section>;
}

/** Sales analysis: what was ordered, delivered and invoiced, by customer, item and Ethiopian month, and how quotations convert. */
export function SalesAnalysis() {
  const { t, i18n } = useTranslation();
  const { company } = useSession();
  const p = usePeriod();
  const months = i18n.language === "am" ? MONTHS_AM : MONTHS_EN;
  const q = useQuery({ queryKey: ["sales-analysis", company?.id, p.from, p.to], queryFn: () => api<SalesAnalysisDto>(`/api/selling/analysis?companyId=${company!.id}&from=${p.from}&to=${p.to}`),
    enabled: !!company && p.from <= p.to });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const a = q.data;
  return (
    <DynamicPage title={t("nav.salesAnalysis")} header={<>
      <Period {...p} />
      {a && <div className="kpis kpis-gap" style={{ marginTop: 12 }}>
        <Kpi label={t("analysis.ordered")} value={formatMoney(a.netOrdered)} sub={t("analysis.orders", { count: a.orders, avg: formatMoney(a.averageOrder) })} />
        <Kpi label={t("analysis.delivered")} value={formatMoney(a.delivered)} sub={pct(a.delivered, a.netOrdered)} />
        <Kpi label={t("analysis.invoiced")} value={formatMoney(a.invoiced)} sub={pct(a.invoiced, a.netOrdered)} />
        <Kpi label={t("analysis.toDeliver")} value={formatMoney(a.toDeliver)} />
        <Kpi label={t("analysis.discounts")} value={formatMoney(a.discounts)} sub={pct(a.discounts, a.netOrdered + a.discounts)} />
        <Kpi label={t("analysis.quotations")} value={pct(a.quotationsWon, a.quotationsWon + a.quotationsLost)} sub={t("analysis.won", { won: a.quotationsWon, sent: a.quotationsSent, value: formatMoney(a.wonValue) })} />
      </div>}
    </>}>
      {q.isError && <MessageStrip tone="negative">{q.error.message}</MessageStrip>}
      {a && <>
        <Section title={t("analysis.byCustomer")}>
          <table className="table responsive">
            <thead><tr><th>#</th><th>{t("inv.customer")}</th><th className="num">{t("analysis.ordersCol")}</th><th className="num">{t("inv.net")}</th><th className="num">{t("analysis.share")}</th></tr></thead>
            <tbody>{a.byCustomer.map((r, i) => <tr key={r.id}><td>{i + 1}</td><td data-label={t("inv.customer")}>{r.name}</td><td className="num">{r.orders}</td>
              <td className="num">{formatMoney(r.amount)}</td><td className="num">{pct(r.amount, a.netOrdered)}</td></tr>)}</tbody>
          </table>
        </Section>
        <Section title={t("analysis.byItem")}>
          <table className="table responsive">
            <thead><tr><th>#</th><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("analysis.avgRate")}</th><th className="num">{t("inv.net")}</th><th className="num">{t("analysis.share")}</th></tr></thead>
            <tbody>{a.byItem.map((r, i) => <tr key={r.id}><td>{i + 1}</td><td data-label={t("nav.items")}><span className="mono">{r.code}</span> · {r.name}</td><td className="num">{r.qty}</td>
              <td className="num">{formatMoney(r.qty ? r.amount / r.qty : 0)}</td><td className="num">{formatMoney(r.amount)}</td><td className="num">{pct(r.amount, a.netOrdered)}</td></tr>)}</tbody>
          </table>
        </Section>
        <Section title={t("analysis.byMonth")}>
          <table className="table responsive">
            <thead><tr><th>{t("analysis.month")}</th><th className="num">{t("analysis.ordersCol")}</th><th className="num">{t("inv.net")}</th></tr></thead>
            <tbody>{a.byMonth.map((m) => <tr key={`${m.ethiopianYear}-${m.ethiopianMonth}`}><td>{months[m.ethiopianMonth - 1]} {m.ethiopianYear}</td><td className="num">{m.orders}</td><td className="num">{formatMoney(m.amount)}</td></tr>)}</tbody>
          </table>
        </Section>
        {a.lostReasons.length > 0 && <Section title={t("analysis.lostReasons")}>
          <table className="table"><tbody>{a.lostReasons.map((r) => <tr key={r.reason}><td>{r.reason}</td><td className="num">{r.count}</td></tr>)}</tbody></table>
        </Section>}
      </>}
    </DynamicPage>
  );
}

/** Purchase analysis: what was ordered and received, late orders, approvals, quotation savings, by supplier, item and Ethiopian month. */
export function PurchaseAnalysis() {
  const { t, i18n } = useTranslation();
  const { company } = useSession();
  const p = usePeriod();
  const months = i18n.language === "am" ? MONTHS_AM : MONTHS_EN;
  const q = useQuery({ queryKey: ["purchase-analysis", company?.id, p.from, p.to], queryFn: () => api<PurchaseAnalysisDto>(`/api/buying/analysis?companyId=${company!.id}&from=${p.from}&to=${p.to}`),
    enabled: !!company && p.from <= p.to });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const a = q.data;
  return (
    <DynamicPage title={t("nav.purchaseAnalysis")} header={<>
      <Period {...p} />
      {a && <div className="kpis kpis-gap" style={{ marginTop: 12 }}>
        <Kpi label={t("analysis.ordered")} value={formatMoney(a.netOrdered)} sub={t("analysis.ordersOnly", { count: a.orders })} />
        <Kpi label={t("analysis.received")} value={formatMoney(a.received)} sub={pct(a.received, a.netOrdered)} />
        <Kpi label={t("analysis.late")} value={a.lateOrders} sub={formatMoney(a.lateValue)} />
        <Kpi label={t("analysis.awaitingApproval")} value={a.awaitingApproval} sub={t("analysis.approved", { count: a.approved })} />
        <Kpi label={t("analysis.savings")} value={formatMoney(a.quotationSavings)} sub={t("analysis.rfqs", { count: a.rfqsAwarded, fewer: a.awardsWithFewerQuotes })} />
        <Kpi label={t("analysis.howBought")} value={pct(a.fromQuotations + a.fromAgreements, a.orders)} sub={t("analysis.howBoughtSub", { rfq: a.fromQuotations, agr: a.fromAgreements })} />
      </div>}
    </>}>
      {q.isError && <MessageStrip tone="negative">{q.error.message}</MessageStrip>}
      {a && <>
        <Section title={t("analysis.bySupplier")}>
          <table className="table responsive">
            <thead><tr><th>#</th><th>{t("inv.supplier")}</th><th className="num">{t("analysis.ordersCol")}</th><th className="num">{t("inv.net")}</th><th className="num">{t("analysis.share")}</th><th className="num">{t("analysis.lateCol")}</th></tr></thead>
            <tbody>{a.bySupplier.map((r, i) => <tr key={r.supplierId}><td>{i + 1}</td><td data-label={t("inv.supplier")}>{r.supplierName}</td><td className="num">{r.orders}</td>
              <td className="num">{formatMoney(r.amount)}</td><td className="num">{pct(r.amount, a.netOrdered)}</td><td className={`num ${r.lateOrders ? "neg" : ""}`}>{r.lateOrders || "—"}</td></tr>)}</tbody>
          </table>
        </Section>
        <Section title={t("analysis.byItem")}>
          <table className="table responsive">
            <thead><tr><th>#</th><th>{t("nav.items")}</th><th className="num">{t("stock.qty")}</th><th className="num">{t("analysis.rateRange")}</th><th className="num">{t("inv.net")}</th></tr></thead>
            <tbody>{a.byItem.map((r, i) => <tr key={r.itemId}><td>{i + 1}</td><td data-label={t("nav.items")}><span className="mono">{r.itemCode}</span> · {r.itemName}</td><td className="num">{r.qty}</td>
              <td className={`num ${r.highestRate > r.lowestRate * 1.2 ? "neg" : ""}`}>{formatMoney(r.lowestRate)}{r.highestRate !== r.lowestRate && <> – {formatMoney(r.highestRate)}</>}</td><td className="num">{formatMoney(r.amount)}</td></tr>)}</tbody>
          </table>
          <p className="muted small" style={{ padding: "0 16px 12px" }}>{t("analysis.rateRangeHint")}</p>
        </Section>
        <Section title={t("analysis.byMonth")}>
          <table className="table responsive">
            <thead><tr><th>{t("analysis.month")}</th><th className="num">{t("analysis.ordersCol")}</th><th className="num">{t("inv.net")}</th></tr></thead>
            <tbody>{a.byMonth.map((m) => <tr key={`${m.ethiopianYear}-${m.ethiopianMonth}`}><td>{months[m.ethiopianMonth - 1]} {m.ethiopianYear}</td><td className="num">{m.orders}</td><td className="num">{formatMoney(m.amount)}</td></tr>)}</tbody>
          </table>
        </Section>
      </>}
    </DynamicPage>
  );
}
