import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { fiscalYearOf, formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import type { DueItemDto, FleetCostReportDto } from "../../lib/types";
import { FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus } from "../../ui/fiori";
import { DateField } from "../../app/DateField";
import { km } from "./shared";

/** What is due: vehicle papers (inspection, insurance, licences), driving licences and services, overdue first. */
export function FleetDue() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const [days, setDays] = useState(30);
  const due = useQuery({
    queryKey: ["fleet-due", company?.id, days],
    queryFn: () => api<DueItemDto[]>(`/api/fleet/due?companyId=${company!.id}&days=${days}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const am = i18n.language === "am";
  const rows = due.data ?? [];
  const what = (d: DueItemDto) => (d.kind === "Document" ? t(`fleet.documentKinds.${d.what}`) : d.kind === "Licence" ? `${t("fleet.licence")} ${d.what}` : t("fleet.service"));
  const when = (d: DueItemDto) => {
    if (d.dueDate && d.daysLeft != null) {
      const label = d.daysLeft < 0 ? t("fleet.expiredAgo", { count: -d.daysLeft }) : t("fleet.daysLeft", { count: d.daysLeft });
      return <>{formatDate(d.dueDate, me.calendar, am)} <span className="muted small">· {label}</span></>;
    }
    return <>{km(d.dueKm)} <span className="muted small">· {d.kmLeft != null && d.kmLeft < 0 ? t("fleet.kmOver", { km: (-d.kmLeft).toLocaleString("en-US") }) : t("fleet.kmLeft", { km: (d.kmLeft ?? 0).toLocaleString("en-US") })}</span></>;
  };

  return (
    <ListReport
      title={t("nav.fleetDue")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.within")}>
            <select value={days} onChange={(e) => setDays(Number(e.target.value))}>
              {[7, 15, 30, 60, 90].map((n) => <option key={n} value={n}>{t("fleet.days", { count: n })}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={<MessageStrip tone="information">{t("fleet.dueHint")}</MessageStrip>}
      tableTitle={t("nav.fleetDue")}
      count={rows.length}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.subject")}</th><th>{t("fleet.what")}</th><th>{t("fleet.due")}</th><th>{t("fields.status")}</th></tr></thead>
          <tbody>{rows.map((d) => (
            <tr key={`${d.kind}-${d.vehicleId ?? d.driverId}-${d.what}`}>
              <td data-label={t("fleet.subject")}>{d.vehicleId
                ? <Link to="/fleet/vehicles/$id" params={{ id: d.vehicleId }} className="mono">{d.vehiclePlate}</Link>
                : <Link to="/fleet/drivers">{d.driverName}</Link>}</td>
              <td data-label={t("fleet.what")}>{what(d)}</td>
              <td data-label={t("fleet.due")}>{when(d)}</td>
              <td data-label={t("fields.status")}><ObjectStatus tone={d.overdue ? "negative" : "critical"}>{d.overdue ? t("fleet.overdue") : t("fleet.dueSoon")}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{due.isPending ? t("common.loading") : t("fleet.nothingDue")}</div>}
    </ListReport>
  );
}

/** What each vehicle cost over a period: fuel and services, kilometres, consumption and cost per kilometre. */
export function FleetCosts() {
  const { t } = useTranslation();
  const { company } = useSession();
  const year = fiscalYearOf(todayIso());
  const [from, setFrom] = useState(year.from);
  const [to, setTo] = useState(todayIso());
  const costs = useQuery({
    queryKey: ["fleet-costs", company?.id, from, to],
    queryFn: () => api<FleetCostReportDto>(`/api/fleet/costs?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = costs.data;
  const rows = r?.rows ?? [];

  return (
    <ListReport
      title={t("nav.fleetCosts")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      messages={<>
        {costs.isError && <MessageStrip tone="negative">{costs.error.message}</MessageStrip>}
        <MessageStrip tone="information">{t("fleet.costsHint")}</MessageStrip>
      </>}
      tableTitle={t("nav.fleetCosts")}
      count={rows.length}
    >
      {rows.length && r ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.vehicle")}</th><th className="num">{t("fleet.litres")}</th><th className="num">{t("fleet.fuelCost")}</th><th className="num">{t("fleet.serviceCost")}</th>
            <th className="num">{t("fleet.total")}</th><th className="num">{t("fleet.distance")}</th><th className="num">{t("fleet.kmPerLitre")}</th><th className="num">{t("fleet.costPerKm")}</th>
            <th className="num">{t("nav.trips")}</th></tr></thead>
          <tbody>{rows.map((c) => (
            <tr key={c.vehicleId}>
              <td data-label={t("fleet.vehicle")}><Link to="/fleet/vehicles/$id" params={{ id: c.vehicleId }} className="mono">{c.plateNumber}</Link><div className="muted small">{c.description}</div></td>
              <td data-label={t("fleet.litres")} className="num">{c.litres.toLocaleString("en-US")}</td>
              <td data-label={t("fleet.fuelCost")} className="num">{formatMoney(c.fuelCost)}</td>
              <td data-label={t("fleet.serviceCost")} className="num">{formatMoney(c.serviceCost)}</td>
              <td data-label={t("fleet.total")} className="num strong">{formatMoney(c.totalCost)}</td>
              <td data-label={t("fleet.distance")} className="num">{km(c.distanceKm)}</td>
              <td data-label={t("fleet.kmPerLitre")} className="num">{c.kmPerLitre ?? "—"}</td>
              <td data-label={t("fleet.costPerKm")} className="num">{c.costPerKm != null ? formatMoney(c.costPerKm) : "—"}</td>
              <td data-label={t("nav.trips")} className="num">{c.trips}</td>
            </tr>
          ))}</tbody>
          <tfoot><tr className="strong">
            <td>{t("fleet.total")}</td><td className="num">{r.litres.toLocaleString("en-US")}</td><td className="num">{formatMoney(r.fuelCost)}</td>
            <td className="num">{formatMoney(r.serviceCost)}</td><td className="num">{formatMoney(r.totalCost)}</td><td className="num">{km(r.distanceKm)}</td>
            <td /><td className="num">{r.distanceKm ? formatMoney(r.totalCost / r.distanceKm) : "—"}</td><td />
          </tr></tfoot>
        </table>
      ) : <div className="empty">{costs.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}
