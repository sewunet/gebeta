/** What Gebeta can show itself; anything else is downloaded. */
export function viewable(type: string): "pdf" | "image" | null {
  return type === "application/pdf" ? "pdf" : ["image/png", "image/jpeg", "image/webp"].includes(type) ? "image" : null;
}

const ZOOMS = [0.5, 0.75, 1, 1.25, 1.5, 2, 3];

/** The next step in or out; at the last one it stays. */
export const nextZoom = (zoom: number, step: 1 | -1) => ZOOMS[Math.min(ZOOMS.length - 1, Math.max(0, ZOOMS.indexOf(zoom) + step))]!;
