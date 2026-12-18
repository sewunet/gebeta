import type { KitchenTicketDto, OrderTicketDto } from "../../lib/types";

export const WARN_AFTER = 15;
export const LATE_AFTER = 30;

/** How a waiting ticket is coloured: late tickets must catch the eye across the kitchen. A ready one no longer waits for the cook. */
export function urgency(ticket: Pick<KitchenTicketDto, "status" | "allCancelled">, minutes: number): "" | "warn" | "late" | "cancelled" {
  if (ticket.allCancelled) return "cancelled";
  if (ticket.status === "Ready" || minutes < WARN_AFTER) return "";
  return minutes < LATE_AFTER ? "warn" : "late";
}

export const nextStatus = (t: Pick<KitchenTicketDto, "status" | "allCancelled">) =>
  t.allCancelled ? "Dismissed" : t.status === "New" ? "Preparing" : t.status === "Preparing" ? "Ready" : "Served";

/** Changes when a dish is cancelled, so that the paper in the kitchen is followed by one with the cancellation on it. */
export const printKey = (t: Pick<KitchenTicketDto, "id" | "lines">) => `${t.id}:${t.lines.filter((l) => l.isCancelled).length}`;

/** What a table shows: something is ready to carry out, or everything sent was served. */
export const isReady = (tickets: Pick<OrderTicketDto, "status">[]) => tickets.some((t) => t.status === "Ready");
