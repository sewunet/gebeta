import { describe, expect, it } from "vitest";
import { readChoice, resolveTheme, THEME_KEY } from "./theme";

const store = (v: string | null) => ({ getItem: (k: string) => (k === THEME_KEY ? v : null) });

describe("theme", () => {
  it("follows the device until the user chooses", () => {
    expect(readChoice(store(null))).toBe("system");
    expect(readChoice(store("sepia"))).toBe("system");
    expect(resolveTheme("system", true)).toBe("dark");
    expect(resolveTheme("system", false)).toBe("light");
  });
  it("keeps the user's choice whatever the device says", () => {
    expect(readChoice(store("dark"))).toBe("dark");
    expect(resolveTheme("dark", false)).toBe("dark");
    expect(resolveTheme("light", true)).toBe("light");
  });
});
