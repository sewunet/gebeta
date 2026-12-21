import { describe, expect, it } from "vitest";
import { RECENT, withVisit, worthKeeping } from "./visits";

describe("visits", () => {
  it("puts the page just opened first, once", () => {
    const list = withVisit(withVisit([{ path: "/a" }], { path: "/b", title: "B" }), { path: "/a" });
    expect(list).toEqual([{ path: "/a" }, { path: "/b", title: "B" }]);
  });
  it("keeps a short list", () => {
    let list: { path: string }[] = [];
    for (let i = 0; i < 20; i++) list = withVisit(list, { path: `/${i}` });
    expect(list).toHaveLength(RECENT);
    expect(list[0]!.path).toBe("/19");
  });
  it("leaves out forms, printed pages and the home page", () => {
    expect(["/", "/inbox", "/accounting/invoices/new", "/letters/outgoing/1/edit", "/accounting/payments/1/voucher", "/letters/incoming/1/print"].filter(worthKeeping)).toEqual([]);
    expect(worthKeeping("/accounting/invoices/1")).toBe(true);
    expect(worthKeeping("/me/writing")).toBe(true);
  });
});
