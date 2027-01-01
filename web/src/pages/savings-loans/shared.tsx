import { useQuery, type useQueryClient } from "@tanstack/react-query";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { can, type CostCenterDto, type LoanClass, type LoanProductDto, type LoanStatus, type MemberDto, type SavingsProductDto } from "../../lib/types";
import type { Tone } from "../../ui/fiori";

export const LOAN_TONE: Record<LoanStatus, Tone> = {
  Applied: "critical", Appraised: "critical", Approved: "information", Active: "positive", Closed: "neutral", WrittenOff: "negative", Cancelled: "negative",
  Rejected: "negative",
};
export const CLASS_TONE: Record<LoanClass, Tone> = { Pass: "positive", SpecialMention: "critical", Substandard: "negative", Doubtful: "negative", Loss: "negative" };
export const INSTALLMENT_TONE = { Paid: "positive", Overdue: "negative", Due: "critical", Upcoming: "neutral" } as const satisfies Record<string, Tone>;

/** A rate kept as a fraction (0.18) shown as a percentage (18%). */
export const pct = (rate: number, digits = 2) => `${(rate * 100).toLocaleString("en-US", { maximumFractionDigits: digits })}%`;

/** Everything a money movement changes: balances, statements, loans, the book and the collection sheet. */
export const invalidateMicrofinance = (queryClient: ReturnType<typeof useQueryClient>) =>
  void queryClient.invalidateQueries({ predicate: (q) => typeof q.queryKey[0] === "string" && q.queryKey[0].startsWith("mf-") });

export function useMembers(status = "Active", enabled = true) {
  const { company } = useSession();
  return useQuery({
    queryKey: ["mf-members", company?.id, status],
    queryFn: () => api<MemberDto[]>(`/api/microfinance/members?companyId=${company!.id}${status ? `&status=${status}` : ""}`),
    enabled: !!company && enabled,
  });
}

export function useSavingsProducts() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["mf-savings-products", company?.id],
    queryFn: () => api<SavingsProductDto[]>(`/api/microfinance/savings-products?companyId=${company!.id}`),
    enabled: !!company,
  });
}

export function useLoanProducts() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["mf-loan-products", company?.id],
    queryFn: () => api<LoanProductDto[]>(`/api/microfinance/loan-products?companyId=${company!.id}`),
    enabled: !!company,
  });
}

/** Branches are the company's cost centres: each member belongs to one, and every posting for them carries it. */
export function useBranches() {
  const { me, company } = useSession();
  return useQuery({
    queryKey: ["cost-centers", company?.id],
    queryFn: () => api<CostCenterDto[]>(`/api/core/cost-centers?companyId=${company!.id}`),
    enabled: !!company && can(me, "core.cost-centers.read"),
  });
}

/** Form fields as an object, with empty fields left out. */
export function fieldsOf(form: HTMLFormElement): Record<string, string | undefined> {
  const entries = Object.entries(Object.fromEntries(new FormData(form)) as Record<string, string>);
  return Object.fromEntries(entries.map(([k, v]) => [k, v.trim() === "" ? undefined : v.trim()]));
}

/** A percentage typed by the user (18) as the fraction the API keeps (0.18). */
export const rateOf = (value: string | undefined) => (value === undefined ? 0 : Number(value) / 100);
