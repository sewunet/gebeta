import { publicApi, publicPageOf, type PublicPage } from "../../lib/publicAddress";

export type GuestMenu = {
  outlet: string; table: string; isOpen: boolean; fast?: { name: string; amharicName: string };
  sections: { name: string; amharicName?: string; addOns: { name: string; amharicName?: string; pays: number }[] }[];
  dishes: { itemId: string; name: string; amharicName?: string; section: string; pays: number; isFasting: boolean; isSoldOut: boolean }[];
};
export type GuestDish = GuestMenu["dishes"][number];
export type Answer = { id: string; status: "Waiting" | "Accepted" | "Refused" | "Closed" | "Changed" | "TooMany"; reason?: string };
export type Kind = "Order" | "Waiter" | "Bill";
export type Chosen = { key: string; dish: GuestDish; quantity: number; addOns: GuestMenu["sections"][number]["addOns"]; note: string };

/** What this phone asked for, kept on it so that closing the page loses nothing. */
export type Sent = { id: string; kind: Kind; at: number; text: string; status: Answer["status"]; reason?: string };

const HOURS = 3 * 3600_000; // as long as the restaurant keeps a request

/** The code in the address of a table's QR code: /t/{code}, or /t/{institution}/{code} with several institutions. */
export const codeOf = (path: string) => publicPageOf(path, "t")?.code;

export const pays = (chosen: Chosen[]) => chosen.reduce((sum, c) => sum + (c.dish.pays + c.addOns.reduce((s, a) => s + a.pays, 0)) * c.quantity, 0);

/** One more of a dish: on its plain line when there is one. */
export function choose(chosen: Chosen[], dish: GuestDish, key: string): Chosen[] {
  const plain = chosen.find((c) => c.dish.itemId === dish.itemId && !c.addOns.length && !c.note);
  return plain ? change(chosen, plain.key, 1) : [...chosen, { key, dish, quantity: 1, addOns: [], note: "" }];
}

/** More or less of a line, from 1 to 20; below 1 it goes. */
export const change = (chosen: Chosen[], key: string, by: number) =>
  chosen.flatMap((c) => (c.key !== key ? [c] : c.quantity + by < 1 ? [] : [{ ...c, quantity: Math.min(20, c.quantity + by) }]));

/** The stored requests that still mean something, with the restaurant's answers. */
export const answered = (sent: Sent[], answers: Answer[], now: number): Sent[] =>
  sent.filter((s) => now - s.at < HOURS).map((s) => { const a = answers.find((x) => x.id === s.id); return a ? { ...s, status: a.status, reason: a.reason } : s; });

export class GuestError extends Error {
  constructor(public readonly status: number) { super(String(status)); }
}

/** Calls the API as a guest: no account and no token. */
export async function call<T>(page: PublicPage, path: string, body?: object): Promise<T> {
  const response = await fetch(publicApi(`/api/restaurant/guest/${page.code}${path}`, page.institution), body ? { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) } : undefined);
  if (!response.ok) throw new GuestError(response.status);
  return (await response.json()) as T;
}
