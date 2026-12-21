import { describe, expect, it } from "vitest";
import { decodeList, encodeList, fits } from "./listAddress";

describe("the list in the page address", () => {
  it("brings everything back, Amharic and signs included", () => {
    const a = { filters: { 0: "ሪፍት & ሸለቆ=1", 3: "" }, tab: 1, query: "0040000777 100%", sort: { column: 2, descending: true }, page: 3, view: "" };
    expect(decodeList(encodeList(a)!)).toEqual(a);
  });
  it("leaves the address alone when nothing was changed", () => {
    expect(encodeList({ filters: {}, query: "  ", page: 0 })).toBeNull();
  });
  it("ignores what it would not have written", () => {
    expect(decodeList("f1=Paid&fx=1&sort=;drop&page=-2&tab=a&q=")).toEqual({ filters: { 1: "Paid" } });
  });
  it("only gives a field a value it can hold", () => {
    expect([fits("date", "2026-12-01"), fits("date", "yesterday"), fits("date", "2026-13-40"), fits("month", "2026-13"), fits("month", "2026-12"), fits("number", "abc"), fits("text", "abc"), fits("checkbox", "on")])
      .toEqual([true, false, false, false, true, false, true, false]);
  });
});
