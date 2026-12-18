import type { BillDto, OrderLineDto } from "../../lib/types";
import { round } from "./order";

export const PAYMENT_METHODS = ["Cash", "Telebirr", "CbeBirr", "Card", "BankTransfer", "Credit"] as const;
export type PaymentMethod = (typeof PAYMENT_METHODS)[number];
export type PaymentRow = { key: string; method: PaymentMethod; amount: string; transactionNumber: string; tendered: string };

/** Telebirr, CBE Birr and bank transfers are checked by their transaction number. */
export const needsTransaction = (m: PaymentMethod) => m === "Telebirr" || m === "CbeBirr" || m === "BankTransfer";

export const unbilled = (l: Pick<OrderLineDto, "quantity" | "billed" | "cancelReason">) => (l.cancelReason ? 0 : round(l.quantity - l.billed));

const santim = (s: string | number) => Math.round(Number(s) * 100);

/** What is still to be given a payment, in birr; below zero when there is too much. One row without an amount takes it all. */
export const missing = (total: number, rows: PaymentRow[]) => (santim(total) - rows.reduce((sum, r) => sum + santim(r.amount || 0), 0)) / 100;

/** The rows with the amount filled in where it was left empty, when only one is. */
export function settled(total: number, rows: PaymentRow[]): PaymentRow[] {
  const empty = rows.filter((r) => r.amount === "");
  const rest = missing(total, rows);
  return empty.length === 1 && rest > 0 ? rows.map((r) => (r === empty[0] ? { ...r, amount: String(rest) } : r)) : rows;
}

/** Cash to hand back. */
export const change = (r: PaymentRow) => (r.method === "Cash" && r.tendered !== "" ? (santim(r.tendered) - santim(r.amount || 0)) / 100 : 0);

/** The total in as many equal payments, the santim that do not divide on the first ones. */
export function shares(total: number, people: number): number[] {
  const all = santim(total), each = Math.floor(all / people);
  return Array.from({ length: people }, (_, i) => (each + (i < all - each * people ? 1 : 0)) / 100);
}

/** True when the bill pays for everything that was left on the order. */
export const finishes = (lines: OrderLineDto[], bill: Pick<BillDto, "lines">) =>
  lines.every((l) => round(unbilled(l) - (bill.lines.find((x) => x.orderLineId === l.id)?.quantity ?? 0)) <= 0);

/** What the guests still have to pay: each dish with its packaging, service charge and tax, less what is paid already. */
export const stillToPay = (lines: Pick<OrderLineDto, "quantity" | "billed" | "cancelReason" | "amount">[]) =>
  Math.round(lines.reduce((sum, l) => sum + (l.amount * unbilled(l)) / l.quantity, 0) * 100) / 100;
