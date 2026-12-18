import { describe, expect, it } from "vitest";
import { businessToday, hourLabel, monthLabel, periodOf } from "./report";

describe("restaurant report", () => {
  it("shows the Ethiopian clock beside the hour", () => {
    expect(["06", "07", "12", "13", "18", "19", "00"].map(hourLabel)).toEqual(
      ["06:00 (12:00)", "07:00 (1:00)", "12:00 (6:00)", "13:00 (7:00)", "18:00 (12:00)", "19:00 (1:00)", "00:00 (6:00)"]);
  });
  it("names Ethiopian months", () => {
    expect(monthLabel("2019-04", false)).toBe("Tahsas 2019");
    expect(monthLabel("2018-13", true)).toContain("2018");
  });
  it("uses Ethiopian months as periods", () => {
    expect(periodOf("month", "2026-12-18")).toEqual({ from: "2026-12-10", to: "2026-12-18" });
    expect(periodOf("lastMonth", "2026-12-18")).toEqual({ from: "2026-11-10", to: "2026-12-09" });
    expect(periodOf("lastMonth", "2026-09-15")).toEqual({ from: "2026-09-06", to: "2026-09-10" }); // Pagume
    expect(periodOf("week", "2026-12-18").from).toBe("2026-12-12");
  });
  it("is still yesterday after midnight", () => {
    expect(businessToday(Date.parse("2026-12-18T23:30:00Z"))).toBe("2026-12-18"); // 02:30 on the 19th
    expect(businessToday(Date.parse("2026-12-19T02:30:00Z"))).toBe("2026-12-19"); // 05:30
  });
});
