import { useEffect, useRef } from "react";
import L from "leaflet";
import "leaflet/dist/leaflet.css";

import { type MapTone } from "./gps";

export { toneOf, type MapTone } from "./gps";
export type MapPoint = { id: string; lat: number; lon: number; label: string; lines: string[]; tone: MapTone };

export const MAP_COLOURS: Record<MapTone, string> = { moving: "#256f3a", idle: "#e9730c", stopped: "#0a6ed1", offline: "#6a6d70" };

// OpenStreetMap's own tiles suit a few users; a busy installation sets VITE_MAP_TILE_URL to its own tile server or a paid provider.
const TILES = (import.meta.env.VITE_MAP_TILE_URL as string | undefined) ?? "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
const ATTRIBUTION = (import.meta.env.VITE_MAP_ATTRIBUTION as string | undefined) ?? '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>';

/** Addis Ababa, when there is nothing to show yet. */
const ADDIS: L.LatLngTuple = [9.03, 38.74];

/** The popup as text nodes: addresses come from the GPS server and are never read as HTML. */
function popup(point: MapPoint): HTMLElement {
  const box = document.createElement("div");
  const title = document.createElement("strong");
  title.textContent = point.label;
  box.append(title);
  for (const line of point.lines) {
    const row = document.createElement("div");
    row.textContent = line;
    box.append(row);
  }
  return box;
}

/**
 * A map of vehicles (circles coloured by what they are doing) and, optionally, a route. It fits the view to what it shows the first time and when the
 * set of vehicles or the route changes, but not on every refresh, so a user who moved the map keeps their view.
 */
export function FleetMap({ points, route, focus, height = 420, onSelect }: {
  points: MapPoint[]; route?: [number, number][]; focus?: string | null; height?: number; onSelect?: (id: string) => void;
}) {
  const box = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const layer = useRef<L.LayerGroup | null>(null);
  const markers = useRef(new Map<string, L.CircleMarker>());
  const fittedFor = useRef("");

  useEffect(() => {
    if (!box.current) return;
    const m = L.map(box.current, { zoomControl: true, attributionControl: true }).setView(ADDIS, 11);
    L.tileLayer(TILES, { maxZoom: 19, attribution: ATTRIBUTION }).addTo(m);
    map.current = m;
    layer.current = L.layerGroup().addTo(m);
    return () => { m.remove(); map.current = null; layer.current = null; fittedFor.current = ""; };
  }, []);

  useEffect(() => {
    const m = map.current;
    const group = layer.current;
    if (!m || !group) return;
    group.clearLayers();
    markers.current.clear();
    const bounds: L.LatLngTuple[] = [];
    if (route && route.length > 1) {
      L.polyline(route, { color: MAP_COLOURS.stopped, weight: 4, opacity: 0.8 }).addTo(group);
      L.circleMarker(route[0]!, { radius: 6, color: MAP_COLOURS.moving, fillOpacity: 1 }).addTo(group);
      L.circleMarker(route[route.length - 1]!, { radius: 6, color: "#bb0000", fillOpacity: 1 }).addTo(group);
      bounds.push(...route);
    }
    for (const p of points) {
      const marker = L.circleMarker([p.lat, p.lon], { radius: 9, color: "#ffffff", weight: 2, fillColor: MAP_COLOURS[p.tone], fillOpacity: 0.95 })
        .bindTooltip(p.label, { permanent: points.length <= 30, direction: "top", offset: [0, -8], className: "map-plate" })
        .bindPopup(popup(p))
        .addTo(group);
      if (onSelect) marker.on("click", () => onSelect(p.id));
      markers.current.set(p.id, marker);
      bounds.push([p.lat, p.lon]);
    }
    const key = `${points.map((p) => p.id).sort().join(",")}|${route?.length ?? 0}`;
    if (bounds.length && key !== fittedFor.current) {
      fittedFor.current = key;
      if (bounds.length === 1) m.setView(bounds[0]!, 15);
      else m.fitBounds(L.latLngBounds(bounds), { padding: [30, 30], maxZoom: 16 });
    }
  }, [points, route, onSelect]);

  useEffect(() => {
    const marker = focus ? markers.current.get(focus) : undefined;
    if (marker && map.current) {
      map.current.setView(marker.getLatLng(), Math.max(map.current.getZoom(), 14));
      marker.openPopup();
    }
  }, [focus, points]);

  return <div ref={box} className="fleet-map" style={{ height }} role="region" aria-label="Map" />;
}
