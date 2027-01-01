import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import { can, type AccountDto, type DriverDto, type FleetDocStatus, type TrackingStatusDto, type TripState, type VehicleDto, type VehicleStatus } from "../../lib/types";
import type { Tone } from "../../ui/fiori";

export const VEHICLE_KINDS = ["Car", "Pickup", "StationWagon", "Minibus", "Bus", "Truck", "Tanker", "Motorcycle", "Machinery", "Other"] as const;
export const FUEL_TYPES = ["Diesel", "Benzine", "Electric", "Other"] as const;
export const DOCUMENT_KINDS = ["AnnualInspection", "ThirdPartyInsurance", "ComprehensiveInsurance", "OperatingLicence", "Other"] as const;
export const SERVICE_KINDS = ["Service", "Repair", "Tyres", "Battery", "BodyWork", "Other"] as const;

export const VEHICLE_TONE: Record<VehicleStatus, Tone> = { Active: "positive", OutOfService: "critical", Retired: "neutral" };
export const DOC_TONE: Record<FleetDocStatus, Tone> = { Draft: "critical", Submitted: "positive", Cancelled: "negative" };
export const TRIP_TONE: Record<TripState, Tone> = { Requested: "critical", Approved: "information", Completed: "positive", Cancelled: "negative" };

/** A paper or licence: expired, due within a month, or fine. */
export const daysTone = (daysLeft: number): Tone => (daysLeft < 0 ? "negative" : daysLeft <= 30 ? "critical" : "positive");

export const km = (value: number | null | undefined) => (value == null ? "—" : `${value.toLocaleString("en-US")} km`);

export function useVehicles() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["fleet-vehicles", company?.id],
    queryFn: () => api<VehicleDto[]>(`/api/fleet/vehicles?companyId=${company!.id}`),
    enabled: !!company,
  });
}

export function useDrivers(enabled = true) {
  const { company } = useSession();
  return useQuery({
    queryKey: ["fleet-drivers", company?.id],
    queryFn: () => api<DriverDto[]>(`/api/fleet/drivers?companyId=${company!.id}`),
    enabled: !!company && enabled,
  });
}

/** Form fields as an object, with empty fields left out. */
export function fieldsOf(form: HTMLFormElement): Record<string, string | undefined> {
  const entries = Object.entries(Object.fromEntries(new FormData(form)) as Record<string, string>);
  return Object.fromEntries(entries.map(([k, v]) => [k, v.trim() === "" ? undefined : v.trim()]));
}

export const num = (value: string | undefined) => (value === undefined ? null : Number(value));

/**
 * An account to pay from (cash and bank, the 11xx accounts of the Ethiopian chart) or to charge (an expense account). Someone who may not see the chart of
 * accounts types the code; an empty field takes the default (1110 cash on hand; 6460 fuel or 6500 repairs).
 */
export function AccountPicker({ name, kind, defaultValue, placeholder }: { name: string; kind: "paidFrom" | "expense"; defaultValue?: string | null; placeholder: string }) {
  const { me, company } = useSession();
  const accounts = useQuery({
    queryKey: ["accounts", company?.id],
    queryFn: () => api<AccountDto[]>(`/api/accounting/accounts?companyId=${company!.id}`),
    enabled: !!company && can(me, "accounting.accounts.read"),
  });
  const choices = (accounts.data ?? []).filter((a) => !a.isGroup && (kind === "paidFrom" ? a.rootType === "Asset" && a.code.startsWith("11") : a.rootType === "Expense"));
  if (!choices.length) return <input name={name} defaultValue={defaultValue ?? ""} placeholder={placeholder} inputMode="numeric" />;
  return (
    <select name={name} defaultValue={defaultValue ?? ""}>
      <option value="">{placeholder}</option>
      {choices.map((a) => <option key={a.code} value={a.code}>{a.code} · {a.name}</option>)}
    </select>
  );
}

/** Whether a GPS server (Traccar) is set up; the GPS parts of Fleet stay hidden without one. */
export function useTracking() {
  const { me } = useSession();
  return useQuery({
    queryKey: ["fleet-tracking"],
    queryFn: () => api<TrackingStatusDto>("/api/fleet/tracking/status"),
    enabled: can(me, "fleet.vehicles.read") || can(me, "fleet.tracking.read"),
    staleTime: 5 * 60_000,
  });
}
