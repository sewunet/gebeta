import { describe, expect, it } from "vitest";
import { GRID_COLUMNS, freePlace, nextTableName } from "./model";

const table = (name: string, x = 0, y = 0) => ({ id: name, name, seats: 4, shape: "Square" as const, x, y });

describe("floor plan", () => {
  it("puts a new table on the first free place, on the next row when one is full", () => {
    expect(freePlace([])).toEqual({ x: 0, y: 0 });
    expect(freePlace([table("1"), table("2", 2)])).toEqual({ x: 1, y: 0 });
    expect(freePlace(Array.from({ length: GRID_COLUMNS }, (_, x) => table(String(x), x)))).toEqual({ x: 0, y: 1 });
  });

  it("numbers tables across rooms and ignores names that are not numbers", () => {
    expect(nextTableName([])).toBe("1");
    expect(nextTableName([{ tables: [table("1"), table("9")] }, { tables: [table("V1"), table("12")] }])).toBe("13");
  });
});
