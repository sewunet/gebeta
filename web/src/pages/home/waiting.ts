import type { AgeingReportDto } from "../../lib/types";

/** One thing to deal with: a record that opens by itself, or (for a kind without pages of its own) its screen. */
export type WaitingRow = { key: string; label: string; hint?: string; to: string; search?: Record<string, string> };
/** Things of one kind that wait for the reader, with the screen that lists them all (and the filters it opens with). */
export type WaitingGroup = { id: string; count: number; rows: WaitingRow[]; to: string; search?: Record<string, string>; urgent?: boolean };

export const SHOWN = 4;

/** A year back to a year ahead: wide enough for anything still open, and what the lists are opened with. */
export function yearAround(today: string) {
  const shift = (years: number) => `${Number(today.slice(0, 4)) + years}${today.slice(4) === "-02-29" ? "-02-28" : today.slice(4)}`;
  return { from: shift(-1), to: shift(1) };
}

/** What is past its due date, the largest first. */
export function overdueParties(report: AgeingReportDto) {
  return report.rows.map((r) => ({ partyId: r.partyId, partyName: r.partyName, amount: r.days1To30 + r.days31To60 + r.days61To90 + r.over90 }))
    .filter((r) => r.amount > 0.005).sort((a, b) => b.amount - a.amount);
}
