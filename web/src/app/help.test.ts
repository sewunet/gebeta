import { describe, expect, it } from "vitest";
import { GROUPS } from "./apps";
import { manualPage } from "./help";

/** The manual's sources, as website/build.mjs reads them. */
const sources = Object.keys(import.meta.glob("../../../website/manual/user/*/*.md")).map((f) => f.replace(/^.*\/user\//, "").replace(/\.md$/, ""));

describe("help", () => {
  it("opens the manual page of the screen's menu group, in the user's language", () => {
    expect(manualPage("am", "payroll")).toBe("/manual/am/payroll.html");
    expect(manualPage("en-GB", "stock")).toBe("/manual/en/stock.html");
    expect(manualPage(undefined)).toBe("/manual/en/index.html");
  });

  it("has a manual page in English and Amharic for every menu group", () => {
    const missing = ["index", ...GROUPS].flatMap((g) => ["en", "am"].filter((l) => !sources.includes(`${l}/${g}`)).map((l) => `${l}/${g}`));
    expect(missing).toEqual([]);
  });
});
