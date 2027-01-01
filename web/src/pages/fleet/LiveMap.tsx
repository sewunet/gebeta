import { useCallback, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useTranslation } from "react-i18next";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import type { VehiclePositionDto } from "../../lib/types";
import { DynamicPage, MessageStrip, ObjectStatus, type Tone } from "../../ui/fiori";
import { FleetMap, MAP_COLOURS, toneOf, type MapPoint, type MapTone } from "./FleetMap";
import { km, useTracking } from "./shared";
import { ago } from "./gps";

const TONE: Record<MapTone, Tone> = { moving: "positive", idle: "critical", stopped: "information", offline: "neutral" };

/** Where the vehicles are now, from their GPS trackers (Traccar), refreshed every half minute. */
export function LiveMap() {
  const { t } = useTranslation();
  const { company } = useSession();
  const tracking = useTracking();
  const [focus, setFocus] = useState<string | null>(null);
  const positions = useQuery({
    queryKey: ["fleet-positions", company?.id],
    queryFn: () => api<VehiclePositionDto[]>(`/api/fleet/tracking/positions?companyId=${company!.id}`),
    enabled: !!company && !!tracking.data?.configured,
    refetchInterval: 30_000,
    refetchIntervalInBackground: false,
  });
  const rows = useMemo(() => [...(positions.data ?? [])].sort((a, b) => a.plateNumber.localeCompare(b.plateNumber)), [positions.data]);
  const points = useMemo<MapPoint[]>(() => rows.filter((p) => p.latitude != null && p.longitude != null).map((p) => ({
    id: p.vehicleId, lat: p.latitude!, lon: p.longitude!, label: p.plateNumber, tone: toneOf(p),
    lines: [
      p.description,
      `${t(`fleet.mapTones.${toneOf(p)}`)}${p.speedKmh ? ` · ${p.speedKmh} km/h` : ""}`,
      ...(p.address ? [p.address] : []),
      ...(p.onTripNumber ? [`${p.onTripNumber}${p.driverName ? ` · ${p.driverName}` : ""}`] : []),
      `${t("fleet.lastHeard")}: ${ago(t, p.fixTime ?? p.lastUpdate)}`,
    ],
  })), [rows, t]);
  const select = useCallback((id: string) => setFocus(id), []);
  if (!company) return <p>{t("common.noCompany")}</p>;
  const counts = rows.reduce<Record<MapTone, number>>((a, p) => ({ ...a, [toneOf(p)]: a[toneOf(p)] + 1 }), { moving: 0, idle: 0, stopped: 0, offline: 0 });

  return (
    <DynamicPage
      title={t("nav.liveMap")}
      actions={tracking.data?.webUrl && <a className="button secondary" href={tracking.data.webUrl} target="_blank" rel="noreferrer">{t("fleet.openTraccar")}</a>}
    >
      {tracking.data && !tracking.data.configured && <MessageStrip tone="information">{t("fleet.gpsNotSetUp")}</MessageStrip>}
      {positions.isError && <MessageStrip tone="negative">{positions.error.message}</MessageStrip>}
      {tracking.data?.configured && positions.data?.length === 0 && <MessageStrip tone="information">{t("fleet.noTrackers")}</MessageStrip>}
      {tracking.data?.configured && (
        <>
          <div className="map-legend">
            {(Object.keys(TONE) as MapTone[]).map((tone) => (
              <span key={tone} style={{ ["--dot" as string]: MAP_COLOURS[tone] }}>
                {t(`fleet.mapTones.${tone}`)} ({counts[tone]})
              </span>
            ))}
          </div>
          <FleetMap points={points} focus={focus} onSelect={select} height={480} />
          {rows.length > 0 && (
            <table className="table responsive" style={{ marginTop: 16 }}>
              <thead><tr><th>{t("fleet.plate")}</th><th>{t("fields.status")}</th><th className="num">{t("fleet.speed")}</th><th>{t("fleet.where")}</th>
                <th>{t("fleet.lastHeard")}</th><th className="num">{t("fleet.gpsKm")}</th><th>{t("nav.trips")}</th></tr></thead>
              <tbody>{rows.map((p) => (
                <tr key={p.vehicleId} className="navigable" onClick={() => setFocus(p.vehicleId)}>
                  <td data-label={t("fleet.plate")}><Link to="/fleet/vehicles/$id" params={{ id: p.vehicleId }} className="mono strong-link" onClick={(e) => e.stopPropagation()}>{p.plateNumber}</Link>
                    <div className="muted small">{p.description}</div></td>
                  <td data-label={t("fields.status")}><ObjectStatus tone={TONE[toneOf(p)]}>{t(`fleet.mapTones.${toneOf(p)}`)}</ObjectStatus></td>
                  <td data-label={t("fleet.speed")} className="num">{p.speedKmh != null ? `${p.speedKmh} km/h` : "—"}</td>
                  <td data-label={t("fleet.where")}>{p.address ?? (p.latitude != null ? `${p.latitude.toFixed(5)}, ${p.longitude!.toFixed(5)}` : t("fleet.noFix"))}</td>
                  <td data-label={t("fleet.lastHeard")}>{ago(t, p.fixTime ?? p.lastUpdate)}</td>
                  <td data-label={t("fleet.gpsKm")} className="num">{km(p.gpsKm)}</td>
                  <td data-label={t("nav.trips")}>{p.onTripId ? <Link to="/fleet/trips/$id" params={{ id: p.onTripId }} onClick={(e) => e.stopPropagation()}>{p.onTripNumber}</Link> : "—"}
                    {p.driverName && <div className="muted small">{p.driverName}</div>}</td>
                </tr>
              ))}</tbody>
            </table>
          )}
        </>
      )}
    </DynamicPage>
  );
}
