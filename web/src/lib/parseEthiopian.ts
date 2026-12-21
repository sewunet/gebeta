import { MONTHS_AM, MONTHS_EN, fromEthiopian, toEthiopian } from "./ethiopian";
import { fold } from "./match";

/** Days in an Ethiopian month: 30, and 5 or 6 in Pagume (6 in the year before a leap year). */
export const daysInMonth = (year: number, month: number) => (month < 13 ? 30 : year % 4 === 3 ? 6 : 5);

/**
 * An Ethiopian date as people type it, as an ISO date: 9/4/2019, 9-4-19, 9/4 (this year), Tahsas 9, 2019, ታኅሣሥ 9 ቀን 2019; null when it is not one.
 * Day first, as dates are written in Ethiopia.
 */
export function parseEthiopian(text: string, today: string): string | null {
  const clean = fold(text).replace(/ቀን|ዓ\.?\s?ም\.?|አ\.?\s?ም\.?|e\.?c\.?/g, " ").trim();
  const numbers = (clean.match(/\d+/g) ?? []).map(Number);
  const word = clean.replace(/[\d/.,\-]+/g, " ").trim();
  let day: number | undefined, month: number | undefined, year: number | undefined;
  if (word) {
    const found = [MONTHS_EN, MONTHS_AM].flatMap((names) => names.map((n, i) => ({ name: fold(n), month: i + 1 }))).filter((m) => m.name.startsWith(word));
    if (word.length < 2 || new Set(found.map((m) => m.month)).size !== 1 || numbers.length < 1 || numbers.length > 2) return null;
    month = found[0]!.month;
    [day, year] = numbers;
  } else {
    if (numbers.length < 2 || numbers.length > 3 || !/^\d+\s*[/.\-\s]\s*\d+(\s*[/.\-\s]\s*\d+)?$/.test(clean)) return null;
    [day, month, year] = numbers;
  }
  year ??= toEthiopian(today).year;
  if (year < 100) year += 2000;
  if (!day || !month || month > 13 || year < 1800 || year > 2200 || day > daysInMonth(year, month)) return null;
  return fromEthiopian(year, month, day);
}
