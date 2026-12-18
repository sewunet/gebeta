import type { AddOnDto, OfferedDishDto } from "../../lib/types";

/** A dish waiting on the screen, not sent yet. */
export type CartLine = { key: string; dish: OfferedDishDto; quantity: number; addOns: AddOnDto[]; note: string };

/** Adds one portion: to the plain line of the same dish when there is one, otherwise on a line of its own. */
export function addDish(cart: CartLine[], dish: OfferedDishDto, key: string): CartLine[] {
  const same = cart.find((l) => l.dish.itemId === dish.itemId && l.addOns.length === 0 && !l.note);
  return same ? cart.map((l) => (l === same ? { ...l, quantity: round(l.quantity + 1) } : l)) : [...cart, { key, dish, quantity: 1, addOns: [], note: "" }];
}

/** What the guest pays for the line, with service charge, tax and a box per portion taken away; the server's figure after sending is the one that counts. */
export function linePays({ dish, quantity, addOns }: CartLine): number {
  const unit = dish.price + addOns.reduce((sum, a) => sum + a.price, 0);
  const box = (dish.packaging ?? 0) * Math.ceil(quantity);
  const taxed = dish.guestPays > dish.price ? 1 + dish.tax / (dish.net + dish.serviceCharge) : 1; // no service charge on the box
  return Math.round(unit * quantity * (dish.guestPays / dish.price) * 100) / 100 + (box && Math.round(box * taxed * 100) / 100);
}

/** Quantities go to three decimals (half a kilo of meat is 0.5). */
export const round = (n: number) => Math.round(n * 1000) / 1000;

export const validQuantity = (n: number) => n > 0 && n <= 1000 && round(n) === n;

export const minutesSince = (at: string, now: number) => Math.max(0, Math.floor((now - Date.parse(at)) / 60_000));
