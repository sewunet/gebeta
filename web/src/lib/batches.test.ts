import { describe, expect, it } from "vitest";
import { daysLeft, toBatchInput } from "./batches";

describe("batches", () => {
  it("counts the days to an expiry date, negative once it has passed", () => {
    expect(daysLeft("2026-12-31", "2026-12-21")).toBe(10);
    expect(daysLeft("2026-12-19", "2026-12-21")).toBe(-2);
  });

  it("sends only batches with a number and a quantity, trimmed, with empty dates left out", () => {
    expect(toBatchInput([{ number: " L-7 ", qty: "20", expiry: "2027-01-05", madeOn: "" }, { number: "", qty: "3", expiry: "", madeOn: "" }, { number: "L-8", qty: "0", expiry: "", madeOn: "" }]))
      .toEqual([{ number: "L-7", qty: 20, expiry: "2027-01-05", madeOn: null }]);
    expect(toBatchInput(undefined)).toBeUndefined();
  });
});
