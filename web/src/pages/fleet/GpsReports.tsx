import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { DateField } from "../../app/DateField";
import { api } from "../../lib/api";
import { ethiopianMonthOf, todayIso } from "../../lib/ethiopian";
import type { FuelGpsRowDto, VehicleEventDto } from "../../lib/types";
import { FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { km, useTracking } from "./shared";

const EVENT_TONE: Record<VehicleEventDto["type"], Tone> = { deviceOverspeed: "critical", alarm: "negative", geofenceEnter: "information", geofenceExit: "information" };
const FINDING_TONE: Record<FuelGpsRowDto["finding"], Tone> = { Ok: "positive", ReadingsDiffer: "negative", NoGps: "neutral", TooFewFills: "neutral" };

const addDays = (iso: string, days: number) => new Date(Date.parse(`${iso}T00:00:00Z`) + days * 86_400_000).toISOString().slice(0, 10);

/** A time in Addis Ababa, whatever the browser's own zone. */
const addisTime = (iso: string) => new Date(iso).toLocaleString("en-GB", { timeZone: "Africa/Addis_Ababa", day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit" });

/** What the GPS server noticed: overspeed, alarms the trackers raised, and geofences entered or left. */
export function GpsEvents() {
  const { t } = useTranslation();
  const { company } = useSession();
  const tracking = useTracking();
  const [from, setFrom] = useState(addDays(todayIso(), -6));
  const [to, setTo] = useState(todayIso());
  const [type, setType] = useState("");
  const [vehicle, setVehicle] = useState("");
  const events = useQuery({
    queryKey: ["fleet-gps-events", company?.id, from, to],
    queryFn: () => api<VehicleEventDto[]>(`/api/fleet/tracking/events?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!tracking.data?.configured,
  });
  const plates = useMemo(() => [...new Map((events.data ?? []).map((e) => [e.vehicleId, e.plateNumber])).entries()].sort((a, b) => a[1].localeCompare(b[1])), [events.data]);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = (events.data ?? []).filter((e) => (!type || e.type === type) && (!vehicle || e.vehicleId === vehicle));
  const what = (e: VehicleEventDto) => (e.type === "deviceOverspeed"
    ? t("fleet.events.overspeedAt", { speed: e.speedKmh ?? "?", limit: e.limitKmh ?? "?" })
    : e.type === "alarm" ? t("fleet.events.alarmOf", { alarm: t(`fleet.alarms.${e.alarm ?? "general"}`, { defaultValue: e.alarm ?? "" }) })
    : t(`fleet.events.${e.type}Of`, { geofence: e.geofence ?? "" }));

  return (
    <ListReport
      title={t("nav.gpsEvents")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.what")}>
            <select value={type} onChange={(e) => setType(e.target.value)}>
              <option value="">{t("ui.all")}</option>
              {(Object.keys(EVENT_TONE) as VehicleEventDto["type"][]).map((k) => <option key={k} value={k}>{t(`fleet.events.${k}`)}</option>)}
            </select>
          </FilterField>
          <FilterField label={t("fleet.vehicle")}>
            <select value={vehicle} onChange={(e) => setVehicle(e.target.value)}>
              <option value="">{t("ui.all")}</option>{plates.map(([id, plate]) => <option key={id} value={id}>{plate}</option>)}
            </select>
          </FilterField>
        </FilterBar>
      }
      messages={<>
        {tracking.data && !tracking.data.configured && <MessageStrip tone="information">{t("fleet.gpsNotSetUp")}</MessageStrip>}
        {events.isError && <MessageStrip tone="negative">{events.error.message}</MessageStrip>}
        {tracking.data?.configured && <MessageStrip tone="information">{t("fleet.eventsHint")}</MessageStrip>}
      </>}
      tableTitle={t("nav.gpsEvents")}
      count={rows.length}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.when")}</th><th>{t("fleet.vehicle")}</th><th>{t("fleet.what")}</th><th>{t("fleet.driver")}</th><th>{t("fleet.trip")}</th></tr></thead>
          <tbody>{rows.map((e) => (
            <tr key={e.id}>
              <td data-label={t("fleet.when")}>{addisTime(e.time)}</td>
              <td data-label={t("fleet.vehicle")}><Link to="/fleet/vehicles/$id" params={{ id: e.vehicleId }} className="mono">{e.plateNumber}</Link></td>
              <td data-label={t("fleet.what")}><ObjectStatus tone={EVENT_TONE[e.type]}>{t(`fleet.events.${e.type}`)}</ObjectStatus> {what(e)}</td>
              <td data-label={t("fleet.driver")}>{e.driverName ?? "—"}</td>
              <td data-label={t("fleet.trip")}>{e.tripId ? <Link to="/fleet/trips/$id" params={{ id: e.tripId }}>{e.tripNumber}</Link> : "—"}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{events.isPending && tracking.data?.configured ? t("common.loading") : t("fleet.noEvents")}</div>}
    </ListReport>
  );
}

/** Fuel against GPS: the kilometres the fills' readings claim against those the tracker counted, and the consumption each gives. */
export function FuelGpsCheck() {
  const { t } = useTranslation();
  const { company } = useSession();
  const tracking = useTracking();
  const month = ethiopianMonthOf(todayIso());
  const [from, setFrom] = useState(month.from);
  const [to, setTo] = useState(todayIso() < month.to ? todayIso() : month.to);
  const check = useQuery({
    queryKey: ["fleet-fuel-check", company?.id, from, to],
    queryFn: () => api<FuelGpsRowDto[]>(`/api/fleet/tracking/fuel-check?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!tracking.data?.configured,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = check.data ?? [];
  const flagged = rows.filter((r) => r.finding === "ReadingsDiffer").length;

  return (
    <ListReport
      title={t("nav.fuelGps")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      messages={<>
        {tracking.data && !tracking.data.configured && <MessageStrip tone="information">{t("fleet.gpsNotSetUp")}</MessageStrip>}
        {check.isError && <MessageStrip tone="negative">{check.error.message}</MessageStrip>}
        {flagged > 0 && <MessageStrip tone="critical">{t("fleet.fuelGpsFlagged", { count: flagged })}</MessageStrip>}
        {tracking.data?.configured && <MessageStrip tone="information">{t("fleet.fuelGpsHint")}</MessageStrip>}
      </>}
      tableTitle={t("nav.fuelGps")}
      count={rows.length}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.vehicle")}</th><th className="num">{t("fleet.fills")}</th><th className="num">{t("fleet.litres")}</th><th>{t("fleet.readings")}</th>
            <th className="num">{t("fleet.byReadings")}</th><th className="num">{t("fleet.byGps")}</th><th className="num">{t("fleet.difference")}</th>
            <th className="num">{t("fleet.kmPerLitre")}</th><th className="num">{t("fleet.per100")}</th><th>{t("fleet.finding")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.vehicleId}>
              <td data-label={t("fleet.vehicle")}><Link to="/fleet/vehicles/$id" params={{ id: r.vehicleId }} className="mono">{r.plateNumber}</Link><div className="muted small">{r.description}</div></td>
              <td data-label={t("fleet.fills")} className="num">{r.fills}</td>
              <td data-label={t("fleet.litres")} className="num">{r.litres.toLocaleString("en-US")}</td>
              <td data-label={t("fleet.readings")}>{r.firstReading != null && r.lastReading != null ? `${km(r.firstReading)} → ${km(r.lastReading)}` : "—"}</td>
              <td data-label={t("fleet.byReadings")} className="num">{km(r.readingsKm)}</td>
              <td data-label={t("fleet.byGps")} className="num">{r.gpsKm != null ? `${r.gpsKm.toLocaleString("en-US")} km` : "—"}
                {r.gpsKm != null && !r.exactTimes && <div className="muted small" title={t("fleet.wholeDaysHint")}>{t("fleet.wholeDays")}</div>}</td>
              <td data-label={t("fleet.difference")} className="num">{r.differencePercent != null ? `${r.differencePercent > 0 ? "+" : ""}${r.differencePercent}%` : "—"}</td>
              <td data-label={t("fleet.kmPerLitre")} className="num">{r.kmPerLitreByReadings ?? "—"}{r.kmPerLitreByGps != null && <div className="muted small">{t("fleet.gps")} {r.kmPerLitreByGps}</div>}</td>
              <td data-label={t("fleet.per100")} className="num">{r.litresPer100KmByGps ?? "—"}</td>
              <td data-label={t("fleet.finding")}><ObjectStatus tone={FINDING_TONE[r.finding]}>{t(`fleet.findings.${r.finding}`)}</ObjectStatus></td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{check.isPending && tracking.data?.configured ? t("common.loading") : t("fleet.noTrackers")}</div>}
    </ListReport>
  );
}
