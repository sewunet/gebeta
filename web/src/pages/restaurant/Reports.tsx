import { useState, type ReactNode } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, download } from "../../lib/api";
import { formatDate } from "../../lib/ethiopian";
import type { DishSalesDto, OutletDto, SalesReportDto, SalesRowDto } from "../../lib/types";
import { MessageStrip, ObjectPage, ObjectStatus } from "../../ui/fiori";
import { birr, clock, useDishName } from "./outlet";
import { businessToday, hourLabel, monthLabel, periodOf, type Period } from "./report";

const PERIODS: Period[] = ["today", "week", "month", "lastMonth"];
const MOST = 100; // rows on the screen; the CSV file has them all

type Column<T> = { title: string; num?: boolean; cell: (row: T) => ReactNode };

/** What the restaurant sold, to whom and through whom, and what a manager should ask about. */
export function Reports() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const dishName = useDishName();
  const amharic = i18n.language === "am";
  const [outletId, setOutletId] = useState("");
  const [{ from, to }, setPeriod] = useState(() => periodOf("month", businessToday()));
  const [failed, setFailed] = useState<string>();
  const outlets = useQuery({ queryKey: ["outlets", company?.id], queryFn: () => api<OutletDto[]>(`/api/restaurant/outlets?companyId=${company!.id}`), enabled: !!company });
  const path = `/api/restaurant/reports/sales?companyId=${company?.id}&from=${from}&to=${to}${outletId ? `&outletId=${outletId}` : ""}`;
  const report = useQuery({ queryKey: ["restaurant-sales", company?.id, outletId, from, to], queryFn: () => api<SalesReportDto>(path), enabled: !!company && !!from && !!to, retry: false,
    placeholderData: keepPreviousData });
  if (!company || !me) return <p>{t("common.noCompany")}</p>;
  const r = report.isError ? undefined : report.data;
  const day = (iso: string) => formatDate(iso, me.calendar, amharic);
  const csv = (part: string) => <button type="button" className="secondary" onClick={() => { setFailed(undefined); download(`${path}&format=csv&part=${part}`, `restaurant-${part}-${from}-${to}.csv`).catch((e: Error) => setFailed(e.message)); }}>CSV</button>;
  const sales = (title: string, name: (x: SalesRowDto) => ReactNode): Column<SalesRowDto>[] => [
    { title, cell: name }, { title: t("rest.paidBills"), num: true, cell: (x) => x.bills }, { title: t("rest.soldNet"), num: true, cell: (x) => birr(x.net) },
    { title: t("rest.guestsPaid"), num: true, cell: (x) => birr(x.total) }];
  const dishes: Column<DishSalesDto>[] = [{ title: t("rest.dish"), cell: (d) => dishName(d) }, { title: t("rest.quantity"), num: true, cell: (d) => d.quantity }, { title: t("rest.soldNet"), num: true, cell: (d) => birr(d.net) }];
  const askAbout = r?.cancelled.filter((c) => c.afterBill).length ?? 0;
  return (
    <ObjectPage title={t("nav.restaurantReports")} subtitle={t("rest.reportsHint")}
      filters={<div className="rest-bar">
        {(outlets.data?.length ?? 0) > 1 && <label>{t("rest.outlet")}<select value={outletId} onChange={(e) => setOutletId(e.target.value)}>
          <option value="">{t("rest.allOutlets")}</option>{outlets.data?.map((o) => <option key={o.id} value={o.id}>{o.name}</option>)}</select></label>}
        <label>{t("periods.from")}<input type="date" value={from} max={to} onChange={(e) => setPeriod({ from: e.target.value, to })} /></label>
        <label>{t("periods.to")}<input type="date" value={to} min={from} onChange={(e) => setPeriod({ from, to: e.target.value })} /></label>
        {PERIODS.map((p) => <button key={p} type="button" className="secondary" onClick={() => setPeriod(periodOf(p, businessToday()))}>{t(`rest.period.${p}`)}</button>)}
      </div>}
      kpis={r && [{ label: t("rest.guestsPaid"), value: birr(r.totals.total) }, { label: t("rest.netSales"), value: birr(r.totals.net) }, { label: t("rest.account.serviceCharge"), value: birr(r.totals.serviceCharge) },
        { label: t("rest.tax"), value: birr(r.totals.tax) }, { label: t("rest.paidBills"), value: r.totals.bills }, { label: t("rest.perBill"), value: birr(r.totals.perBill) },
        { label: t("rest.guests"), value: r.totals.guests }, { label: t("rest.perGuest"), value: birr(r.totals.perGuest) },
        ...(r.totals.tableMinutes == null ? [] : [{ label: t("rest.tableTime"), value: t("rest.minutes", { count: r.totals.tableMinutes, minutes: r.totals.tableMinutes }) }])]}
      messages={<>
        {failed && <MessageStrip tone="negative">{failed}</MessageStrip>}
        {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
        {askAbout > 0 && <MessageStrip tone="critical">{t("rest.askAbout", { number: askAbout })}</MessageStrip>}
        {!!r?.unpaid.length && <MessageStrip tone="critical">{t("rest.unpaidOrders", { number: r.unpaid.length })}</MessageStrip>}
        {report.isPending && <p>{t("common.loading")}</p>}
      </>}
      sections={!r ? [] : [
        { id: "days", title: t("rest.byDay"), content: <>
          {r.months.length > 1 && <Rows rows={r.months} id={(x) => x.key} columns={sales(t("rest.month"), (x) => monthLabel(x.key, amharic))} />}
          <Rows rows={[...r.days].reverse()} id={(x) => x.key} columns={sales(t("rest.businessDay"), (x) => day(x.key))} action={csv("days")} /></> },
        { id: "dishes", title: t("rest.dishes"), content: <>
          <Rows rows={r.dishes} id={(x) => x.key} columns={[...dishes, { title: t("rest.share"), num: true, cell: (d) => (d.percent == null ? "—" : `${d.percent}%`) }]} action={csv("dishes")} />
          {r.addOns.length > 0 && <><h3>{t("rest.addOns")}</h3><Rows rows={r.addOns} id={(x) => x.key} columns={dishes} /></>}</> },
        { id: "when", title: t("rest.byHour"), content: <Rows rows={r.hours} id={(x) => x.key} columns={sales(t("rest.hourClock"), (x) => hourLabel(x.key))} /> },
        { id: "who", title: t("rest.byWaiter"), content: <Rows rows={r.waiters} id={(x) => x.key} columns={sales(t("rest.waiter"), (x) => x.name || "—")} action={csv("waiters")} /> },
        { id: "how", title: t("rest.byService"), content: <>
          <Rows rows={r.services} id={(x) => x.key} columns={sales(t("rest.services"), (x) => t(`rest.service.${x.key}`))} />
          {r.outlets.length > 1 && <Rows rows={r.outlets} id={(x) => x.key} columns={sales(t("rest.outlet"), (x) => x.name)} />}
          <Rows rows={r.payments} id={(x) => x.method} columns={[{ title: t("rest.payWith"), cell: (x) => t(`rest.method.${x.method}`) }, { title: t("rest.received"), num: true, cell: (x) => birr(x.amount) }]} /></> },
        { id: "cancelled", title: t("rest.cancelledDishes"), content: <Rows rows={[...r.cancelled].sort((a, b) => Number(b.afterBill) - Number(a.afterBill))} id={(x, i) => `${x.orderNumber}${i}`} action={csv("cancelled")} columns={[
          { title: t("rest.time"), cell: (c) => <>{day(c.businessDay)} {clock(c.at)}</> }, { title: t("rest.order"), cell: (c) => c.orderNumber }, { title: t("rest.dish"), cell: (c) => `${c.quantity} × ${dishName(c)}` },
          { title: t("rest.birr"), num: true, cell: (c) => birr(c.amount) }, { title: t("rest.reason"), cell: (c) => <>{c.reason} <small className="muted">{c.by}</small></> },
          { title: t("fields.status"), cell: (c) => <>{c.afterBill && <ObjectStatus tone="negative">{t("rest.afterBill")}</ObjectStatus>} {c.wasPrepared && <ObjectStatus tone="critical">{t("rest.wasCooked")}</ObjectStatus>}</> }]} /> },
        { id: "corrections", title: t("rest.corrections"), content: <>
          <p className="muted">{t("rest.discount")}: {birr(r.totals.discounts)} · {t("rest.refund")}: {birr(r.totals.refunds)}</p>
          <Rows rows={r.corrections} id={(x, i) => `${x.billNumber}${i}`} action={csv("corrections")} columns={[
            { title: t("rest.time"), cell: (c) => <>{day(c.businessDay)} {clock(c.at)}</> }, { title: t("rest.receipt"), cell: (c) => c.billNumber }, { title: t("fields.status"), cell: (c) => t(c.kind === "Refund" ? "rest.refund" : "rest.discount") },
            { title: t("rest.birr"), num: true, cell: (c) => birr(c.amount) }, { title: t("rest.reason"), cell: (c) => <>{c.reason} <small className="muted">{c.by}</small></> }]} /></> },
        { id: "unpaid", title: t("rest.unpaid"), hidden: !r.unpaid.length, content: <Rows rows={r.unpaid} id={(x) => x.number} columns={[
          { title: t("rest.order"), cell: (u) => u.number }, { title: t("rest.businessDay"), cell: (u) => day(u.businessDay) }, { title: t("rest.outlet"), cell: (u) => u.outlet }, { title: t("rest.waiter"), cell: (u) => u.waiter || "—" },
          { title: t("rest.toPay"), num: true, cell: (u) => birr(u.amount) }]} /> },
        { id: "cashiers", title: t("rest.cashDifferences"), content: <Rows rows={r.cashiers} id={(x) => x.cashier} columns={[
          { title: t("rest.cashier"), cell: (c) => c.cashier }, { title: t("rest.closedShifts"), num: true, cell: (c) => c.shifts }, { title: t("rest.account.shortage"), num: true, cell: (c) => birr(c.missing) },
          { title: t("rest.account.surplus"), num: true, cell: (c) => birr(c.tooMuch) }]} /> },
        { id: "kitchen", title: t("rest.kitchenTime"), hidden: !r.stations.length, content: <Rows rows={r.stations} id={(x) => x.station} columns={[
          { title: t("rest.station"), cell: (s) => s.station }, { title: t("rest.tickets"), num: true, cell: (s) => s.tickets }, { title: t("rest.averageMinutes"), num: true, cell: (s) => s.averageMinutes },
          { title: t("rest.longestMinutes"), num: true, cell: (s) => s.longestMinutes }]} /> },
        { id: "regulars", title: t("rest.regulars"), hidden: !r.regulars.length, content: <Rows rows={r.regulars} id={(x) => x.phone} columns={[
          { title: t("rest.guest"), cell: (g) => g.name ?? "—" }, { title: t("rest.phone"), cell: (g) => g.phone }, { title: t("rest.orders"), num: true, cell: (g) => g.orders }, { title: t("rest.guestsPaid"), num: true, cell: (g) => birr(g.total) },
          { title: t("rest.lastOrder"), cell: (g) => day(g.lastDay) }]} /> },
      ]} />
  );
}

function Rows<T>({ rows, columns, id, action }: { rows: T[]; columns: Column<T>[]; id: (row: T, index: number) => string; action?: ReactNode }) {
  const { t } = useTranslation();
  if (!rows.length) return <div className="empty">{t("rest.nothingInPeriod")}</div>;
  return (
    <>
      <table className="table responsive">
        <thead><tr>{columns.map((c) => <th key={c.title} className={c.num ? "num" : undefined}>{c.title}</th>)}</tr></thead>
        <tbody>{rows.slice(0, MOST).map((row, i) => <tr key={id(row, i)}>{columns.map((c) => <td key={c.title} data-label={c.title} className={c.num ? "num" : undefined}>{c.cell(row)}</td>)}</tr>)}</tbody>
      </table>
      <div className="rest-bar">{action}{rows.length > MOST && <span className="muted">{t("rest.firstRows", { shown: MOST, number: rows.length })}</span>}</div>
    </>
  );
}
