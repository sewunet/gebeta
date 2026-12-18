import { describe, expect, it } from "vitest";
import type { OfferedDishDto } from "../../lib/types";
import { addDish, linePays, minutesSince, validQuantity } from "./order";

const dish = (itemId: string, price: number, guestPays = price * 1.265) => ({ itemId, price, guestPays, name: itemId }) as OfferedDishDto;
const injera = { name: "Extra injera", price: 20 };

describe("taking an order", () => {
  it("counts up a dish tapped again, but keeps one with a note or add-ons apart", () => {
    const shiro = dish("shiro", 200);
    let cart = addDish(addDish([], shiro, "a"), shiro, "b");
    expect(cart.map((l) => [l.key, l.quantity])).toEqual([["a", 2]]);
    cart = addDish(cart.map((l) => ({ ...l, note: "no salt" })), shiro, "c");
    expect(cart.map((l) => [l.key, l.quantity])).toEqual([["a", 2], ["c", 1]]);
  });

  it("shows what the guest pays for half a kilo with an add-on", () => {
    expect(linePays({ key: "a", dish: dish("kitfo", 1600), quantity: 0.5, addOns: [injera], note: "" })).toBe(1024.65);
    expect(linePays({ key: "a", dish: dish("shiro", 200, 200), quantity: 1, addOns: [injera], note: "" })).toBe(220); // prices include everything
  });

  it("adds a box per portion taken away, with tax but no service charge", () => {
    const away = { ...dish("shiro", 200, 253), net: 200, serviceCharge: 20, tax: 33, packaging: 15 };
    expect(linePays({ key: "a", dish: away, quantity: 1.5, addOns: [], note: "" })).toBe(414); // 379.50 + 2 x 17.25
    expect(linePays({ key: "a", dish: { ...away, guestPays: 200 }, quantity: 1, addOns: [], note: "" })).toBe(215);
  });

  it("accepts quantities to three decimals", () => {
    expect([0.5, 0.125, 1000, 0, -1, 0.0005, 1001, NaN].map(validQuantity)).toEqual([true, true, true, false, false, false, false, false]);
  });

  it("never shows negative minutes when the tablet's clock is behind", () => {
    expect(minutesSince("2026-12-18T10:00:00Z", Date.parse("2026-12-18T10:25:40Z"))).toBe(25);
    expect(minutesSince("2026-12-18T10:00:00Z", Date.parse("2026-12-18T09:59:00Z"))).toBe(0);
  });
});
