import { describe, expect, it } from "vitest";
import type { KitchenTicketDto } from "../../lib/types";
import { nextStatus, printKey, urgency } from "./kitchen";

const ticket = (status: KitchenTicketDto["status"], cancelled: boolean[] = [false]) =>
  ({ id: "t", status, allCancelled: cancelled.every(Boolean), lines: cancelled.map((isCancelled) => ({ isCancelled })) }) as KitchenTicketDto;

describe("kitchen tickets", () => {
  it("turns a ticket yellow, then red, until it is ready", () => {
    expect([14, 15, 30].map((m) => urgency(ticket("New"), m))).toEqual(["", "warn", "late"]);
    expect(urgency(ticket("Ready"), 45)).toBe("");
    expect(urgency(ticket("New", [true]), 2)).toBe("cancelled");
  });

  it("goes one step on, and a wholly cancelled ticket is only dismissed", () => {
    expect((["New", "Preparing", "Ready"] as const).map((s) => nextStatus(ticket(s)))).toEqual(["Preparing", "Ready", "Served"]);
    expect(nextStatus(ticket("Preparing", [true, true]))).toBe("Dismissed");
  });

  it("prints again when a dish is cancelled, not when the ticket moves on", () => {
    expect(printKey(ticket("New", [false, false]))).toBe(printKey(ticket("Ready", [false, false])));
    expect(printKey(ticket("New", [true, false]))).not.toBe(printKey(ticket("New", [false, false])));
  });
});
