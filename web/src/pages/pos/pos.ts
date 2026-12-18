import type { KitchenTicketDto, OrderDto } from "../../lib/types";
import { isReady } from "../restaurant/kitchen";
import { round, type CartLine } from "../restaurant/order";

/** What a table on the floor says at a glance. The most urgent wins: food waiting to be carried out, then a guest who has the bill. */
export type TableState = "free" | "draft" | "busy" | "bill" | "ready";
export const tableState = (order: Pick<OrderDto, "tickets" | "billPrintedAt"> | undefined, hasDraft: boolean): TableState =>
  !order ? (hasDraft ? "draft" : "free") : isReady(order.tickets) ? "ready" : order.billPrintedAt ? "bill" : "busy";

/** The tables as they stand to each other, without the rows and columns of the plan where no table stands: more of the screen for what is tapped. */
export function closeUp<T extends { x: number; y: number }>(tables: T[]): (T & { column: number; row: number })[] {
  const rank = (values: number[]) => { const used = [...new Set(values)].sort((a, b) => a - b); return (v: number) => used.indexOf(v) + 1; };
  const column = rank(tables.map((t) => t.x)), row = rank(tables.map((t) => t.y));
  return tables.map((t) => ({ ...t, column: column(t.x), row: row(t.y) }));
}

/** Banknotes and the one-birr coin, as counted in the drawer. */
export const NOTES = [200, 100, 50, 10, 5, 1] as const;

/** What was counted, in birr: pieces of each note, and the santim coins as an amount. */
export const counted = (pieces: Record<number, string>, coins: string) =>
  Math.round((NOTES.reduce<number>((sum, n) => sum + n * (Number(pieces[n]) || 0), 0) + (Number(coins) || 0)) * 100) / 100;

/** The money a guest is likely to hand over: the exact sum, then rounded up to what the notes make. */
export function cashOffers(amount: number): number[] {
  if (amount <= 0) return [];
  const up = [10, 50, 100, 200, 500, 1000].map((n) => Math.ceil(amount / n) * n);
  return [...new Set([amount, ...up])].sort((a, b) => a - b).slice(0, 5);
}

/** One key of the number pad on what stands there: at most two decimals, no leading zeros. */
export function press(value: string, key: string): string {
  if (key === "back") return value.slice(0, -1);
  const next = key === "." ? (value.includes(".") ? value : `${value || "0"}.`) : value === "0" ? key : value + key;
  return amountText(next) ?? value;
}

/** What may stand in an amount field, or nothing when it is no amount. */
export const amountText = (text: string): string | undefined => (/^\d{0,8}(\.\d{0,2})?$/.test(text) ? text : undefined);

/** Adds a ready-made note, or takes it away again. */
export function toggleNote(note: string, quick: string): string {
  const parts = note.split(",").map((x) => x.trim()).filter(Boolean);
  return (parts.includes(quick) ? parts.filter((x) => x !== quick) : [...parts, quick]).join(", ");
}

/** Dishes chosen on this device and not sent yet. `sent` is set from sending until an answer comes: then exactly that is sent again, never something changed. */
export type Draft = {
  id: string; sendKey: string; at: number; cart: CartLine[]; guests: number; waiterId: string; name: string; phone: string; address: string; note: string;
  sent?: { path: string; body: object };
};
const DRAFT = "gebeta.draft.", KEPT = 12 * 3600_000;

export const newDraft = (): Draft => ({ id: crypto.randomUUID(), sendKey: crypto.randomUUID(), at: Date.now(), cart: [], guests: 2, waiterId: "", name: "", phone: "", address: "", note: "" });

type Store = Pick<Storage, "getItem" | "setItem" | "removeItem" | "key" | "length">;

export function readDraft(key: string, store: Store = sessionStorage, now = Date.now()): Draft | undefined {
  try {
    const d = JSON.parse(store.getItem(DRAFT + key) ?? "null") as Draft | null;
    return d && now - d.at < KEPT ? d : undefined;
  } catch { return undefined; }
}

export function keepDraft(key: string, d: Draft, store: Store = sessionStorage) {
  if (d.cart.length > 0 || d.sent) store.setItem(DRAFT + key, JSON.stringify(d));
  else store.removeItem(DRAFT + key);
}

/** Drops the drafts whose order has arrived after all, so that its dishes are not offered for sending once more when the table is free again. */
export function dropArrived(orders: Pick<OrderDto, "id">[], store: Store = sessionStorage) {
  const keys = Array.from({ length: store.length }, (_, i) => store.key(i)).filter((k): k is string => !!k?.startsWith(`${DRAFT}table:`) || !!k?.startsWith(`${DRAFT}new:`));
  for (const k of keys) {
    const d = readDraft(k.slice(DRAFT.length), store);
    if (!d || orders.some((o) => o.id === d.id)) store.removeItem(k);
  }
}

/** Deals tickets out over columns, each to the shortest one: the oldest stay on top and no gaps open under short tickets. */
export function spread<T>(items: T[], columns: number, height: (item: T) => number): T[][] {
  const dealt = Array.from({ length: Math.max(1, columns) }, () => ({ items: [] as T[], height: 0 }));
  for (const item of items) {
    const shortest = dealt.reduce((a, b) => (b.height < a.height ? b : a));
    shortest.items.push(item); shortest.height += height(item);
  }
  return dealt.map((c) => c.items);
}

/** Everything the kitchen still has to cook, without the dishes tapped as done, added up over the tickets: cook four shiro at once, not one by one. */
export function toCook(tickets: Pick<KitchenTicketDto, "status" | "lines">[], done: ReadonlySet<string> = new Set()) {
  const sums = new Map<string, { name: string; amharicName?: string; quantity: number }>();
  for (const t of tickets.filter((x) => x.status === "New" || x.status === "Preparing")) {
    for (const l of t.lines.filter((x) => !x.isCancelled && !done.has(x.id))) {
      const s = sums.get(l.name) ?? { name: l.name, amharicName: l.amharicName, quantity: 0 };
      sums.set(l.name, { ...s, quantity: round(s.quantity + l.quantity) });
    }
  }
  return [...sums.values()].sort((a, b) => b.quantity - a.quantity || a.name.localeCompare(b.name));
}

/** A running time as 4:07, or 1:04:07 after an hour. */
export function elapsed(from: string, now: number): string {
  const s = Math.max(0, Math.floor((now - Date.parse(from)) / 1000));
  const two = (n: number) => String(n).padStart(2, "0");
  return s < 3600 ? `${Math.floor(s / 60)}:${two(s % 60)}` : `${Math.floor(s / 3600)}:${two(Math.floor(s / 60) % 60)}:${two(s % 60)}`;
}
