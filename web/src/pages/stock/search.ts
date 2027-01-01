import { lifecycleSearch, type LifecycleSearch } from "../../lib/lifecycle";

/** Search-parameter checks for stock routes (kept apart from the pages so routing does not load them). */
export type Purpose = "Receipt" | "Issue" | "Transfer" | "Reconciliation";

export const validatePurpose = (s: Record<string, unknown>): { purpose: Purpose; po?: string; so?: string; mr?: string; ret?: boolean } & LifecycleSearch =>
  ({ ...lifecycleSearch(s), purpose: s.purpose === "Issue" || s.purpose === "Transfer" || s.purpose === "Reconciliation" ? s.purpose : "Receipt", po: typeof s.po === "string" ? s.po : undefined,
    so: typeof s.so === "string" ? s.so : undefined, mr: typeof s.mr === "string" ? s.mr : undefined, ret: s.ret === true || s.ret === "1" || s.ret === 1 ? true : undefined });

export type RequestType = "Issue" | "Purchase" | "Transfer";

export const validateRequestType = (s: Record<string, unknown>): { type: RequestType; reorder?: string } & LifecycleSearch =>
  ({ ...lifecycleSearch(s), type: s.type === "Purchase" || s.type === "Transfer" ? s.type : "Issue", reorder: typeof s.reorder === "string" ? s.reorder : undefined });

export const validateItem = (s: Record<string, unknown>): { item?: string } => ({ item: typeof s.item === "string" ? s.item : undefined });
