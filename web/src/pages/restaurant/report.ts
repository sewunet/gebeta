import { MONTHS_AM, MONTHS_EN, ethiopianMonthOf } from "../../lib/ethiopian";

/** "2019-04" as Tahsas 2019. */
export function monthLabel(key: string, amharic: boolean): string {
  const [year, month] = key.split("-").map(Number) as [number, number];
  return `${(amharic ? MONTHS_AM : MONTHS_EN)[month - 1]} ${year}`;
}

/** An hour of the day with the Ethiopian clock, which starts at six in the morning: 13 is 7 o'clock. */
export function hourLabel(key: string): string {
  const hour = Number(key);
  return `${key}:00 (${((hour + 5) % 12) + 1}:00)`;
}

export type Period = "today" | "week" | "month" | "lastMonth";

const shift = (iso: string, days: number) => new Date(Date.parse(iso) + days * 86_400_000).toISOString().slice(0, 10);

/** Days of a usual period, in Ethiopian months; never beyond today. */
export function periodOf(period: Period, today: string): { from: string; to: string } {
  if (period === "today") return { from: today, to: today };
  if (period === "week") return { from: shift(today, -6), to: today };
  const month = ethiopianMonthOf(today);
  return period === "month" ? { from: month.from, to: today } : ethiopianMonthOf(shift(month.from, -1));
}

/** The business day in Addis Ababa, whatever the clock of this device; before five in the morning it is still yesterday for most outlets. */
export const businessToday = (now = Date.now()) => new Date(now + (3 - 5) * 3600_000).toISOString().slice(0, 10);
