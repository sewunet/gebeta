import { describe, expect, it } from "vitest";
import { compareKeys, dateValue, numberValue, sortKey } from "./sortKey";

describe("sort keys of table cells", () => {
  it("reads amounts and quantities", () => {
    expect(numberValue("ETB 13,000.00")).toBe(13000);
    expect(numberValue("(8,000.00)")).toBe(-8000);
    expect(numberValue("12.5 qt")).toBe(12.5);
    expect(numberValue("SAL-2019-00263")).toBeNull();
  });

  it("reads Ethiopian, Gregorian and combined dates as the same day", () => {
    const both = dateValue("Hidar 18, 2019\n(27 Nov 2026)");
    expect(both).toBe(dateValue("27 Nov 2026"));
    expect(dateValue("Hidar 18, 2019")).toBe(dateValue("2026-11-27"));
    expect(dateValue("27\u00a0Nov\u00a02026")).toBe(dateValue("2026-11-27"));
    expect(dateValue("ኅዳር 18 ቀን 2019")).toBe(dateValue("2026-11-27"));
    expect(dateValue("Meskerem 1, 2019")! < dateValue("Hidar 18, 2019")!).toBe(true);
  });

  it("orders numbers by value and text naturally, empty cells last", () => {
    const cells = ["SAL-2019-00010", "", "SAL-2019-00009"].map(sortKey).sort(compareKeys);
    expect(cells.map((c) => c.value)).toEqual(["sal-2019-00009", "sal-2019-00010", ""]);
    expect(["ETB 900.00", "ETB 10,000.00", "ETB 1,000.00"].map(sortKey).sort(compareKeys).map((c) => c.value)).toEqual([900, 1000, 10000]);
  });
});
