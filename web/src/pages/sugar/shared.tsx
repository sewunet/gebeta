import { useQuery } from "@tanstack/react-query";
import { useSession } from "../../app/context";
import { api } from "../../lib/api";
import type { Tone } from "../../ui/fiori";

/** The sugar estate (docs/modules/sugar.md): what the API sends. */
export type DocStatus = "Draft" | "Submitted" | "Cancelled";
export type CropStatus = "Growing" | "Harvesting" | "Harvested" | "Abandoned";
export type Stage = "LandPreparation" | "Planting" | "Cultivation" | "Irrigation" | "Harvesting";
export type WorkUnit = "Hectare" | "Hour" | "Tonne" | "Each";
export type HarvestMethod = "BurntManual" | "GreenManual" | "Mechanical";

export type CampaignDto = { id: string; companyId: string; name: string; startsOn: string; endsOn: string; isCurrent: boolean };
export type FarmSectionDto = { id: string; companyId: string; code: string; name: string; supervisor?: string | null; isActive: boolean; fields: number; netHa: number };
export type VarietyDto = { id: string; companyId: string; code: string; name: string; remark?: string | null; isActive: boolean };
export type FieldOperationDto = { id: string; companyId: string; code: string; name: string; stage: Stage; unit: WorkUnit; isMachineWork: boolean; standardRate: number; isActive: boolean };
export type MachineDto = { id: string; companyId: string; code: string; name: string; kind: string; plateNumber?: string | null; assetNumber?: string | null; ratePerHour: number;
  fuelLitresPerHour?: number | null; isActive: boolean };
export type SugarAccountsDto = { cane: string; growerPayable: string; growerAdvances: string; servicesIncome: string; levyPayable: string; withholding: string; sales: string;
  costOfSales: string };
export type SugarSettingsDto = { companyId: string; fuelPricePerLitre: number; staleAfterHours: number; materialsAccountCode: string; accounts: SugarAccountsDto;
  machineHoursPerDay: number; dryOffDays: number; plantCaneMonths: number; ratoonMonths: number };
export type CanePriceDto = { id: string; companyId: string; campaignId: string; campaignName: string; effectiveFrom: string; pricePerTonne: number; basePol?: number | null;
  premiumPerPoint: number; deductionPerPoint: number; cuttingPerTonne: number; haulagePerTonne: number; remark?: string | null };
export type SugarSetupDto = { campaigns: CampaignDto[]; sections: FarmSectionDto[]; varieties: VarietyDto[]; operations: FieldOperationDto[]; machines: MachineDto[];
  settings: SugarSettingsDto; stockInstalled: boolean; prices: CanePriceDto[]; ledgerInstalled: boolean; products: MillProductDto[]; seasons: CrushingSeasonDto[] };

export type ProductKind = "Sugar" | "Molasses" | "Bagasse" | "Other";
export type StoppageCause = "Mechanical" | "Electrical" | "Process" | "NoCane" | "NoPowerOrSteam" | "Cleaning" | "Other";
export const PRODUCT_KINDS: ProductKind[] = ["Sugar", "Molasses", "Bagasse", "Other"];
export const STOPPAGE_CAUSES: StoppageCause[] = ["Mechanical", "Electrical", "Process", "NoCane", "NoPowerOrSteam", "Cleaning", "Other"];
export type MillProductDto = { id: string; companyId: string; code: string; name: string; kind: ProductKind; unitKg: number; standardCost: number; itemId?: string | null;
  itemCode?: string | null; warehouseId?: string | null; isActive: boolean };
export type CrushingSeasonDto = { id: string; companyId: string; campaignId: string; campaignName: string; startedOn?: string | null; endedOn?: string | null;
  planCaneTonnes: number; planSugarTonnes: number; planDays: number; planRecovery?: number | null; planTcd?: number | null; remark?: string | null; reports: number;
  caneCrushed: number; sugarTonnes: number };
export type StoppageDto = { cause: StoppageCause; hours: number; remark?: string | null };
export type MillOutputDto = { productId: string; productCode: string; productName: string; kind: ProductKind; unitKg: number; qty: number; tonnes: number;
  itemId?: string | null; warehouseId?: string | null; rate: number; value: number };
export type DailyMillReportDto = {
  id: string; companyId: string; number?: string | null; status: DocStatus; date: string; seasonId: string; campaignId: string; campaignName: string; caneReceived: number;
  openingYard: number; caneCrushed: number; closingYard: number; hoursCrushed: number; stoppageHours: number; stoppages: StoppageDto[]; polPercentCane?: number | null;
  purity?: number | null; fibrePercent?: number | null; outputs: MillOutputDto[]; sugarTonnes: number; molassesTonnes: number; bagasseTonnes: number; tcd?: number | null;
  timeEfficiency: number; recovery?: number | null; tcTs?: number | null; molassesPercent?: number | null; bagassePercent?: number | null; value: number;
  remark?: string | null; stockEntryId?: string | null; stockEntryNumber?: string | null;
  amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null;
};
export type MillDayDto = { date: string; seasonId?: string | null; problem?: string | null; caneReceived: number; openingYard: number; openingFrom?: string | null;
  reportId?: string | null; reportNumber?: string | null };
export type SeasonDayDto = { date: string; reportId: string; number: string; caneReceived: number; caneCrushed: number; closingYard: number; hoursCrushed: number;
  stoppageHours: number; tcd?: number | null; timeEfficiency: number; sugarTonnes: number; recovery?: number | null; caneToDate: number; sugarToDate: number;
  recoveryToDate?: number | null; planCaneToDate?: number | null };
export type SeasonReportDto = { season: CrushingSeasonDto; days: SeasonDayDto[]; caneReceived: number; caneCrushed: number; hoursCrushed: number; stoppageHours: number;
  tcd?: number | null; timeEfficiency?: number | null; sugarTonnes: number; molassesTonnes: number; bagasseTonnes: number; recovery?: number | null; tcTs?: number | null;
  canePlanPercent?: number | null; sugarPlanPercent?: number | null; stoppages: { cause: StoppageCause; hours: number; percent: number; days: number }[];
  products: { productId: string; code: string; name: string; kind: ProductKind; qty: number; tonnes: number }[] };

export type CropDto = {
  id: string; fieldId: string; cycle: number; label: string; varietyId: string; varietyCode: string; startedOn: string; areaHa: number; estimatedTch?: number | null;
  status: CropStatus; harvestStartedOn?: string | null; harvestEndedOn?: string | null; abandonedOn?: string | null; abandonReason?: string | null; ageMonths: number;
  tonnes: number; loads: number; tch?: number | null; tchm?: number | null; machineCost: number; fuelCost: number; labourCost: number; materialCost: number; totalCost: number;
  costPerHa?: number | null; costPerTonne?: number | null; procedureCode?: string | null; plannedCost: number;
};
export type CaneFieldDto = {
  id: string; companyId: string; number: string; sectionId: string; sectionCode: string; grossHa: number; netHa: number; soilType?: string | null; irrigation: string;
  canal?: string | null; village?: string | null; latitude?: number | null; longitude?: number | null; supervisor?: string | null; remark?: string | null; isActive: boolean;
  currentCrop?: CropDto | null; crops: CropDto[]; growerId?: string | null; growerName?: string | null; canalId?: string | null;
};

type Amendments = { amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null };
export type LabourLineDto = { description: string; workers: number; quantity: number; basis: "Day" | "Hour"; rate: number; amount: number };
export type MaterialLineDto = { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate: number; warehouseId?: string | null; amount: number };
export type FieldJobCardDto = Amendments & {
  id: string; companyId: string; number?: string | null; status: DocStatus; date: string; fieldId: string; fieldNumber: string; cropId?: string | null; cropLabel?: string | null;
  operationId: string; operationCode: string; operationName: string; stage: Stage; unit: WorkUnit; quantity: number; machineId?: string | null; machineCode?: string | null;
  meterStart?: number | null; meterEnd?: number | null; hours: number; machineRate: number; fuelLitres: number; fuelPricePerLitre: number; labour: LabourLineDto[];
  materials: MaterialLineDto[]; machineCost: number; fuelCost: number; labourCost: number; materialCost: number; totalCost: number; supervisor?: string | null;
  remark?: string | null; stockEntryId?: string | null; stockEntryNumber?: string | null; growerId?: string | null; chargeToGrower: boolean; paymentRunId?: string | null;
  implementId?: string | null; implementCode?: string | null; machineRateId?: string | null; expectedHours?: number | null;
};
export type WeighbridgeTicketDto = Amendments & {
  id: string; companyId: string; number?: string | null; status: DocStatus; date: string; weighedAt: string; fieldId: string; fieldNumber: string; cropId: string;
  cropLabel?: string | null; method: HarvestMethod; burntAt?: string | null; hoursSinceBurn?: number | null; isStale: boolean; haulageMachineId?: string | null;
  haulage?: string | null; trailer?: string | null; driver?: string | null; grossKg: number; tareKg: number; netKg: number; netTonnes: number; remark?: string | null;
  growerId?: string | null; factoryCut: boolean; factoryHauled: boolean; pol?: number | null; paymentRunId?: string | null;
};

export type GrowerKind = "Individual" | "Cooperative";
export type GrowerDto = {
  id: string; companyId: string; partyId: string; code: string; name: string; tin?: string | null; isSubjectToWithholding: boolean; kind: GrowerKind; cooperativeId?: string | null;
  cooperativeName?: string | null; levyPerTonne: number; payToCooperative: boolean; contractNumber?: string | null; contractDate?: string | null; landHa?: number | null;
  village?: string | null; bankName?: string | null; bankAccount?: string | null; remark?: string | null; isActive: boolean; plots: number; plotHa: number;
  advanceBalance: number; unpaid: number;
};
export type AdvanceKind = "Cash" | "Inputs" | "CarriedForward";
export type GrowerAdvanceDto = Amendments & {
  id: string; companyId: string; number?: string | null; status: DocStatus; date: string; growerId: string; growerCode: string; growerName: string; kind: AdvanceKind;
  description: string; amount: number; paidFromAccount?: string | null; recovered: number; balance: number; fromRunId?: string | null;
};
export type PaymentLineDto = {
  growerId: string; growerCode: string; growerName: string; tin?: string | null; cooperativeId?: string | null; cooperativeName?: string | null; payTo: string;
  bankName?: string | null; bankAccount?: string | null; loads: number; tonnes: number; caneValue: number; quality: number; gross: number; cutting: number; haulage: number;
  services: number; charges: number; levy: number; withholdingRatePercent: number; withholding: number; advancesRecovered: number; carriedForward: number; net: number;
  ticketIds: string[]; cardIds: string[]; recoveries: { advanceId: string; amount: number }[];
};
export type CanePaymentRunDto = Amendments & {
  id: string; companyId: string; number?: string | null; status: DocStatus; date: string; campaignId: string; campaignName: string; periodTo: string; remark?: string | null;
  lines: PaymentLineDto[]; tonnes: number; gross: number; charges: number; levy: number; withholding: number; advancesRecovered: number; carriedForward: number; net: number;
  paidOn?: string | null; paidFromAccount?: string | null; paymentReference?: string | null;
};
export type StatementKind = "Cane" | "Advance" | "Payment" | "Paid";
export type StatementLineDto = { date: string; kind: StatementKind; documentId?: string | null; number?: string | null; description: string; tonnes?: number | null;
  amount: number; owed: number };
export type GrowerStatementDto = { growerId: string; growerCode: string; growerName: string; from: string; to: string; opening: number; lines: StatementLineDto[];
  tonnes: number; gross: number; deductions: number; paid: number; owed: number; unpaidTonnes: number };

export type YieldRowDto = { fieldId: string; fieldNumber: string; sectionCode: string; cropId: string; varietyCode: string; cycle: number; label: string; areaHa: number;
  startedOn: string; harvestEndedOn?: string | null; ageMonths: number; tonnes: number; tch?: number | null; tchm?: number | null; estimatedTch?: number | null;
  tchDifference?: number | null; totalCost: number; costPerHa?: number | null; costPerTonne?: number | null; status: CropStatus };
export type YieldTotalDto = { group: string; crops: number; areaHa: number; tonnes: number; tch?: number | null; totalCost: number; costPerTonne?: number | null };
export type YieldReportDto = { campaignId: string; campaignName: string; rows: YieldRowDto[]; byVariety: YieldTotalDto[]; byCycle: YieldTotalDto[]; total: YieldTotalDto };
export type CaneSupplyRowDto = { date: string; sectionCode: string; method: HarvestMethod; loads: number; tonnes: number; staleTonnes: number };
export type CaneSupplyReportDto = { from: string; to: string; rows: CaneSupplyRowDto[]; days: { date: string; loads: number; tonnes: number; staleTonnes: number }[];
  loads: number; tonnes: number; staleTonnes: number };
export type FieldCostRowDto = { fieldId: string; fieldNumber: string; sectionCode: string; stage: Stage; cards: number; quantity: number; machineCost: number; fuelCost: number;
  labourCost: number; materialCost: number; totalCost: number };
export type FieldCostReportDto = { campaignId: string; campaignName: string; rows: FieldCostRowDto[]; machineCost: number; fuelCost: number; labourCost: number;
  materialCost: number; totalCost: number };

export const STAGES: Stage[] = ["LandPreparation", "Planting", "Cultivation", "Irrigation", "Harvesting"];
export const UNITS: WorkUnit[] = ["Hectare", "Hour", "Tonne", "Each"];
export const MACHINE_KINDS = ["Tractor", "Harvester", "GrabLoader", "Trailer", "Implement", "Other"] as const;
export const IRRIGATION = ["Furrow", "Sprinkler", "Drip", "Overhead", "Rainfed", "Other"] as const;
export const METHODS: HarvestMethod[] = ["BurntManual", "GreenManual", "Mechanical"];

export const DOC_TONE: Record<DocStatus, Tone> = { Draft: "critical", Submitted: "positive", Cancelled: "negative" };
export const CROP_TONE: Record<CropStatus, Tone> = { Growing: "positive", Harvesting: "information", Harvested: "neutral", Abandoned: "negative" };

export const ha = (value: number | null | undefined) => (value == null ? "—" : `${value.toLocaleString("en-US", { maximumFractionDigits: 2 })} ha`);
export const tonnes = (value: number | null | undefined) => (value == null ? "—" : `${value.toLocaleString("en-US", { maximumFractionDigits: 3 })} t`);
export const plain = (value: number | null | undefined, digits = 2) => (value == null ? "—" : value.toLocaleString("en-US", { maximumFractionDigits: digits }));

/** Campaigns, sections, varieties, operations, machines and the settings, for the forms' pickers. */
export function useSugarSetup() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["sugar-setup", company?.id],
    queryFn: () => api<SugarSetupDto>(`/api/sugar/setup?companyId=${company!.id}`),
    enabled: !!company,
  });
}

/** The outgrowers and cooperatives, for the pickers. */
export function useGrowers() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["sugar-growers", company?.id],
    queryFn: () => api<GrowerDto[]>(`/api/sugar/growers?companyId=${company!.id}`),
    enabled: !!company,
  });
}

export function useCaneFields() {
  const { company } = useSession();
  return useQuery({
    queryKey: ["sugar-fields", company?.id],
    queryFn: () => api<CaneFieldDto[]>(`/api/sugar/fields?companyId=${company!.id}`),
    enabled: !!company,
  });
}

/** Form fields as an object, with empty fields left out. */
export function fieldsOf(form: HTMLFormElement): Record<string, string | undefined> {
  const entries = Object.entries(Object.fromEntries(new FormData(form)) as Record<string, string>);
  return Object.fromEntries(entries.map(([k, v]) => [k, v.trim() === "" ? undefined : v.trim()]));
}

export const num = (value: string | undefined) => (value === undefined ? null : Number(value));

/** A date and a time typed on the estate, as an instant in East Africa Time (+03:00 all year). */
export const eat = (date: string, time: string) => `${date}T${time.length === 5 ? `${time}:00` : time}+03:00`;

/** The date and the time (hh:mm) in East Africa Time of an instant the API sent. */
export function eatParts(instant: string): { date: string; time: string } {
  const shifted = new Date(new Date(instant).getTime() + 3 * 3_600_000).toISOString();
  return { date: shifted.slice(0, 10), time: shifted.slice(11, 16) };
}

/** A crop's name in the reader's language, from the label the API gives ("Plant cane", "Ratoon 2"). */
export const cropName = (t: (k: string, o?: Record<string, unknown>) => string, label: string | null | undefined) =>
  !label ? "" : label === "Plant cane" ? t("sugar.plantCane") : label.startsWith("Ratoon ") ? t("sugar.ratoonN", { n: label.slice(7) }) : label;

export type BuyerChannel = "Trading" | "Distributor" | "Cooperative" | "Industrial" | "Other";
export const BUYER_CHANNELS: BuyerChannel[] = ["Trading", "Distributor", "Cooperative", "Industrial", "Other"];
export type SalePaymentMethod = "Cpo" | "BankTransfer" | "Cash";
export const PAYMENT_METHODS: SalePaymentMethod[] = ["Cpo", "BankTransfer", "Cash"];
/** Ethiopia's regions and chartered cities, for where an allocation goes. */
export const REGIONS = ["Addis Ababa", "Afar", "Amhara", "Benishangul-Gumuz", "Central Ethiopia", "Dire Dawa", "Gambela", "Harari", "Oromia", "Sidama", "Somali",
  "South Ethiopia", "South West Ethiopia", "Tigray"];
export type AllocationLineDto = { id: string; buyerId: string; buyerName: string; buyerTin?: string | null; channel: BuyerChannel; region: string; productId: string;
  productCode: string; productName: string; unitKg: number; warehouseId?: string | null; qty: number; tonnes: number; price: number; amount: number; ordered: number;
  loaded: number; balance: number };
export type SugarAllocationDto = { id: string; companyId: string; number?: string | null; status: DocStatus; periodFrom: string; periodTo: string; title: string;
  remark?: string | null; lines: AllocationLineDto[]; qty: number; tonnes: number; amount: number; ordered: number; loaded: number; balance: number; orders: number;
  amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null };
export type SalePaymentDto = { method: SalePaymentMethod; reference?: string | null; bank?: string | null; paidOn?: string | null; amount: number;
  depositAccount?: string | null; withheld: number; withholdingReceipt?: string | null };
export type GatePassSummaryDto = { id: string; number?: string | null; status: DocStatus; date: string; qty: number; truckPlate: string; driver: string };
export type LoadingOrderDto = {
  id: string; companyId: string; number?: string | null; status: DocStatus; date: string; allocationId: string; allocationNumber: string; allocationLineId: string;
  buyerId: string; buyerName: string; buyerTin?: string | null; channel: BuyerChannel; region: string; productId: string; productCode: string; productName: string;
  unitKg: number; warehouseId?: string | null; qty: number; tonnes: number; price: number; net: number; vatPercent: number; vat: number; total: number; payable: number;
  payment: SalePaymentDto; isPaid: boolean; truckPlate?: string | null; driver?: string | null; remark?: string | null; loaded: number; remaining: number;
  gatePasses: GatePassSummaryDto[]; invoiceNumber?: string | null; creditNoteNumber?: string | null;
  amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null;
};
export type SaleTermsDto = { available: number; price: number; vatPercent: number; net: number; vat: number; total: number; suggestedWithheld: number;
  withholdingRatePercent: number; withholdingThreshold: number };
export type GatePassDto = {
  id: string; companyId: string; number?: string | null; status: DocStatus; date: string; loadingOrderId: string; loadingOrderNumber: string; buyerId: string;
  buyerName: string; productId: string; productCode: string; productName: string; unitKg: number; warehouseId?: string | null; qty: number; tonnes: number;
  truckPlate: string; trailer?: string | null; driver: string; driverLicence?: string | null; checkedBy?: string | null; remark?: string | null;
  stockEntryId?: string | null; stockEntryNumber?: string | null; orderQty: number; orderLoaded: number;
  amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null;
};
export type SugarSalesRowDto = { buyerId: string; buyerName: string; channel: BuyerChannel; region: string; productCode: string; productName: string; allocated: number;
  qty: number; tonnes: number; net: number; vat: number; loaded: number; orders: number };
export type SugarSalesReportDto = { from: string; to: string; rows: SugarSalesRowDto[]; tonnes: number; net: number; vat: number; loadedTonnes: number;
  byRegion: { key: string; tonnes: number; net: number }[]; byChannel: { key: string; tonnes: number; net: number }[] };
