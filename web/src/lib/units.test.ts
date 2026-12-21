import { describe, expect, it } from "vitest";
import type { ItemDto } from "./types";
import { rateFor, rest, sizeOf, written } from "./units";

const water = { id: "w", uom: "pcs", units: [{ name: "ctn", size: 24 }] } as ItemDto;
const line = { uom: "pcs", qty: 240, rate: 50, unit: "ctn", unitSize: 24, unitQty: 10, unitRate: 1200 };

describe("units of an item", () => {
  it("knows how much a unit holds", () => {
    expect([sizeOf(water, "ctn"), sizeOf(water, ""), sizeOf(undefined, "ctn")]).toEqual([24, 1, 1]);
  });
  it("turns a price into the price of another unit", () => {
    expect(rateFor("50", 1, 24)).toBe("1200");
    expect(rateFor("100", 24, 1)).toBe("4.1666666667");
    expect(rateFor("", 1, 24)).toBe("");
  });
  it("offers what is left in cartons while whole, else in pieces", () => {
    expect(rest(line, 120, water)).toEqual({ unit: "ctn", qty: "5", rate: "1200" });
    expect(rest(line, 100, water)).toEqual({ unit: "", qty: "100", rate: "50" });
  });
  it("uses pieces when the carton has another size now, or is gone", () => {
    expect(rest(line, 240, { ...water, units: [{ name: "ctn", size: 20 }] }).unit).toBe("");
    expect(rest(line, 240, { ...water, units: [] }).unit).toBe("");
  });
  it("shows a line as it was written, less its discount", () => {
    expect(written(line, 10)).toEqual({ qty: 10, uom: "ctn", rate: 1080, stock: "240 pcs" });
    expect(written({ uom: "kg", qty: 3, rate: 7 })).toEqual({ qty: 3, uom: "kg", rate: 7 });
  });
});
