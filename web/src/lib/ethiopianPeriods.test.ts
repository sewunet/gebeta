import { describe, expect, it } from "vitest";
import { ethiopianMonthOf, fiscalYearOf, fromEthiopian, toEthiopian } from "./ethiopian";

describe("Ethiopian periods", () => {
  it("converts Ethiopian dates back to ISO", () => {
    expect(fromEthiopian(2019, 1, 1)).toBe("2026-09-11"); // Enkutatash 2019
    expect(fromEthiopian(2016, 1, 1)).toBe("2023-09-12"); // after a Gregorian leap year
    expect(toEthiopian(fromEthiopian(2019, 13, 5))).toEqual({ year: 2019, month: 13, day: 5 });
  });

  it("gives the fiscal year from Hamle 1 to Sene 30", () => {
    expect(fiscalYearOf("2026-11-21")).toEqual({ from: "2026-07-08", to: "2027-07-07", label: "2018/19" });
  });

  it("gives an Ethiopian month, Pagume included", () => {
    expect(ethiopianMonthOf("2026-11-21")).toEqual({ from: "2026-11-10", to: "2026-12-09" }); // Hidar 2019
    expect(ethiopianMonthOf("2026-09-08")).toEqual({ from: "2026-09-06", to: "2026-09-10" }); // Pagume 2018: 5 days
  });
});
