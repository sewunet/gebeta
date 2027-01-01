import { describe, expect, it } from "vitest";
import { publicAddress, publicApi, publicPageOf } from "./publicAddress";

const code = "Abc_defghijklmnopqrst-";

describe("the addresses of public pages", () => {
  it("reads the code, and the institution when the address names one", () => {
    expect(publicPageOf(`/t/${code}`, "t")).toEqual({ code, institution: undefined });
    expect(publicPageOf(`/v/alpha2/${code}/`, "v")).toEqual({ code, institution: "alpha2" });
    expect([publicPageOf(`/t/Alpha/${code}`, "t"), publicPageOf(`/v/${code}`, "t"), publicPageOf("/t/short", "t"), publicPageOf(`/t/a/b/${code}`, "t")])
      .toEqual([undefined, undefined, undefined, undefined]);
  });

  it("prints the institution in the QR code only when there is one to name", () => {
    expect(publicAddress("https://erp.example.et/", "t", code)).toBe(`https://erp.example.et/t/${code}`);
    expect(publicAddress("https://erp.example.et", "v", code, "beta")).toBe(`https://erp.example.et/v/beta/${code}`);
  });

  it("asks the API for the institution's data", () => {
    expect(publicApi(`/api/public/letters/${code}`)).toBe(`/api/public/letters/${code}`);
    expect(publicApi("/api/restaurant/guest/x/requests?ids=1", "beta")).toBe("/api/restaurant/guest/x/requests?ids=1&institution=beta");
    expect(publicApi("/api/restaurant/guest/x", "a b")).toBe("/api/restaurant/guest/x?institution=a%20b");
  });
});
