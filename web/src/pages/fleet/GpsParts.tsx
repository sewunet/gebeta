import { lazy, Suspense, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api, put, post } from "../../lib/api";
import { can, type TrackerDeviceDto, type TripDto, type TripGpsDto, type VehicleDto, type VehiclePositionDto } from "../../lib/types";
import { Fields, MessageStrip, ObjectStatus, PageLoading } from "../../ui/fiori";
import type { MapPoint } from "./FleetMap";
import { km, useTracking } from "./shared";
import { ago, toneOf } from "./gps";

// Leaflet loads only when a map is shown, not with every vehicle and trip page.
const FleetMap = lazy(() => import("./FleetMap").then((m) => ({ default: m.FleetMap })));

/** The company's vehicle positions, shared by the live map and the vehicle pages. */
function usePositions(enabled: boolean) {
  const { company } = useSession();
  return useQuery({
    queryKey: ["fleet-positions", company?.id],
    queryFn: () => api<VehiclePositionDto[]>(`/api/fleet/tracking/positions?companyId=${company!.id}`),
    enabled: !!company && enabled,
    refetchInterval: 60_000,
  });
}

/** Whether the GPS section of a vehicle shows: a GPS server is set up and the user may see the map or fit trackers. */
export function useVehicleGpsShown() {
  const { me } = useSession();
  const tracking = useTracking();
  return !!tracking.data?.configured && (can(me, "fleet.tracking.read") || can(me, "fleet.vehicles.edit"));
}

/** A vehicle's tracker: which one is fitted, where the vehicle is now, and its kilometres taken as the reading. */
export function VehicleGps({ vehicle, onChanged }: { vehicle: VehicleDto; onChanged: (v: VehicleDto, message: string) => void }) {
  const { t } = useTranslation();
  const { me, company } = useSession();
  const queryClient = useQueryClient();
  const tracking = useTracking();
  const mayEdit = can(me, "fleet.vehicles.edit") && vehicle.status !== "Retired";
  const maySee = can(me, "fleet.tracking.read");
  const [choosing, setChoosing] = useState(false);
  const [adding, setAdding] = useState(false);
  const [deviceId, setDeviceId] = useState("");
  const positions = usePositions(maySee && vehicle.trackerDeviceId != null);
  const devices = useQuery({
    queryKey: ["fleet-trackers", company?.id],
    queryFn: () => api<TrackerDeviceDto[]>(`/api/fleet/tracking/devices?companyId=${company!.id}`),
    enabled: !!company && mayEdit && (choosing || vehicle.trackerDeviceId != null),
  });
  const done = (v: VehicleDto, message: string) => {
    setChoosing(false);
    setAdding(false);
    for (const key of ["fleet-positions", "fleet-trackers"]) void queryClient.invalidateQueries({ queryKey: [key] });
    onChanged(v, message);
  };
  const fit = useMutation({
    mutationFn: (id: number | null) => put<VehicleDto>(`/api/fleet/vehicles/${vehicle.id}/tracker`, { deviceId: id }),
    onSuccess: (v) => done(v, v.trackerDeviceId ? t("fleet.trackerFitted") : t("fleet.trackerRemoved")),
  });
  const add = useMutation({
    mutationFn: (body: { uniqueId: string; phone: string; model: string }) => post<VehicleDto>(`/api/fleet/vehicles/${vehicle.id}/tracker`, body),
    onSuccess: (v) => done(v, t("fleet.trackerAdded")),
  });
  const reading = useMutation({
    mutationFn: () => post<VehicleDto>(`/api/fleet/vehicles/${vehicle.id}/gps-reading`),
    onSuccess: (v) => done(v, t("fleet.gpsReadingTaken", { km: v.odometerKm.toLocaleString("en-US") })),
  });
  const here = positions.data?.find((p) => p.vehicleId === vehicle.id);
  const device = devices.data?.find((d) => d.id === vehicle.trackerDeviceId);
  const points = useMemo<MapPoint[]>(() => (here?.latitude != null && here.longitude != null
    ? [{ id: here.vehicleId, lat: here.latitude, lon: here.longitude, label: here.plateNumber, tone: toneOf(here),
      lines: [...(here.address ? [here.address] : []), `${t("fleet.lastHeard")}: ${ago(t, here.fixTime ?? here.lastUpdate)}`] }]
    : []), [here, t]);
  if (!tracking.data?.configured) return null;
  const free = devices.data?.filter((d) => !d.taken && (!d.vehicleId || d.vehicleId === vehicle.id)) ?? [];

  return (
    <>
      {(fit.isError || reading.isError) && <MessageStrip tone="negative">{(fit.error ?? reading.error)!.message}</MessageStrip>}
      {vehicle.trackerDeviceId == null && !choosing && !adding && (
        <div className="empty">{t("fleet.noTracker")}{mayEdit && <>
          {" "}<button onClick={() => { add.reset(); setAdding(true); }}>{t("fleet.addTracker")}</button>
          {" "}<button className="secondary" onClick={() => setChoosing(true)}>{t("fleet.fitTracker")}</button>
        </>}</div>
      )}
      {adding && (
        <form onSubmit={(e) => {
          e.preventDefault();
          const f = new FormData(e.currentTarget);
          add.mutate({ uniqueId: String(f.get("uniqueId") ?? ""), phone: String(f.get("phone") ?? ""), model: String(f.get("model") ?? "") });
        }}>
          <div className="form-columns">
            <label>{t("fleet.trackerImei")}<span className="required">*</span>
              <input name="uniqueId" required maxLength={80} autoFocus inputMode="numeric" autoComplete="off" placeholder="356307042441013" />
            </label>
            <label>{t("fleet.trackerSim")}<input name="phone" maxLength={32} type="tel" placeholder="+251 9.. ... ..." /></label>
            <label>{t("fleet.trackerModel")}<input name="model" maxLength={64} placeholder="Teltonika FMB920" /></label>
            <p className="wide muted small">{t("fleet.addTrackerHint", { name: `${vehicle.plateNumber} ${vehicle.make} ${vehicle.model}` })}</p>
          </div>
          {add.isError && <MessageStrip tone="negative">{add.error.message}</MessageStrip>}
          <div className="actions">
            <button type="submit" disabled={add.isPending}>{t("fleet.addTracker")}</button>
            <button type="button" className="secondary" onClick={() => setAdding(false)}>{t("common.cancel")}</button>
          </div>
        </form>
      )}
      {choosing && (
        <div className="form-columns">
          <label>{t("fleet.tracker")}
            <select value={deviceId} onChange={(e) => setDeviceId(e.target.value)}>
              <option value="">—</option>
              {free.map((d) => <option key={d.id} value={d.id}>{d.name} · {d.uniqueId} · {d.status}</option>)}
            </select>
          </label>
          <div className="actions">
            <button onClick={() => fit.mutate(Number(deviceId))} disabled={!deviceId || fit.isPending}>{t("fleet.fitTracker")}</button>
            <button className="secondary" onClick={() => { setChoosing(false); add.reset(); setAdding(true); }}>{t("fleet.addTracker")}</button>
            <button className="secondary" onClick={() => setChoosing(false)}>{t("common.cancel")}</button>
          </div>
          {devices.isError && <MessageStrip tone="negative">{devices.error.message}</MessageStrip>}
          {devices.data && free.length === 0 && <p className="muted small">{t("fleet.noFreeTrackers")}</p>}
        </div>
      )}
      {vehicle.trackerDeviceId != null && (
        <>
          <Fields items={[
            { label: t("fleet.tracker"), value: device ? `${device.name} · ${device.uniqueId}` : `#${vehicle.trackerDeviceId}` },
            { label: t("fields.status"), value: here ? <ObjectStatus tone={toneOf(here) === "offline" ? "neutral" : "positive"}>{t(`fleet.mapTones.${toneOf(here)}`)}</ObjectStatus> : null, hidden: !here },
            { label: t("fleet.speed"), value: here?.speedKmh != null ? `${here.speedKmh} km/h` : null, hidden: here?.speedKmh == null },
            { label: t("fleet.where"), value: here?.address, hidden: !here?.address },
            { label: t("fleet.lastHeard"), value: ago(t, here?.fixTime ?? here?.lastUpdate ?? null), hidden: !here },
            { label: t("fleet.gpsKm"), value: km(here?.gpsKm), hidden: here?.gpsKm == null },
          ]} />
          {points.length > 0 && <Suspense fallback={null}><FleetMap points={points} height={260} /></Suspense>}
          {maySee && here && here.latitude == null && <p className="muted small">{t("fleet.noFix")}</p>}
          {mayEdit && (
            <div className="actions" style={{ marginTop: 12 }}>
              <button className="secondary" onClick={() => reading.mutate()} disabled={reading.isPending} title={t("fleet.gpsReadingHint")}>{t("fleet.takeGpsReading")}</button>
              <button className="secondary" onClick={() => { setDeviceId(""); setChoosing(true); }}>{t("fleet.changeTracker")}</button>
              <button className="secondary" onClick={() => { add.reset(); setChoosing(false); setAdding(true); }}>{t("fleet.addTracker")}</button>
              <button className="secondary" data-confirm={t("fleet.confirmRemoveTracker")} onClick={() => fit.mutate(null)} disabled={fit.isPending}>{t("fleet.removeTracker")}</button>
            </div>
          )}
          {tracking.data.webUrl && <p className="small"><a href={tracking.data.webUrl} target="_blank" rel="noreferrer">{t("fleet.openTraccar")}</a></p>}
        </>
      )}
    </>
  );
}

/** What the tracker recorded over an approved trip: shown on the trip, and offered as the readings when the return is recorded. */
export function useTripGps(trip: TripDto | undefined, vehicleTracked: boolean) {
  const { me } = useSession();
  const tracking = useTracking();
  return useQuery({
    queryKey: ["fleet-trip-gps", trip?.id, trip?.returnedOn],
    queryFn: () => api<TripGpsDto>(`/api/fleet/trips/${trip!.id}/gps`),
    enabled: !!trip && trip.status === "Submitted" && vehicleTracked && !!tracking.data?.configured && can(me, "fleet.tracking.read"),
    retry: false,
  });
}

export function TripGps({ gps, error }: { gps: TripGpsDto | undefined; error: Error | null }) {
  const { t } = useTranslation();
  const route = useMemo<[number, number][]>(() => gps?.route.map((p) => [p.latitude, p.longitude]) ?? [], [gps]);
  const none = useMemo<MapPoint[]>(() => [], []);
  if (error) return <MessageStrip tone="negative">{error.message}</MessageStrip>;
  if (!gps) return <PageLoading />;
  return (
    <>
      <Fields items={[
        { label: t("fleet.gpsDistance"), value: `${gps.distanceKm.toLocaleString("en-US")} km` },
        { label: t("fleet.maxSpeed"), value: `${gps.maxSpeedKmh} km/h` },
        { label: t("fleet.averageSpeed"), value: `${gps.averageSpeedKmh} km/h` },
        { label: t("fleet.gpsReadings"), value: gps.startKm != null && gps.endKm != null ? `${km(gps.startKm)} → ${km(gps.endKm)}` : null, hidden: gps.startKm == null },
        { label: t("fleet.engineHours"), value: gps.engineHours != null ? `${gps.engineHours} h` : null, hidden: gps.engineHours == null },
      ]} />
      {route.length > 1 ? <Suspense fallback={null}><FleetMap points={none} route={route} height={320} /></Suspense> : <p className="muted small">{t("fleet.noRoute")}</p>}
    </>
  );
}
