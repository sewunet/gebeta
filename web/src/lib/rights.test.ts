import { describe, expect, it } from "vitest";
import { areasOf, pack, toggle, toggleArea, unpack } from "./rights";

const areas = areasOf(["core.items.read", "core.items.create", "core.items.edit", "core.roles.read", "core.roles.delete", "stock.entries.read", "stock.entries.create", "stock.entries.submit", "stock.entries.cancel", "payroll.calculator.use"]);

describe("a role's rights as a grid", () => {
  it("puts each kind of record on a row, with what removes it and its other rights", () => {
    expect(areas.map((a) => a.area)).toEqual(["core", "stock", "payroll"]);
    expect(areas[1]!.rows).toEqual([{ resource: "stock.entries", read: true, create: true, edit: false, remove: "cancel", others: ["submit"] }]);
    expect(areas[0]!.rows[1]!.remove).toBe("delete");
  });
  it("reads wildcards and writes them back, keeping rights of a module not installed", () => {
    const picked = unpack(["core.*", "stock.entries.read", "hr.leave.read"], areas);
    expect(picked).toEqual({ whole: ["core"], rights: ["core.items.read", "core.items.create", "core.items.edit", "core.roles.read", "core.roles.delete", "stock.entries.read"], unknown: ["hr.leave.read"] });
    expect(pack(picked)).toEqual(["core.*", "stock.entries.read", "hr.leave.read"]);
    expect(unpack(["*"], areas).whole).toEqual(["core", "stock", "payroll"]);
    expect(pack(unpack(["stock.entries.*"], areas))).toEqual(["stock.entries.read", "stock.entries.create", "stock.entries.submit", "stock.entries.cancel"]);
  });
  it("ticks View with any other right, and clears the record with View", () => {
    const none = { whole: [], rights: [], unknown: [] };
    const some = toggle(none, "stock.entries.cancel", true, areas);
    expect(some.rights).toEqual(["stock.entries.cancel", "stock.entries.read"]);
    expect(toggle(some, "stock.entries.read", false, areas).rights).toEqual([]);
    expect(toggle(none, "payroll.calculator.use", true, areas).rights).toEqual(["payroll.calculator.use"]);
  });
  it("ticks and clears a whole area", () => {
    const all = toggleArea({ whole: [], rights: ["core.items.read", "stock.entries.read"], unknown: [] }, areas[0]!, true);
    expect(pack(all)).toEqual(["core.*", "stock.entries.read"]);
    expect(pack(toggleArea(all, areas[0]!, false))).toEqual(["stock.entries.read"]);
  });
});
