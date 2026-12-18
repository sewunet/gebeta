// The Ethiopian calendar, the same algorithm as Gebeta.SharedKernel.Ethiopia.EthiopianDate (C#).
// Dates are stored Gregorian; this is for display.

const JDN_EPOCH_OFFSET = 1_723_856;

export type EthiopianDate = { year: number; month: number; day: number };

export const MONTHS_EN = [
  "Meskerem", "Tikimt", "Hidar", "Tahsas", "Tir", "Yekatit", "Megabit",
  "Miyazya", "Ginbot", "Sene", "Hamle", "Nehase", "Pagume",
];

export const MONTHS_AM = [
  "መስከረም", "ጥቅምት", "ኅዳር", "ታኅሣሥ", "ጥር", "የካቲት", "መጋቢት",
  "ሚያዝያ", "ግንቦት", "ሰኔ", "ሐምሌ", "ነሐሴ", "ጳጉሜን",
];

const mod = (a: number, b: number) => ((a % b) + b) % b;

/** Julian Day Number of a Gregorian date (year, month 1-12, day). */
function gregorianToJdn(y: number, m: number, d: number): number {
  const a = Math.floor((14 - m) / 12);
  const yy = y + 4800 - a;
  const mm = m + 12 * a - 3;
  return d + Math.floor((153 * mm + 2) / 5) + 365 * yy + Math.floor(yy / 4) - Math.floor(yy / 100) + Math.floor(yy / 400) - 32045;
}

/** Converts an ISO date (yyyy-mm-dd) to the Ethiopian calendar. */
export function toEthiopian(iso: string): EthiopianDate {
  const [y, m, d] = iso.slice(0, 10).split("-").map(Number) as [number, number, number];
  const jdn = gregorianToJdn(y, m, d);
  const r = mod(jdn - JDN_EPOCH_OFFSET, 1461);
  const n = mod(r, 365) + 365 * Math.floor(r / 1460);
  const year = 4 * Math.floor((jdn - JDN_EPOCH_OFFSET) / 1461) + Math.floor(r / 365) - Math.floor(r / 1460);
  return { year, month: Math.floor(n / 30) + 1, day: mod(n, 30) + 1 };
}

export function formatEthiopian(iso: string, amharic = false): string {
  const e = toEthiopian(iso);
  return amharic ? `${MONTHS_AM[e.month - 1]} ${e.day} ቀን ${e.year}` : `${MONTHS_EN[e.month - 1]} ${e.day}, ${e.year}`;
}

export type CalendarPreference = "Ethiopian" | "Gregorian" | "Both";

/** A date never breaks over lines ("3 Dec 2026" in three rows makes a list unreadable): its spaces are no-break spaces. */
const whole = (text: string) => text.replaceAll(" ", "\u00a0");

/** A date as the user prefers to see it. */
export function formatDate(iso: string, calendar: CalendarPreference, amharic: boolean): string {
  const gregorian = new Date(`${iso.slice(0, 10)}T00:00:00`).toLocaleDateString(amharic ? "am-ET" : "en-GB", {
    day: "numeric",
    month: "short",
    year: "numeric",
  });
  if (calendar === "Gregorian") return whole(gregorian);
  const ethiopian = whole(formatEthiopian(iso, amharic));
  // The line break lets a table cell show the Gregorian date under the Ethiopian one; elsewhere it reads as a space.
  return calendar === "Ethiopian" ? ethiopian : `${ethiopian}\n(${whole(gregorian)})`;
}

/** Ethiopian birr with santim, e.g. "ETB 13,000.00". */
export function formatMoney(amount: number, currency = "ETB"): string {
  return `${currency} ${formatAmount(amount)}`;
}

/** The amount alone, for a table with many amounts whose heading or hint names the currency. */
export const formatAmount = (amount: number) => amount.toLocaleString("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** Today, or the day of another moment, where the browser is. */
export const todayIso = (now = new Date()) => {
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
};

/** The ISO date of an Ethiopian date (month 13 is Pagume). Meskerem 1 falls on 11 or 12 September of the Gregorian year seven or eight later. */
export function fromEthiopian(year: number, month: number, day: number): string {
  const base = Date.UTC(year + 7, 8, 11) + ((month - 1) * 30 + (day - 1)) * 86_400_000;
  for (const shift of [0, 1, -1]) {
    const iso = new Date(base + shift * 86_400_000).toISOString().slice(0, 10);
    const e = toEthiopian(iso);
    if (e.year === year && e.month === month && e.day === day) return iso;
  }
  throw new Error(`Not an Ethiopian date: ${year}-${month}-${day}`);
}

/** The Ethiopian fiscal year holding a date: Hamle 1 to Sene 30 (Pagume and the new year fall inside it). */
export function fiscalYearOf(iso: string): { from: string; to: string; label: string } {
  const e = toEthiopian(iso);
  const start = e.month >= 11 ? e.year : e.year - 1; // Hamle is month 11
  return { from: fromEthiopian(start, 11, 1), to: fromEthiopian(start + 1, 10, 30), label: `${start}/${String(start + 1).slice(-2)}` };
}

/** The Ethiopian month holding a date (Pagume is 5 or 6 days). */
export function ethiopianMonthOf(iso: string): { from: string; to: string } {
  const e = toEthiopian(iso);
  const from = fromEthiopian(e.year, e.month, 1);
  if (e.month < 13) return { from, to: new Date(Date.parse(fromEthiopian(e.year, e.month + 1, 1)) - 86_400_000).toISOString().slice(0, 10) };
  return { from, to: new Date(Date.parse(fromEthiopian(e.year + 1, 1, 1)) - 86_400_000).toISOString().slice(0, 10) };
}
