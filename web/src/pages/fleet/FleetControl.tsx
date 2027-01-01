import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { DateField } from "../../app/DateField";
import { api, put } from "../../lib/api";
import { formatDate, formatMoney, todayIso } from "../../lib/ethiopian";
import { can, type DriverScoreDto, type FleetSettingsDto, type FuelQuotaReportDto, type OutsideUseDto, type OutsideUseReason } from "../../lib/types";
import { Dialog, FilterBar, FilterField, ListReport, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { fieldsOf, km, useTracking } from "./shared";

const REASON_TONE: Record<OutsideUseReason, Tone> = { Night: "critical", Sunday: "negative", Saturday: "critical", Holiday: "negative" };

const addDays = (iso: string, days: number) => new Date(Date.parse(`${iso}T00:00:00Z`) + days * 86_400_000).toISOString().slice(0, 10);

/** A time in Addis Ababa, whatever the browser's own zone. */
const addis = (iso: string, withDay = true) => new Date(iso).toLocaleString("en-GB", {
  timeZone: "Africa/Addis_Ababa", ...(withDay ? { weekday: "short", day: "2-digit", month: "short" } : {}), hour: "2-digit", minute: "2-digit",
});

const mapLink = (lat: number | null, lon: number | null) => (lat == null || lon == null ? null : `https://www.openstreetmap.org/?mlat=${lat}&mlon=${lon}#map=15/${lat}/${lon}`);

function useFleetSettings() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["fleet-settings", company?.id],
    queryFn: () => api<FleetSettingsDto>(`/api/fleet/settings?companyId=${company!.id}`),
    enabled: !!company,
  });
}

/** The fleet's working hours, outside which a drive with no approved trip is shown. */
function WorkingHours({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const { company } = useSession();
  const queryClient = useQueryClient();
  const settings = useFleetSettings();
  const save = useMutation({
    mutationFn: (body: object) => put<FleetSettingsDto>("/api/fleet/settings", body),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["fleet-settings"] });
      void queryClient.invalidateQueries({ queryKey: ["fleet-outside-use"] });
      onClose();
    },
  });
  const s = settings.data;
  const onSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const f = fieldsOf(e.currentTarget);
    save.mutate({ companyId: company!.id, workStart: f.workStart, workEnd: f.workEnd, saturdayWorking: f.saturdayWorking === "on", minimumKm: Number(f.minimumKm ?? 0) });
  };
  return (
    <Dialog open={open} title={t("fleet.workingHours")} onClose={onClose} footer={<>
      {save.isError && <span className="error">{save.error.message}</span>}
      <button type="submit" form="hours-form" disabled={save.isPending || !s}>{t("common.save")}</button>
      <button className="secondary" onClick={onClose}>{t("common.cancel")}</button>
    </>}>
      {s && <form id="hours-form" onSubmit={onSubmit} className="form-columns" key={`${s.workStart}${s.workEnd}${s.saturdayWorking}${s.minimumKm}`}>
        <label>{t("fleet.workStart")}<input type="time" name="workStart" required defaultValue={s.workStart.slice(0, 5)} /></label>
        <label>{t("fleet.workEnd")}<input type="time" name="workEnd" required defaultValue={s.workEnd.slice(0, 5)} /></label>
        <label className="check"><input type="checkbox" name="saturdayWorking" defaultChecked={s.saturdayWorking} /> {t("fleet.saturdayWorking")}</label>
        <label>{t("fleet.minimumKm")}<input type="number" name="minimumKm" step="0.1" min="0" max="100" defaultValue={s.minimumKm} /></label>
        <p className="muted small wide">{t("fleet.workingHoursHint")}</p>
      </form>}
    </Dialog>
  );
}

/** Drives the trackers recorded with no approved trip, at night, on a Sunday, a Saturday off or a holiday. */
export function OutsideUse() {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const tracking = useTracking();
  const settings = useFleetSettings();
  const [from, setFrom] = useState(addDays(todayIso(), -13));
  const [to, setTo] = useState(todayIso());
  const [vehicle, setVehicle] = useState("");
  const [editing, setEditing] = useState(false);
  const drives = useQuery({
    queryKey: ["fleet-outside-use", company?.id, from, to],
    queryFn: () => api<OutsideUseDto[]>(`/api/fleet/tracking/outside-use?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company && !!tracking.data?.configured,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const all = drives.data ?? [];
  const plates = [...new Map(all.map((d) => [d.vehicleId, d.plateNumber])).entries()].sort((a, b) => a[1].localeCompare(b[1]));
  const rows = all.filter((d) => !vehicle || d.vehicleId === vehicle);
  const totalKm = rows.reduce((sum, d) => sum + d.distanceKm, 0);
  const s = settings.data;

  return (
    <>
      <ListReport
        title={t("nav.outsideUse")}
        filters={
          <FilterBar>
            <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
            <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
            <FilterField label={t("fleet.vehicle")}>
              <select value={vehicle} onChange={(e) => setVehicle(e.target.value)}>
                <option value="">{t("ui.all")}</option>{plates.map(([id, plate]) => <option key={id} value={id}>{plate}</option>)}
              </select>
            </FilterField>
          </FilterBar>
        }
        toolbar={can(me, "fleet.vehicles.edit") && <button className="secondary" onClick={() => setEditing(true)}>{t("fleet.workingHours")}</button>}
        messages={<>
          {tracking.data && !tracking.data.configured && <MessageStrip tone="information">{t("fleet.gpsNotSetUp")}</MessageStrip>}
          {drives.isError && <MessageStrip tone="negative">{drives.error.message}</MessageStrip>}
          {s && tracking.data?.configured && <MessageStrip tone="information">{t("fleet.outsideUseHint", {
            start: s.workStart.slice(0, 5), end: s.workEnd.slice(0, 5), km: s.minimumKm,
            days: s.saturdayWorking ? t("fleet.sundaysAndHolidays") : t("fleet.weekendsAndHolidays"),
          })}</MessageStrip>}
          {rows.length > 0 && <MessageStrip tone="critical">{t("fleet.outsideUseFound", { count: rows.length, km: Math.round(totalKm).toLocaleString("en-US") })}</MessageStrip>}
        </>}
        tableTitle={t("nav.outsideUse")}
        count={rows.length}
      >
        {rows.length ? (
          <table className="table responsive">
            <thead><tr><th>{t("fleet.when")}</th><th>{t("fleet.vehicle")}</th><th>{t("fleet.why")}</th><th className="num">{t("fleet.distance")}</th>
              <th className="num">{t("fleet.topSpeed")}</th><th>{t("fleet.fromWhere")}</th><th>{t("fleet.toWhere")}</th><th>{t("fleet.usualDriver")}</th></tr></thead>
            <tbody>{rows.map((d) => {
              const start = mapLink(d.startLatitude, d.startLongitude);
              const end = mapLink(d.endLatitude, d.endLongitude);
              return (
                <tr key={`${d.vehicleId}${d.start}`}>
                  <td data-label={t("fleet.when")}>{addis(d.start)} – {addis(d.end, false)}</td>
                  <td data-label={t("fleet.vehicle")}><Link to="/fleet/vehicles/$id" params={{ id: d.vehicleId }} className="mono">{d.plateNumber}</Link></td>
                  <td data-label={t("fleet.why")}><ObjectStatus tone={REASON_TONE[d.reason]}>{t(`fleet.reasons.${d.reason}`)}</ObjectStatus></td>
                  <td data-label={t("fleet.distance")} className="num">{d.distanceKm.toLocaleString("en-US")} km</td>
                  <td data-label={t("fleet.topSpeed")} className="num">{d.maxSpeedKmh > 0 ? `${Math.round(d.maxSpeedKmh)} km/h` : "—"}</td>
                  <td data-label={t("fleet.fromWhere")}>{start ? <a href={start} target="_blank" rel="noreferrer">{d.startAddress ?? t("fleet.onMap")}</a> : d.startAddress ?? "—"}</td>
                  <td data-label={t("fleet.toWhere")}>{end ? <a href={end} target="_blank" rel="noreferrer">{d.endAddress ?? t("fleet.onMap")}</a> : d.endAddress ?? "—"}</td>
                  <td data-label={t("fleet.usualDriver")}>{d.defaultDriverName ?? "—"}</td>
                </tr>
              );
            })}</tbody>
          </table>
        ) : <div className="empty">{drives.isPending && tracking.data?.configured ? t("common.loading") : t("fleet.noOutsideUse")}</div>}
      </ListReport>
      <WorkingHours open={editing} onClose={() => setEditing(false)} />
    </>
  );
}

const scoreTone = (score: number | null): Tone => (score == null ? "neutral" : score >= 80 ? "positive" : score >= 50 ? "critical" : "negative");

/** Each driver's kilometres on trips and what the trackers caught while they drove, with a score; and their accidents and fines. */
export function DriverScores() {
  const { t } = useTranslation();
  const { company } = useSession();
  const tracking = useTracking();
  const [from, setFrom] = useState(addDays(todayIso(), -29));
  const [to, setTo] = useState(todayIso());
  const scores = useQuery({
    queryKey: ["fleet-driver-scores", company?.id, from, to],
    queryFn: () => api<DriverScoreDto[]>(`/api/fleet/driver-scores?companyId=${company!.id}&from=${from}&to=${to}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const rows = scores.data ?? [];
  return (
    <ListReport
      title={t("nav.driverScores")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.from")}><DateField value={from} onChange={(e) => setFrom(e.target.value)} /></FilterField>
          <FilterField label={t("fleet.to")}><DateField value={to} onChange={(e) => setTo(e.target.value)} /></FilterField>
        </FilterBar>
      }
      messages={<>
        {scores.isError && <MessageStrip tone="negative">{scores.error.message}</MessageStrip>}
        {tracking.data && !tracking.data.configured && <MessageStrip tone="information">{t("fleet.scoresWithoutGps")}</MessageStrip>}
        <MessageStrip tone="information">{t("fleet.scoresHint")}</MessageStrip>
      </>}
      tableTitle={t("nav.driverScores")}
      count={rows.length}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.driver")}</th><th className="num">{t("nav.trips")}</th><th className="num">{t("fleet.tripKm")}</th><th className="num">{t("fleet.events.deviceOverspeed")}</th>
            <th className="num">{t("fleet.topSpeed")}</th><th className="num">{t("fleet.harshDriving")}</th><th className="num">{t("fleet.otherAlarms")}</th>
            <th className="num">{t("fleet.outsideUseShort")}</th><th className="num">{t("fleet.per1000")}</th><th>{t("fleet.score")}</th>
            <th className="num">{t("fleet.accidents")}</th><th className="num">{t("fleet.fines")}</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.driverId}>
              <td data-label={t("fleet.driver")} className="strong">{r.driverName}</td>
              <td data-label={t("nav.trips")} className="num">{r.trips}</td>
              <td data-label={t("fleet.tripKm")} className="num">{km(r.tripKm)}</td>
              <td data-label={t("fleet.events.deviceOverspeed")} className="num">{r.overspeed}</td>
              <td data-label={t("fleet.topSpeed")} className="num">{r.topSpeedKmh != null ? `${Math.round(r.topSpeedKmh)} km/h` : "—"}</td>
              <td data-label={t("fleet.harshDriving")} className="num">{r.harshDriving}</td>
              <td data-label={t("fleet.otherAlarms")} className="num">{r.otherAlarms}</td>
              <td data-label={t("fleet.outsideUseShort")} className="num">{r.outsideUse}</td>
              <td data-label={t("fleet.per1000")} className="num">{r.eventsPer1000Km ?? "—"}</td>
              <td data-label={t("fleet.score")}><ObjectStatus tone={scoreTone(r.score)}>{r.score ?? t("fleet.tooLittle")}</ObjectStatus></td>
              <td data-label={t("fleet.accidents")} className="num">{r.incidents}</td>
              <td data-label={t("fleet.fines")} className="num">{r.fines}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{scores.isPending ? t("common.loading") : t("common.empty")}</div>}
    </ListReport>
  );
}

/** Fuel drawn in an Ethiopian month against each vehicle's monthly quota. */
export function FuelQuota() {
  const { t, i18n } = useTranslation();
  const { me, company } = useSession();
  const [on, setOn] = useState(todayIso());
  const report = useQuery({
    queryKey: ["fleet-fuel-quota", company?.id, on],
    queryFn: () => api<FuelQuotaReportDto>(`/api/fleet/fuel-quota?companyId=${company!.id}&on=${on}`),
    enabled: !!company,
  });
  if (!company) return <p>{t("common.noCompany")}</p>;
  const r = report.data;
  const rows = r?.rows ?? [];
  const over = rows.filter((x) => x.over).length;
  const am = i18n.language === "am";
  return (
    <ListReport
      title={t("nav.fuelQuota")}
      filters={
        <FilterBar>
          <FilterField label={t("fleet.month")}>
            <span className="inline-actions">
              <button className="secondary" disabled={!r} onClick={() => r && setOn(addDays(r.from, -1))} aria-label={t("fleet.previousMonth")}>‹</button>
              <strong>{r ? `${r.month} · ${formatDate(r.from, me.calendar, am)} – ${formatDate(r.to, me.calendar, am)}` : "…"}</strong>
              <button className="secondary" disabled={!r} onClick={() => r && setOn(addDays(r.to, 1))} aria-label={t("fleet.nextMonth")}>›</button>
            </span>
          </FilterField>
        </FilterBar>
      }
      messages={<>
        {report.isError && <MessageStrip tone="negative">{report.error.message}</MessageStrip>}
        {over > 0 && <MessageStrip tone="critical">{t("fleet.overQuota", { count: over })}</MessageStrip>}
        <MessageStrip tone="information">{t("fleet.quotaHint")}</MessageStrip>
      </>}
      tableTitle={t("nav.fuelQuota")}
      count={rows.length}
    >
      {rows.length ? (
        <table className="table responsive">
          <thead><tr><th>{t("fleet.vehicle")}</th><th>{t("fleet.department")}</th><th className="num">{t("fleet.monthlyQuota")}</th><th className="num">{t("fleet.fills")}</th>
            <th className="num">{t("fleet.litres")}</th><th className="num">{t("fields.amount")}</th><th className="num">{t("fleet.left")}</th><th>{t("fleet.used")}</th></tr></thead>
          <tbody>{rows.map((x) => (
            <tr key={x.vehicleId}>
              <td data-label={t("fleet.vehicle")}><Link to="/fleet/vehicles/$id" params={{ id: x.vehicleId }} className="mono">{x.plateNumber}</Link><div className="muted small">{x.description}</div></td>
              <td data-label={t("fleet.department")}>{x.department ?? "—"}</td>
              <td data-label={t("fleet.monthlyQuota")} className="num">{x.quotaLitres != null ? `${x.quotaLitres.toLocaleString("en-US")} L` : t("fleet.noQuota")}</td>
              <td data-label={t("fleet.fills")} className="num">{x.fills}</td>
              <td data-label={t("fleet.litres")} className="num">{x.litres.toLocaleString("en-US")} L</td>
              <td data-label={t("fields.amount")} className="num">{formatMoney(x.amount)}</td>
              <td data-label={t("fleet.left")} className="num">{x.leftLitres != null ? `${x.leftLitres.toLocaleString("en-US")} L` : "—"}</td>
              <td data-label={t("fleet.used")}>{x.percentUsed != null
                ? <ObjectStatus tone={x.over ? "negative" : x.percentUsed >= 80 ? "critical" : "positive"}>{x.percentUsed}%</ObjectStatus> : "—"}</td>
            </tr>
          ))}</tbody>
        </table>
      ) : <div className="empty">{report.isPending ? t("common.loading") : t("fleet.noQuotas")}</div>}
    </ListReport>
  );
}
