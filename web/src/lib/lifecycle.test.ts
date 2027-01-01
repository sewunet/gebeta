import { describe, expect, it } from "vitest";
import { formSource, keepsParticulars, lifecycleActions, lifecycleSearch, submitOrKeepDraft } from "./lifecycle";

describe("document life cycle", () => {
  it("reads the form's starting point from the address", () => {
    expect(formSource(lifecycleSearch({}))).toEqual({ mode: "new" });
    expect(formSource(lifecycleSearch({ copy: "a" }))).toEqual({ mode: "copy", sourceId: "a" });
    expect(formSource(lifecycleSearch({ amend: "b", copy: "a" }))).toEqual({ mode: "amend", sourceId: "b" });
    expect(formSource(lifecycleSearch({ edit: "c", amend: "b" }))).toEqual({ mode: "edit", sourceId: "c" });
    expect(formSource(lifecycleSearch({ edit: 5, copy: "" }))).toEqual({ mode: "new" });
    expect([keepsParticulars("copy"), keepsParticulars("edit"), keepsParticulars("amend")]).toEqual([false, true, true]);
  });

  it("offers edit and delete on drafts, amend on cancelled documents not yet replaced", () => {
    expect(lifecycleActions({ status: "Draft" }, true)).toEqual({ edit: true, remove: true, amend: false });
    expect(lifecycleActions({ status: "Submitted" }, true)).toEqual({ edit: false, remove: false, amend: false });
    expect(lifecycleActions({ status: "Cancelled" }, true)).toEqual({ edit: false, remove: false, amend: true });
    expect(lifecycleActions({ status: "Cancelled", amendedById: "x" }, true).amend).toBe(false);
    expect(lifecycleActions({ status: "Draft" }, false)).toEqual({ edit: false, remove: false, amend: false });
  });
});

describe("submitting a draft just saved", () => {
  it("opens a new draft for editing when its submit is refused, and still reports why", async () => {
    let opened = 0;
    await expect(submitOrKeepDraft("new", () => Promise.reject(new Error("The order comes to 336,000.00 birr")), () => opened++)).rejects.toThrow("336,000.00");
    await expect(submitOrKeepDraft("amend", () => Promise.reject(new Error("refused")), () => opened++)).rejects.toThrow("refused");
    expect(opened).toBe(2);
  });

  it("leaves a draft already being edited where it is, and opens nothing when the submit goes through", async () => {
    let opened = 0;
    await expect(submitOrKeepDraft("edit", () => Promise.reject(new Error("refused")), () => opened++)).rejects.toThrow();
    expect(await submitOrKeepDraft("copy", () => Promise.resolve("LO-1"), () => opened++)).toBe("LO-1");
    expect(opened).toBe(0);
  });
});
