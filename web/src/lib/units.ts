import type { ItemDto } from "./types";

/** How a document line was written when not in the item's stock unit; `qty` and `rate` of the line itself are always in the stock unit. */
export type Written = { unit?: string | null; unitSize?: number | null; unitQty?: number | null; unitRate?: number | null };
type Line = Written & { uom?: string; qty: number; rate?: number | null };

/** Cleans the tail binary fractions leave (0.1 × 3), keeping the ten decimals the server keeps of a rate. */
export const tidy = (n: number) => Number(n.toFixed(10));

/** How much of the stock unit one of `unit` holds ("" is the stock unit itself). */
export const sizeOf = (item: ItemDto | undefined, unit: string) => (unit && item?.units?.find((u) => u.name === unit)?.size) || 1;

/** The same price for another unit: 50 a piece is 1,200 a carton of 24. What was not typed stays empty. */
export const rateFor = (rate: string, from: number, to: number) => (rate === "" || from === to ? rate : String(tidy((Number(rate) * to) / from)));

/** What to type for the `left` still open of a line: in the unit it was written in while that comes out whole, else in the stock unit. */
export function rest(line: Line, left: number, item: ItemDto | undefined): { unit: string; qty: string; rate: string } {
  const size = line.unit ? sizeOf(item, line.unit) : 1;
  const packs = tidy(left / size);
  // Only while the item still has the unit at that size: otherwise the server would count it at today's.
  return line.unit && size === line.unitSize && Number.isInteger(packs)
    ? { unit: line.unit, qty: String(packs), rate: line.unitRate == null ? "" : String(line.unitRate) }
    : { unit: "", qty: String(tidy(left)), rate: line.rate == null ? "" : String(line.rate) };
}

/** Quantity, unit and price of a line as it was written, for showing and printing. `discount` in percent is taken off the price. */
export function written(line: Line, discount = 0): { qty: number; uom?: string; rate?: number | null; stock?: string } {
  if (!line.unit || line.unitQty == null) return { qty: line.qty, uom: line.uom, rate: line.rate };
  return { qty: line.unitQty, uom: line.unit, rate: line.unitRate == null ? line.unitRate : discount ? Number((line.unitRate * (1 - discount / 100)).toFixed(4)) : line.unitRate, stock: `${line.qty}${line.uom ? ` ${line.uom}` : ""}` };
}
