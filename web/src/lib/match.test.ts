import { describe, expect, it } from "vitest";
import { fold, matching } from "./match";

const choices = [
  { value: "1", text: "V001 · Coupling type A" }, { value: "2", text: "Rift Valley Tour and Travel", search: "0040000777" },
  { value: "3", text: "ፀሐይ ንግድ", search: "0040000778" }, { value: "4", text: "Type foundry" },
];
const values = (typed: string) => matching(choices, typed).map((c) => c.value);

describe("searching the choices of a field", () => {
  it("finds by any words, in any order, and by TIN", () => {
    expect(values("travel rift")).toEqual(["2"]);
    expect(values("0777")).toEqual(["2"]);
    expect(values("nothing")).toEqual([]);
    expect(values(" ")).toHaveLength(4);
  });
  it("puts what starts with the words first", () => expect(values("type")).toEqual(["4", "1"]));
  it("takes Amharic letters of one sound as the same", () => {
    expect(values("ጸሀይ")).toEqual(["3"]);
    expect(fold("ሠላም ዓለም")).toBe(fold("ሰላም ዓለም"));
    expect(fold("ኅዳር")).toBe(fold("ህዳር"));
  });
});
