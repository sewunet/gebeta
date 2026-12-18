import type { ServiceType } from "../../lib/types";

/** What the till shows, kept in the address: the back button of a tablet goes back to the tables, and a reload stays where it was. */
export type PosView = { tab?: "bills" | "shift"; order?: string; table?: string; away?: Exclude<ServiceType, "DineIn"> };

const text = (v: unknown) => (typeof v === "string" && v ? v : undefined);

export const posView = (s: Record<string, unknown>): PosView => ({
  tab: s.tab === "bills" || s.tab === "shift" ? s.tab : undefined, order: text(s.order), table: text(s.table), away: s.away === "Takeaway" || s.away === "Delivery" ? s.away : undefined,
});
