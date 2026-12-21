import { todayIso } from "./ethiopian";

/** A batch as typed on a line: quantities in the item's stock unit. */
export type BatchRow = { number: string; qty: string; expiry: string; madeOn: string };

export const toBatchInput = (rows: BatchRow[] | undefined) =>
  rows?.filter((r) => r.number.trim() && Number(r.qty) > 0).map((r) => ({ number: r.number.trim(), qty: Number(r.qty), expiry: r.expiry || null, madeOn: r.madeOn || null }));

/** How many days until a batch expires (negative once it has), from today. */
export const daysLeft = (expiry: string, today = todayIso()) => Math.round((Date.parse(expiry) - Date.parse(today)) / 86_400_000);
