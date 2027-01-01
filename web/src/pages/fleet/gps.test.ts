import { describe, expect, it } from "vitest";
import type { TFunction } from "i18next";
import { ago, toneOf } from "./gps";

const t = ((key: string, options?: { count?: number }) => (options?.count !== undefined ? `${key}:${options.count}` : key)) as unknown as TFunction;

describe("GPS helpers", () => {
  it("says what a vehicle is doing from its tracker", () => {
    expect(toneOf({ status: "offline", moving: true, ignition: true, speedKmh: 80 })).toBe("offline");
    expect(toneOf({ status: "online", moving: null, ignition: true, speedKmh: 45 })).toBe("moving");
    expect(toneOf({ status: "online", moving: false, ignition: true, speedKmh: 0 })).toBe("idle");
    expect(toneOf({ status: "online", moving: false, ignition: false, speedKmh: 1 })).toBe("stopped");
  });

  it("says how long ago a tracker was heard", () => {
    const now = Date.parse("2026-12-22T09:00:00Z");
    expect(ago(t, null, now)).toBe("—");
    expect(ago(t, "2026-12-22T08:59:40Z", now)).toBe("fleet.ago.now");
    expect(ago(t, "2026-12-22T08:45:00Z", now)).toBe("fleet.ago.minutes:15");
    expect(ago(t, "2026-12-22T03:00:00Z", now)).toBe("fleet.ago.hours:6");
    expect(ago(t, "2026-12-19T09:00:00Z", now)).toBe("fleet.ago.days:3");
  });
});
