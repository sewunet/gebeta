/**
 * Data hooks shared across screens. Screens import data from here, never from each other's page files, so a form in one
 * area does not pull another area's screens into its bundle.
 */
import { useQuery } from "@tanstack/react-query";
import { useSession } from "../app/context";
import { api } from "./api";
import { can, type BankAccountDto, type BlanketAgreementDto, type CashierDto, type CostCenterDto, type ItemDto, type MaterialRequestDto, type PartyDto, type PurchaseOrderDto, type RoleDto, type SalaryStructureDto, type SalesOrderDto, type UserDto, type WarehouseDto } from "./types";

/** Customers and suppliers of the selected company (kept in Core). */
export function useParties() {
  const { company } = useSession();
  return useQuery({ queryKey: ["parties", company?.id], queryFn: () => api<PartyDto[]>(`/api/core/parties?companyId=${company!.id}`), enabled: !!company });
}

/** Cost centres of the selected company (kept in Core; Main first). Empty without the permission to read them. */
export function useCostCenters() {
  const { company, me } = useSession();
  return useQuery({
    queryKey: ["cost-centers", company?.id],
    queryFn: () => api<CostCenterDto[]>(`/api/core/cost-centers?companyId=${company!.id}`),
    enabled: !!company && can(me, "core.cost-centers.read"),
  });
}

/** Items of the selected company (kept in Core). */
export function useItems() {
  const { company } = useSession();
  return useQuery({ queryKey: ["items", company?.id], queryFn: () => api<ItemDto[]>(`/api/core/items?companyId=${company!.id}`), enabled: !!company });
}

/** Warehouses, when Stock is installed and the user may see them. */
export function useWarehouses() {
  const { company, me, modules } = useSession();
  return useQuery({
    queryKey: ["warehouses", company?.id],
    queryFn: () => api<WarehouseDto[]>(`/api/stock/warehouses?companyId=${company!.id}`),
    enabled: !!company && modules.some((m) => m.id === "stock") && can(me, "stock.warehouses.read"),
  });
}

export function useBankAccounts() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["bank-accounts", company?.id],
    queryFn: () => api<BankAccountDto[]>(`/api/accounting/bank-accounts?companyId=${company!.id}`),
    enabled: !!company,
  });
}

export function useCashiers() {
  const { company } = useSession();
  return useQuery({ queryKey: ["cashiers", company?.id], queryFn: () => api<CashierDto[]>(`/api/cash/cashiers?companyId=${company!.id}`), enabled: !!company });
}

export function useBlanketAgreement(id: string | undefined) {
  return useQuery({ queryKey: ["agreement", id], queryFn: () => api<BlanketAgreementDto>(`/api/buying/agreements/${id}`), enabled: !!id });
}

export function usePurchaseOrder(id: string | undefined) {
  return useQuery({ queryKey: ["purchase-order", id], queryFn: () => api<PurchaseOrderDto>(`/api/buying/purchase-orders/${id}`), enabled: !!id });
}

export function useSalesOrder(id: string | undefined) {
  return useQuery({ queryKey: ["sales-order", id], queryFn: () => api<SalesOrderDto>(`/api/selling/sales-orders/${id}`), enabled: !!id });
}

/** Salary structures of the selected company, when Payroll is installed and the user may see them. */
export function useSalaryStructures() {
  const { company, me, modules } = useSession();
  return useQuery({
    queryKey: ["salary-structures", company?.id],
    queryFn: () => api<SalaryStructureDto[]>(`/api/payroll/structures?companyId=${company!.id}`),
    enabled: !!company && modules.some((m) => m.id === "payroll") && can(me, "payroll.structures.read"),
  });
}

/** Every user (users are not per company; their company access is a list on each). */
export function useUsers() {
  const { me } = useSession();
  return useQuery({ queryKey: ["users"], queryFn: () => api<UserDto[]>("/api/core/users"), enabled: can(me, "core.users.read") });
}

export function useRoles() {
  const { me } = useSession();
  return useQuery({ queryKey: ["roles"], queryFn: () => api<RoleDto[]>("/api/core/roles"), enabled: can(me, "core.roles.read") || can(me, "core.users.read") });
}

/** Every right that exists in this installation, for the role grid. */
export function useRightsCatalogue() {
  const { me } = useSession();
  return useQuery({ queryKey: ["rights"], queryFn: () => api<string[]>("/api/core/permissions"), enabled: can(me, "core.roles.read"), staleTime: Infinity });
}

/** A role that lets its users see every company (their company list then does not matter). */
export const seesAllCompanies = (role: RoleDto | undefined) => !!role?.permissions.some((p) => p === "*" || p === "core.*" || p === "core.companies.access-all");

/** How many unread notifications the signed-in user has, for the bell; looked at again every minute. */
export function useUnreadNotifications() {
  return useQuery({ queryKey: ["notifications", "unread"], queryFn: () => api<{ count: number }>("/api/notifications/unread-count"), refetchInterval: 60_000 });
}

/** A material request (store or purchase requisition), for the documents that fulfil it. */
export function useMaterialRequest(id?: string) {
  return useQuery({
    queryKey: ["material-request", id],
    queryFn: () => api<MaterialRequestDto>(`/api/stock/material-requests/${id}`),
    enabled: !!id,
  });
}
