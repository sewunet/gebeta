import { describe, expect, it } from "vitest";
import type { AgeingReportDto, AgeingRow } from "../../lib/types";
import { overdueParties, yearAround } from "./waiting";

const row = (partyId: string, late: Partial<AgeingRow>): AgeingRow => ({ partyId, partyName: partyId, notDue: 100, days1To30: 0, days31To60: 0, days61To90: 0, over90: 0, total: 0, ...late });

describe("what waits", () => {
  it("takes only what is past its due date, the largest first", () => {
    const report = { kind: "Sales", asOf: "2026-12-19", rows: [row("not due", {}), row("small", { days1To30: 5 }), row("large", { days61To90: 40, over90: 2 })], totals: row("all", {}) } as AgeingReportDto;
    expect(overdueParties(report).map((r) => [r.partyId, r.amount])).toEqual([["large", 42], ["small", 5]]);
  });
  it("looks a year back and a year ahead, also from 29 February", () => {
    expect(yearAround("2026-12-19")).toEqual({ from: "2025-12-19", to: "2027-12-19" });
    expect(yearAround("2028-02-29")).toEqual({ from: "2027-02-28", to: "2029-02-28" });
  });
});
