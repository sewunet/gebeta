import { describe, expect, it, vi } from "vitest";
vi.mock("../../lib/auth", () => ({ userManager: {} }));
import { letterCodeOf } from "../check/check";
import { clearPaper, inkBox, isFresh, passwordTypedAt } from "./seal";

describe("signing", () => {
  it("reads when the password was typed from the token, and treats an unreadable token as long ago", () => {
    const token = `a.${btoa(JSON.stringify({ auth_time: 1000 }))}.c`;
    expect([passwordTypedAt(token), passwordTypedAt("nonsense"), passwordTypedAt(undefined)]).toEqual([1_000_000, 0, 0]);
    expect([isFresh(0, 3 * 60_000), isFresh(0, 4 * 60_000)]).toEqual([true, false]);
  });

  it("keeps ink and drops paper, grey paper too", () => {
    const p = new Uint8ClampedArray([255, 255, 255, 255, 222, 220, 218, 255, 20, 30, 140, 255, 180, 40, 200, 255]);
    clearPaper(p);
    expect([p[3], p[7], p[11], p[15]]).toEqual([0, 0, 255, 255]);
    expect(inkBox(p, 2, 2)).toEqual({ left: 0, top: 1, width: 2, height: 1 });
    expect(inkBox(new Uint8ClampedArray(16), 2, 2)).toBeNull();
  });

  it("finds the code of a letter only in its own address", () => {
    expect(letterCodeOf("/v/Abc_defghijklmnopqrst-")).toBe("Abc_defghijklmnopqrst-");
    expect([letterCodeOf("/v/short"), letterCodeOf("/t/Abc_defghijklmnopqrst-"), letterCodeOf("/vat")]).toEqual([undefined, undefined, undefined]);
  });
});
