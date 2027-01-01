import { describe, expect, it } from "vitest";
import { MAX_RANGE, parseSerials, shortSerials } from "./serials";

describe("parseSerials", () => {
  it("reads one per line or comma, each once whatever the case", () => {
    expect(parseSerials("AP-1\nap-2, AP-1 ;AP-3").numbers).toEqual(["AP-1", "ap-2", "AP-3"]);
  });
  it("expands a run keeping the zeros", () => {
    expect(parseSerials("AP-008..AP-011").numbers).toEqual(["AP-008", "AP-009", "AP-010", "AP-011"]);
    expect(parseSerials("7..9").numbers).toEqual(["7", "8", "9"]);
  });
  it("refuses a run backwards, too long or with another prefix", () => {
    expect(parseSerials("AP-9..AP-3").wrong).toEqual(["AP-9..AP-3"]);
    expect(parseSerials(`1..${MAX_RANGE + 1}`).wrong).toHaveLength(1);
    expect(parseSerials("AP-1..BP-3").wrong).toHaveLength(1);
  });
});

describe("shortSerials", () => {
  it("shows the first few and how many more", () => {
    expect(shortSerials(["A", "B", "C", "D", "E", "F"])).toBe("A, B, C, D +2");
    expect(shortSerials(["A"])).toBe("A");
    expect(shortSerials(null)).toBe("");
  });
});
