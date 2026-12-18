import { describe, expect, it } from "vitest";
import { answered, change, choose, codeOf, pays, type GuestDish, type Sent } from "./guest";

const shiro: GuestDish = { itemId: "1", name: "Shiro", section: "Wot", pays: 253, isFasting: true, isSoldOut: false };

describe("guest order", () => {
  it("reads the code of a table", () => {
    expect(codeOf("/t/AbCdEfGhIjKlMnOpQr-_12")).toBe("AbCdEfGhIjKlMnOpQr-_12");
    expect(codeOf("/t/short")).toBeUndefined();
    expect(codeOf("/training")).toBeUndefined();
  });
  it("adds up what the guest pays, add-ons per portion", () => {
    let c = choose(choose([], shiro, "a"), shiro, "b");
    expect(c).toHaveLength(1);
    c = [{ ...c[0]!, addOns: [{ name: "Extra injera", pays: 25.3 }] }];
    expect(pays(c)).toBeCloseTo(556.6);
    expect(choose(c, shiro, "c")).toHaveLength(2);
    expect(change(change(c, "a", -1), "a", -1)).toEqual([]);
    expect(change(c, "a", 50)[0]!.quantity).toBe(20);
  });
  it("keeps what is not answered, and forgets old requests", () => {
    const sent = (id: string, at: number): Sent => ({ id, kind: "Order", at, text: "", status: "Waiting" });
    const now = 10 * 3600_000;
    const r = answered([sent("old", 0), sent("a", now), sent("b", now)], [{ id: "a", status: "Refused", reason: "Closing" }], now);
    expect(r.map((s) => [s.id, s.status, s.reason])).toEqual([["a", "Refused", "Closing"], ["b", "Waiting", undefined]]);
  });
});
