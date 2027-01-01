import { describe, expect, it } from "vitest";
import { readTakeOn } from "./takeOn";

const lookups = {
  members: [{ id: "m1", number: "M-0001" }, { id: "m2", number: "M-0002" }],
  loanProducts: [{ id: "lp", code: "GRP" }],
  savingsProducts: [{ id: "sp", code: "VOL" }],
};

describe("take-on files", () => {
  it("reads loans with what was repaid as one repayment on the take-on date", () => {
    const csv = "Member No;Product;Disbursed on;Principal;Term months;Repaid;Old number;Rate;Frequency\n"
      + "M-0001;GRP;14/03/2026;60,000.00;12;15000;OLD-7;18%;weekly\nM-0009;GRP;2026-01-01;1000;6\nM-0002;GRP;2026-12-30;1000;6";
    const { rows, missing } = readTakeOn("loans", csv, "2026-12-01", lookups);
    expect(missing).toEqual([]);
    expect(rows[0]!.body).toMatchObject({
      memberId: "m1", productId: "lp", disbursedOn: "2026-03-14", principal: 60_000, termMonths: 12, annualRate: 0.18, frequency: "Weekly", oldNumber: "OLD-7",
      takenOnOn: "2026-12-01", history: [{ date: "2026-12-01", amount: 15_000, reference: "OLD-7" }],
    });
    expect(rows.slice(1).map((r) => [r.line, r.error])).toEqual([[3, "member"], [4, "disbursed_on"]]);
  });

  it("reads savings balances and shares, and names missing columns", () => {
    const savings = readTakeOn("savings", "member,product,opened_on,balance\nM-0002,VOL,2020-05-01,8000", "2026-12-01", lookups);
    expect(savings.rows[0]!.body).toEqual({
      memberId: "m2", productId: "sp", openedOn: "2020-05-01", takenOnOn: "2026-12-01", history: [{ date: "2026-12-01", kind: "Deposit", amount: 8000, reference: null }],
    });
    expect(readTakeOn("shares", "member,shares\nM-0001,20\nM-0002,2.5", "2026-12-01", lookups).rows.map((r) => r.error ?? r.body)).toEqual([
      { memberId: "m1", date: "2026-12-01", shares: 20, reference: null }, "shares",
    ]);
    expect(readTakeOn("savings", "member,balance\nM-0001,10", "2026-12-01", lookups).missing).toEqual(["product", "opened_on"]);
  });
});
