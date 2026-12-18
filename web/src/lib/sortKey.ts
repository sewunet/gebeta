import { MONTHS_AM, MONTHS_EN, fromEthiopian } from "./ethiopian";

/** What a table cell sorts by: a number (amounts, quantities, dates as days) or its text. */
export type SortKey = { kind: "number"; value: number } | { kind: "text"; value: string };

const day = (iso: string) => Date.parse(`${iso}T00:00:00Z`) / 86_400_000;

/** The date a cell shows, as a day number: Ethiopian ("Hidar 18, 2019", "ኅዳር 18 ቀን 2019"), Gregorian ("27 Nov 2026", "2026-11-27"), or both. */
export function dateValue(shown: string): number | null {
  const text = shown.replaceAll("\u00a0", " "); // formatDate
  const iso = text.match(/\b(\d{4})-(\d{2})-(\d{2})\b/);
  if (iso) return day(`${iso[1]}-${iso[2]}-${iso[3]}`);
  const ethiopian = text.match(/^\s*([^\s\d,]+)\s+(\d{1,2})(?:,| ቀን)\s+(\d{4})/u);
  if (ethiopian) {
    const name = ethiopian[1] ?? "";
    const month = Math.max(MONTHS_EN.indexOf(name), MONTHS_AM.indexOf(name)) + 1;
    if (month > 0) {
      try {
        return day(fromEthiopian(Number(ethiopian[3]), month, Number(ethiopian[2])));
      } catch {
        return null;
      }
    }
  }
  const gregorian = text.match(/\b(\d{1,2}) ([A-Za-z]{3,9})\.? (\d{4})\b/);
  if (gregorian) {
    const parsed = Date.parse(`${gregorian[1]} ${gregorian[2]} ${gregorian[3]} UTC`);
    if (!Number.isNaN(parsed)) return parsed / 86_400_000;
  }
  return null;
}

/** A plain amount or quantity: "ETB 13,000.00", "1,250", "(8,000.00)", "-75", "12.5 qt". */
export function numberValue(text: string): number | null {
  const t = text.trim().replace(/^ETB\s*/i, "").replace(/\s*(qt|pcs|kg|bag|bags|ctn|ltr|%|days?|h)$/i, "");
  const m = t.match(/^(\(?)(-?[\d,]+(?:\.\d+)?)\)?$/);
  if (!m) return null;
  const n = Number((m[2] ?? "").replaceAll(",", ""));
  return Number.isNaN(n) ? null : m[1] === "(" ? -n : n;
}

export function sortKey(text: string): SortKey {
  const clean = text.replace(/\s+/g, " ").trim();
  const n = numberValue(clean);
  if (n !== null) return { kind: "number", value: n };
  const d = dateValue(clean);
  if (d !== null) return { kind: "number", value: d };
  return { kind: "text", value: clean.toLocaleLowerCase() };
}

const collator = new Intl.Collator(undefined, { numeric: true, sensitivity: "base" });

/** Numbers before text; numbers by value; text in natural order ("SAL-2019-00009" before "SAL-2019-00010"). Empty cells last. */
export function compareKeys(a: SortKey, b: SortKey): number {
  const emptyA = a.kind === "text" && a.value === "";
  const emptyB = b.kind === "text" && b.value === "";
  if (emptyA || emptyB) return emptyA === emptyB ? 0 : emptyA ? 1 : -1;
  if (a.kind !== b.kind) return a.kind === "number" ? -1 : 1;
  return a.kind === "number" ? a.value - (b.value as number) : collator.compare(a.value, b.value as string);
}
