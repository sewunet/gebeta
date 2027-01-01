import { useQueryClient } from "@tanstack/react-query";
import type { InvoiceDto } from "../../../lib/types";
import type { Tone } from "../../../ui/fiori";
import { lifecycleSearch, type LifecycleSearch } from "../../../lib/lifecycle";

export type Kind = "Sales" | "Purchase";

/** `transport`: billing a transport order (the transporter's bill), linked back to the order once saved. */
/** `party`: the customer or supplier to start with (from their page). */
/** `edit`: a draft to change; `amend`: a cancelled invoice to correct (see lib/lifecycle). */
export const validateKind = (search: Record<string, unknown>): { kind: Kind; po?: string; so?: string; transport?: string; party?: string } & LifecycleSearch =>
  ({ kind: search.kind === "Purchase" ? "Purchase" : "Sales", po: typeof search.po === "string" ? search.po : undefined,
    so: typeof search.so === "string" ? search.so : undefined, ...lifecycleSearch(search),
    transport: typeof search.transport === "string" ? search.transport : undefined, party: typeof search.party === "string" ? search.party : undefined });

/** Everything an invoice action can change. */
export function useInvoiceRefresh() {
  const queryClient = useQueryClient();
  return () => {
    for (const key of ["invoices", "invoice", "journals", "trial-balance", "tax-reports", "bank-rec"]) void queryClient.invalidateQueries({ queryKey: [key] });
  };
}

export const isOverdue = (inv: InvoiceDto, today: string) => inv.status === "Submitted" && !inv.isReturn && inv.outstanding > 0 && inv.dueDate < today;

/** Paid, overdue or due, as the list and the object page show it. */
export function paymentState(inv: InvoiceDto, today: string): { key: string; tone: Tone } {
  if (inv.status !== "Submitted") return { key: `status.${inv.status}`, tone: inv.status === "Draft" ? "critical" : "negative" };
  if (inv.isReturn) return { key: "status.Submitted", tone: "positive" };
  if (inv.outstanding === 0) return { key: "inv.paid", tone: "positive" };
  if (isOverdue(inv, today)) return { key: "inv.overdue", tone: "negative" };
  return { key: inv.outstanding < inv.payableAmount - inv.paidAtTill ? "inv.partlyPaid" : "inv.due", tone: "information" };
}
