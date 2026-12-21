import { describe, expect, it } from "vitest";
import { formatEthiopian, fromEthiopian, toEthiopian } from "./ethiopian";
import { daysInMonth, parseEthiopian } from "./parseEthiopian";

const p = (text: string) => parseEthiopian(text, "2026-12-18"); // Tahsas 9, 2019

describe("typing an Ethiopian date", () => {
  it("reads the ways people write one", () => {
    for (const text of ["9/4/2019", "09-04-2019", "9.4.19", "9 4 2019", "9/4", "Tahsas 9, 2019", "9 tahsas 2019", "tah 9", "ታኅሣሥ 9 ቀን 2019", "ታህሳስ 9 2019", "9 ታኅሣሥ 2019 ዓ.ም."]) expect([text, p(text)]).toEqual([text, "2026-12-18"]);
  });
  it("refuses what is not one", () => {
    for (const text of ["", "9", "31/4/2019", "6/13/2018", "1/14/2019", "2026-12-18", "me 1", "hello", "1/2/3/4"]) expect([text, p(text)]).toEqual([text, null]);
  });
  it("knows Pagume, and reads back every date it writes", () => {
    expect([daysInMonth(2019, 13), daysInMonth(2018, 13), p("6/13/2019")]).toEqual([6, 5, fromEthiopian(2019, 13, 6)]);
    for (let day = Date.UTC(2023, 0, 1); day < Date.UTC(2028, 0, 1); day += 86_400_000) {
      const iso = new Date(day).toISOString().slice(0, 10);
      if (p(formatEthiopian(iso)) !== iso || p(formatEthiopian(iso, true)) !== iso) throw new Error(`${iso} ${formatEthiopian(iso, true)}`);
      const e = toEthiopian(iso);
      if (e.day > daysInMonth(e.year, e.month)) throw new Error(iso);
    }
  });
});
