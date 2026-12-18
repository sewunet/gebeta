import { describe, expect, it } from "vitest";
import type { OrderLineDto } from "../../lib/types";
import { change, finishes, missing, settled, shares, unbilled, type PaymentRow } from "./bill";

const row = (amount: string, rest: Partial<PaymentRow> = {}): PaymentRow => ({ key: amount, method: "Cash", amount, transactionNumber: "", tendered: "", ...rest });
const line = (id: string, quantity: number, billed = 0, cancelReason?: string) => ({ id, quantity, billed, cancelReason }) as OrderLineDto;

describe("paying a bill", () => {
  it("fills in the one amount left empty", () => {
    expect(settled(253.3, [row("200.1"), row("")]).map((r) => r.amount)).toEqual(["200.1", "53.2"]);
    expect(settled(253, [row(""), row("")]).map((r) => r.amount)).toEqual(["", ""]);
    expect(missing(253, [row("300")])).toBe(-47);
  });

  it("works out the change", () => {
    expect(change(row("53.35", { tendered: "100" }))).toBe(46.65);
    expect(change(row("53.35", { tendered: "100", method: "Card" }))).toBe(0);
  });

  it("splits equally to the santim", () => {
    expect(shares(100, 3)).toEqual([33.34, 33.33, 33.33]);
    expect(shares(591.1, 4).reduce((a, b) => a + b * 100, 0)).toBeCloseTo(59110);
  });

  it("knows when nothing is left on the order", () => {
    const lines = [line("a", 2, 1), line("b", 1, 0, "Wrong"), line("c", 0.5)];
    expect(lines.map(unbilled)).toEqual([1, 0, 0.5]);
    expect(finishes(lines, { lines: [{ orderLineId: "a", quantity: 1 }] as never })).toBe(false);
    expect(finishes(lines, { lines: [{ orderLineId: "a", quantity: 1 }, { orderLineId: "c", quantity: 0.5 }] as never })).toBe(true);
  });
});
