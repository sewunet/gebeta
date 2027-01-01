import { beforeEach, describe, expect, it, vi } from "vitest";
import { institutionAsked, rememberedInstitution, returnPath } from "./institution";

describe("choosing the institution to sign in to", () => {
  it("reads the code in the address, in lower case", () => {
    expect(institutionAsked("?institution=%20Alpha%20&x=1")).toBe("alpha");
    expect(institutionAsked("?institution=")).toBeNull();
    expect(institutionAsked("")).toBeNull();
  });

  it("comes back to the page asked for, without the code", () => {
    expect(returnPath("/stock/items", "?institution=alpha&q=tef")).toBe("/stock/items?q=tef");
    expect(returnPath("/", "?institution=alpha")).toBe("/");
    expect(returnPath("/sales", "")).toBe("/sales");
    expect(returnPath("/accounting/invoices/1", "?institution=alpha", "#payments")).toBe("/accounting/invoices/1#payments");
    expect(returnPath("/sales", "", "#")).toBe("/sales");
  });

  describe("remembering", () => {
    const store = () => {
      const values = new Map<string, string>();
      return { getItem: (k: string) => values.get(k) ?? null, setItem: (k: string, v: string) => void values.set(k, v), removeItem: (k: string) => void values.delete(k) };
    };
    beforeEach(() => {
      vi.stubGlobal("localStorage", store());
      vi.stubGlobal("sessionStorage", store());
    });

    it("keeps each tab's own choice for the way back from Keycloak", () => {
      rememberedInstitution.set("alpha");
      localStorage.setItem("gebeta.institution", "beta"); // another tab chose beta since
      expect(rememberedInstitution.get(true)).toBe("alpha");
      expect(rememberedInstitution.get(false)).toBe("beta");
      rememberedInstitution.clear();
      expect(rememberedInstitution.get(true)).toBeNull();
    });

    it("asks again when the browser refuses storage", () => {
      vi.stubGlobal("localStorage", { getItem: () => { throw new Error("denied"); }, setItem: () => { throw new Error("denied"); }, removeItem: () => {} });
      vi.stubGlobal("sessionStorage", undefined);
      expect(() => rememberedInstitution.set("alpha")).not.toThrow();
      expect(rememberedInstitution.get(true)).toBeNull();
    });
  });
});
