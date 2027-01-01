import { describe, expect, it } from "vitest";
import { documentSteps } from "./lifecycle";

const t = (key: string) => key;
const states = (status: string, end?: boolean) => documentSteps(t, status, end === undefined ? {} : { end: { label: "Paid", reached: end } }).map((s) => s.state);

describe("documentSteps", () => {
  it("ticks what is reached and marks the step to take next", () => {
    expect(states("Draft", false)).toEqual(["done", "current", "todo"]);
    expect(states("Submitted", false)).toEqual(["done", "done", "current"]);
    expect(states("Submitted", true)).toEqual(["done", "done", "done"]);
  });
  it("is finished once submitted when there is no end in view", () => {
    expect(states("Draft")).toEqual(["done", "current"]);
    expect(states("Submitted")).toEqual(["done", "done"]);
  });
  it("stops a cancelled document", () => {
    expect(documentSteps(t, "Cancelled").map((s) => [s.label, s.state])).toEqual([["status.Draft", "done"], ["status.Submitted", "done"], ["status.Cancelled", "stopped"]]);
  });
});
