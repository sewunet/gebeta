import type { TFunction } from "i18next";

/** How a vehicle shows on the map: driving, engine on but standing, stopped, or not heard from. */
export type MapTone = "moving" | "idle" | "stopped" | "offline";

/** What a position says the vehicle is doing: offline unless the tracker is online; moving when the tracker says so or above walking pace. */
export function toneOf(p: { status: string; moving: boolean | null; ignition: boolean | null; speedKmh: number | null }): MapTone {
  if (p.status !== "online") return "offline";
  if (p.moving || (p.speedKmh ?? 0) > 3) return "moving";
  return p.ignition ? "idle" : "stopped";
}

/** How long ago, in words: "just now", "4 min ago", "3 h ago", "2 days ago". */
export function ago(t: TFunction, iso: string | null, now = Date.now()): string {
  if (!iso) return "—";
  const minutes = Math.max(0, Math.round((now - new Date(iso).getTime()) / 60_000));
  if (minutes < 1) return t("fleet.ago.now");
  if (minutes < 60) return t("fleet.ago.minutes", { count: minutes });
  if (minutes < 48 * 60) return t("fleet.ago.hours", { count: Math.round(minutes / 60) });
  return t("fleet.ago.days", { count: Math.round(minutes / 1440) });
}
