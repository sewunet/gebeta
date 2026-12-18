import { describe, expect, it } from "vitest";
import type { KitchenTicketDto } from "../../lib/types";
import { stillToPay } from "../restaurant/bill";
import { cashOffers, closeUp, counted, dropArrived, elapsed, keepDraft, newDraft, press, readDraft, spread, tableState, toCook, toggleNote } from "./pos";

const memory = () => {
  const m = new Map<string, string>();
  return { getItem: (k: string) => m.get(k) ?? null, setItem: (k: string, v: string) => void m.set(k, v), removeItem: (k: string) => void m.delete(k), key: (i: number) => [...m.keys()][i] ?? null, get length() { return m.size; } };
};
const ticket = (status: string) => ({ id: "t", round: 1, stationId: "s", station: "Kitchen", status: status as "New" });

describe("till", () => {
  it("shows the most urgent state of a table", () => {
    expect(tableState(undefined, false)).toBe("free");
    expect(tableState(undefined, true)).toBe("draft");
    expect(tableState({ tickets: [ticket("New")] }, true)).toBe("busy");
    expect(tableState({ tickets: [ticket("Served")], billPrintedAt: "2026-12-18T10:00:00Z" }, false)).toBe("bill");
    expect(tableState({ tickets: [ticket("Ready")], billPrintedAt: "2026-12-18T10:00:00Z" }, false)).toBe("ready");
  });
  it("closes up the empty rows and columns of the plan", () => {
    expect(closeUp([{ x: 0, y: 0 }, { x: 4, y: 0 }, { x: 2, y: 6 }]).map((t) => [t.column, t.row])).toEqual([[1, 1], [3, 1], [2, 2]]);
  });
  it("offers the sums a guest is likely to hand over", () => {
    expect(cashOffers(439.3)).toEqual([439.3, 440, 450, 500, 600]);
    expect(cashOffers(200)).toEqual([200, 500, 1000]);
    expect(cashOffers(0)).toEqual([]);
  });
  it("knows what is still to pay after a part payment", () => {
    expect(stillToPay([{ quantity: 2, billed: 2, amount: 1189.1 }, { quantity: 2, billed: 1, amount: 809.6 }, { quantity: 1, billed: 0, amount: 202.4 }, { quantity: 1, billed: 0, amount: 99, cancelReason: "Gone" }])).toBe(607.2);
  });
  it("types amounts with at most two decimals", () => {
    expect(["4", "3", "9", ".", "3", "0", "5"].reduce(press, "")).toBe("439.30");
    expect(press("", ".")).toBe("0.");
    expect(press("0", "5")).toBe("5");
    expect(press("12", "back")).toBe("1");
  });
  it("adds up the notes in the drawer", () => {
    expect(counted({ 200: "3", 50: "2", 1: "7" }, "0.75")).toBe(707.75);
    expect(counted({}, "")).toBe(0);
  });
  it("puts a ready-made note on and off", () => {
    expect(toggleNote("No salt", "Spicy")).toBe("No salt, Spicy");
    expect(toggleNote("No salt, Spicy", "No salt")).toBe("Spicy");
  });
  it("keeps dishes that are not sent, and drops them once their order is there", () => {
    const store = memory();
    const d = { ...newDraft(), sent: { path: "/x", body: {} } };
    keepDraft("table:1", d, store);
    expect(readDraft("table:1", store)?.id).toBe(d.id);
    expect(readDraft("table:1", store, Date.now() + 13 * 3600_000)).toBeUndefined();
    dropArrived([{ id: "other" }], store);
    expect(store.length).toBe(1);
    dropArrived([{ id: d.id }], store);
    expect(store.length).toBe(0);
    keepDraft("table:2", newDraft(), store); // nothing chosen: nothing to keep
    expect(store.length).toBe(0);
  });
});

describe("kitchen display", () => {
  it("adds up what is still to cook", () => {
    const line = (name: string, quantity: number, isCancelled = false) => ({ id: name, name, quantity, addOns: [], isFasting: false, isCancelled });
    const t = (status: string, lines: KitchenTicketDto["lines"]) => ({ status: status as KitchenTicketDto["status"], lines });
    expect(toCook([t("New", [line("Shiro", 2), line("Tibs", 1, true)]), t("Preparing", [line("Shiro", 1.5), line("Key wot", 1)]), t("Ready", [line("Shiro", 9)])]).map((x) => [x.name, x.quantity]))
      .toEqual([["Shiro", 3.5], ["Key wot", 1]]);
  });
  it("leaves out the dishes tapped as done", () => {
    const line = (id: string) => ({ id, name: "Shiro", quantity: 1, addOns: [], isFasting: false, isCancelled: false });
    expect(toCook([{ status: "New", lines: [line("a"), line("b")] }], new Set(["a"]))[0]?.quantity).toBe(1);
  });
  it("deals tickets to the shortest column, the oldest on top", () => {
    expect(spread([5, 1, 1, 2, 4], 3, (x) => x)).toEqual([[5], [1, 2], [1, 4]]);
    expect(spread([1, 2], 0, (x) => x)).toEqual([[1, 2]]);
  });
  it("runs its timers", () => {
    const at = "2026-12-18T10:00:00Z", now = Date.parse(at);
    expect(elapsed(at, now + 247_000)).toBe("4:07");
    expect(elapsed(at, now + 3_847_000)).toBe("1:04:07");
    expect(elapsed(at, now - 5_000)).toBe("0:00");
  });
});
