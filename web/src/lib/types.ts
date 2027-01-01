import type { Written } from "./units";

// The API's response shapes (see the *.Contracts projects).

export type ModuleDto = { id: string; name: string; version: string; enhances: string[] };
export type MeDto = {
  id: string; username: string; email?: string; fullName?: string; language: "en" | "am";
  calendar: "Ethiopian" | "Gregorian" | "Both"; defaultCompanyId?: string; roles: string[]; permissions: string[];
  accessAllCompanies: boolean; companyIds: string[]; employeeId?: string;
};
export type CompanyDto = {
  id: string; name: string; abbreviation: string; legalForm: string; tin: string; vatRegistrationNumber?: string; tradeLicenseNumber?: string;
  defaultCurrency: string; fiscalYearType: string; timeZone: string; turnoverTax?: TurnoverTaxMode; isImporter?: boolean;
};
export type TurnoverTaxMode = "NotCharged" | "Charged" | "ChargedServicesAtLowerRate";
export const TURNOVER_TAX_MODES: TurnoverTaxMode[] = ["NotCharged", "Charged", "ChargedServicesAtLowerRate"];
export type EmployeeDto = {
  id: string; companyId: string; number: string; firstName: string; fatherName: string; grandfatherName?: string;
  fullName: string; gender: string; dateOfJoining: string; dateOfLeaving?: string; status: string; tin?: string;
};
export type SalaryComponentDto = {
  name: string; abbreviation: string; type: "Earning" | "Deduction" | "EmployerContribution"; formula?: string | null; amount?: number | null;
  condition?: string | null; isTaxable: boolean; dependsOnPaymentDays: boolean;
};
/** A salary structure; `variables` are the pay values (besides the base) every assignment gives its formulas. */
export type SalaryStructureDto = { id: string; companyId: string; name: string; isActive: boolean; components: SalaryComponentDto[]; variables?: string[] };
export type SalaryStructureAssignmentDto = {
  id: string; employeeId: string; structureId: string; base: number; fromDate: string; values?: Record<string, number>; gradeId?: string | null; gradeCode?: string | null; step?: number | null;
};
export type SalaryGradeDto = { id: string; companyId: string; code: string; name: string; rank: number; isActive: boolean; steps: number[] };
export type ScalePlacementDto = {
  employeeId: string; employeeNumber: string; employeeName: string; gradeId: string; gradeCode: string; gradeName: string; step: number; steps: number; base: number;
  nextStepBase?: number | null; since: string;
};
export type ScaleChangeDto = { fromDate: string; changed: { employeeId: string; gradeCode: string; fromStep: number; toStep: number; fromBase: number; toBase: number }[]; skipped: string[] };
export type SalaryLineDto = { component: string; abbreviation: string; type: string; amount: number; formula?: string };
export type SalarySlipDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeNumber: string; employeeName: string;
  periodStart: string; periodEnd: string; ethiopianPeriod: string; status: string; structureName: string; base: number;
  paymentDays: number; totalWorkingDays: number; lines: SalaryLineDto[]; grossPay: number; taxableEarnings: number;
  totalDeductions: number; netPay: number; employerContributions: number; taxTable: string;
  /** Paid in the previous system and kept as history: posts nothing, cannot be cancelled. */
  isHistory?: boolean;
};
export type SalaryCalculationDto = {
  lines: SalaryLineDto[]; grossPay: number; taxableEarnings: number; totalDeductions: number; netPay: number;
  employerContributions: number; taxTable: string;
};
export type PayrollRunDto = {
  id: string; number?: string; companyId: string; periodStart: string; periodEnd: string; status: string;
  slipsGenerated: boolean; slipCount: number; totalGross: number; totalNet: number;
  issues: { employeeId: string; employeeName: string; reason: string }[];
};

/** A Gebeta user; <c>isInvited</c>: set up ahead, not signed in yet. */
export type UserDto = {
  id: string; username: string; email?: string; fullName?: string; isActive: boolean; roles: string[]; companyIds: string[]; isInvited?: boolean;
  /** The employee this user is, for self-service. */
  employeeId?: string;
};
export type AdditionalSalaryLineDto = { employeeId: string; employeeNumber: string; employeeName: string; amount: number; note?: string };
/** Overtime, an allowance or a deduction for many employees in one payroll month; <c>inSlips</c>: amounts already in salary slips. */
export type AdditionalSalaryDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; payrollDate: string; component: string; abbreviation: string; type: "Earning" | "Deduction";
  isTaxable: boolean; status: string; remark?: string; lines: AdditionalSalaryLineDto[]; total: number; inSlips: number;
};
export type PayFigures = { gross: number; incomeTax: number; employeePension: number; employerPension: number; net: number; paymentDays: number };
export type PayComparisonRow = {
  employeeId: string; employeeNumber: string; employeeName: string; previous?: PayFigures; current?: PayFigures;
  netChange: number; changePercent?: number; status: "Changed" | "New" | "Missing" | "Same"; flagged: boolean; reasons: string[];
};
export type PayTotals = { headcount: number; gross: number; incomeTax: number; employeePension: number; employerPension: number; net: number };
export type PayrollCheckRow = { employeeId: string; employeeNumber: string; employeeName: string; slipId: string; slipNumber?: string; check: string; severity: "Error" | "Warning"; message: string };
export type PayrollChecksDto = {
  runId: string; periodStart: string; periodEnd: string; slipsChecked: number; minimumNetSharePercent: number;
  counts: { check: string; severity: "Error" | "Warning"; employees: number }[]; rows: PayrollCheckRow[]; errors: number; warnings: number; flaggedEmployees: number;
};
export type PayrollComparisonDto = {
  runId: string; periodStart: string; periodEnd: string; previousPeriodEnd: string; hasPrevious: boolean; thresholdPercent: number;
  rows: PayComparisonRow[]; previousTotals: PayTotals; currentTotals: PayTotals; flaggedCount: number;
};
export type ComparativeRow = { code: string; name: string; current?: number; comparison?: number; change: number; changePercent?: number };
export type ComparativeReportDto = {
  companyId: string; report: "ProfitAndLoss" | "BalanceSheet"; compare: string; currentFrom: string; currentTo: string; comparisonFrom: string; comparisonTo: string;
  sections: { name: "Income" | "Expenses" | "Assets" | "Liabilities" | "Equity"; rows: ComparativeRow[]; total: ComparativeRow }[];
  summary: ComparativeRow[]; currentBalanced: boolean; comparisonBalanced: boolean; note?: string;
};
export type MyLeaveDto = { balances: LeaveBalanceDto[]; applications: LeaveApplicationDto[] };
export type RoleDto = { id: string; name: string; description?: string; isSystem: boolean; permissions: string[] };

export const can = (me: MeDto | undefined, permission: string) =>
  !!me?.permissions.some((p) => p === "*" || p === permission || (p.endsWith(".*") && permission.startsWith(p.slice(0, -1))));

/** What the user may do with one kind of record ("core.items"): each button asks for its own right. */
export const rightsOn = (me: MeDto | undefined, resource: string) => {
  const may = (action: string) => can(me, `${resource}.${action}`);
  return { create: may("create"), edit: may("edit"), delete: may("delete"), submit: may("submit"), cancel: may("cancel"), approve: may("approve") };
};

export type LeaveApplicationDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeName: string; type: string;
  fromDate: string; toDate: string; days: number; isPaid: boolean; reason?: string; status: string; approvedBy?: string;
};
export type LeaveBalanceDto = { type: string; allocated: number; taken: number; balance: number };
export type AttendanceDto = { employeeId: string; date: string; status: string };
export type CashierDto = {
  id: string; companyId: string; code: string; name: string; type: string; status: string; cashAccountCode: string;
  autoTopUp: boolean; maxTransaction?: number; maxWithdrawal?: number; maxDeposit?: number; balance: number;
};
export type CashLedgerEntryDto = { date: string; kind: string; sourceNumber: string; description: string; amount: number; balanceAfter: number };
export type PettyCashRequestDto = AmendmentLinks & {
  id: string; number?: string; cashierId: string; cashierName: string; requestedAmount: number; balanceWhenRequested: number;
  createdBySystem: boolean; status: string; fundingFrom?: string; sourceAccountCode?: string; fundingCashierId?: string;
  approvedBy?: string; rejectionReason?: string;
};
export type CashMovementDto = { number: string; cashierId: string; kind: string; amount: number; balanceAfter: number; topUpRequest?: PettyCashRequestDto };
export type AccountDto = { id: string; code: string; name: string; rootType: string; isGroup: boolean; parentId?: string };
export type JournalLineDto = { accountCode: string; accountName: string; debit: number; credit: number; description?: string; costCenterId?: string };
export type JournalEntryDto = {
  id: string; number?: string; companyId: string; postingDate: string; remark: string; source: string; sourceNumber?: string;
  status: string; lines: JournalLineDto[]; totalDebit: number; totalCredit: number;
} & AmendmentLinks;
/** A corrected document names the cancelled one it replaces; the cancelled one names its replacement. */
export type AmendmentLinks = { amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null };
export type TrialBalanceDto = {
  companyId: string; asOf: string; totalDebit: number; totalCredit: number;
  rows: { code: string; name: string; rootType: string; debit: number; credit: number; balance: number }[];
};

export type PartyDto = { id: string; companyId: string; name: string; type: "Customer" | "Supplier" | "Both"; tin?: string; vatRegistrationNumber?: string; phone?: string; creditLimit?: number | null;
  transactionType: TransactionType };
/** B2B and B2G dealings are withheld on; B2C and G2C never. */
export type TransactionType = "B2B" | "B2G" | "B2C" | "G2C";
export const TRANSACTION_TYPES: TransactionType[] = ["B2B", "B2G", "B2C", "G2C"];
export const withholdingApplies = (t: TransactionType | undefined) => t !== "B2C" && t !== "G2C";
/** What an invoice comes to while it is typed (POST /api/accounting/invoices/totals). */
export type InvoiceTotalsDto = { netTotal: number; vatAmount: number; totAmount: number; grandTotal: number; withholdingAmount: number; withholdingRatePercent: number; payableAmount: number };
export type RecurringJournalLineDto = { accountCode: string; debit: number; credit: number; description?: string | null; costCenterId?: string | null };
export type RecurringInvoiceLineDto = { description: string; quantity: number; rate: number; accountCode: string; isService: boolean; vatApplicable: boolean; itemId?: string | null };
/** A recurring journal or invoice (GET /api/accounting/recurring). */
export type RecurringDocumentDto = {
  id: string; companyId: string; name: string; kind: "Journal" | "SalesInvoice" | "PurchaseInvoice"; calendar: "Ethiopian" | "Gregorian";
  frequency: "Monthly" | "Quarterly" | "HalfYearly" | "Yearly"; dayOfMonth: number; startDate: string; endDate?: string | null; nextDate?: string | null; isActive: boolean;
  partyId?: string | null; partyName?: string | null; customerWithholds: boolean; dueDays: number; remark?: string | null;
  journalLines: RecurringJournalLineDto[]; invoiceLines: RecurringInvoiceLineDto[]; amount: number; lastDate?: string | null; lastNumber?: string | null;
  generatedCount: number; dueDates: string[];
};
export type RecurringRunDto = {
  asOf: string; created: { templateId: string; name: string; date: string; kind: string; documentId: string; number?: string }[];
  failed: { templateId: string; name: string; date: string; message: string }[];
};
export type WorkstationCostComponentDto = { name: string; kind: string; quantityPerHour: number; rate: number; unit?: string | null; costPerHour: number; accountCode?: string | null; costCenterId?: string | null };
export type WorkstationDto = { id: string; companyId: string; code: string; name: string; machines: number; isActive: boolean; components: WorkstationCostComponentDto[]; hourRate: number };
export type BomMaterialDto = {
  itemId: string; itemCode: string; itemName: string; uom: string; qty: number; estimateRate?: number | null; rate: number; amount: number;
  source: "SubAssembly" | "Valuation" | "Estimate" | "None"; subBomId?: string | null;
};
export type BomOperationDto = { sequence: number; name: string; workstationId: string; workstationCode: string; minutes: number; hourRate: number; amount: number };
export type BomOutputDto = { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; kind: "ByProduct" | "Scrap"; rate: number; amount: number };
/** A bill of materials with its cost (GET /api/manufacturing/boms). */
export type BomDto = {
  id: string; companyId: string; name: string; itemId: string; itemCode: string; itemName: string; uom: string; version: number; quantity: number;
  status: "Draft" | "Submitted" | "Inactive"; isDefault: boolean; remark?: string | null; materials: BomMaterialDto[]; operations: BomOperationDto[]; outputs: BomOutputDto[];
  materialCost: number; operatingCost: number; outputCredit: number; totalCost: number; unitCost: number; costProblem?: string | null;
};
export type JobCardTimeLogDto = { employeeId?: string | null; operator: string; from: string; to: string; minutes: number; completedQty: number };
export type JobCardDto = {
  id: string; name: string; workOrderId: string; workOrderName: string; sequence: number; operationName: string; workstationId: string; workstationCode: string; machine: number;
  forQty: number; plannedMinutes: number; actualMinutes: number; completedQty: number; status: "Open" | "InProgress" | "Completed" | "Cancelled"; timeLogs: JobCardTimeLogDto[];
};
export type WorkOrderDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; itemId: string; itemCode: string; itemName: string; uom: string; bomId: string; bomName: string; quantity: number;
  producedQty: number; plannedStart: string; status: string; state: "Draft" | "NotStarted" | "InProcess" | "Completed" | "Stopped" | "Cancelled"; remark?: string | null;
  materials: { itemId: string; itemCode: string; itemName: string; uom: string; requiredQty: number; usedQty: number; rate: number; plannedAmount: number; usedAmount: number }[];
  operations: { sequence: number; name: string; workstationId: string; workstationCode: string; machines: number; plannedMinutes: number; actualMinutes: number; hourRate: number; plannedCost: number; actualCost: number }[];
  jobCards: JobCardDto[]; plannedCost: number; plannedMaterialCost: number; usedMaterialCost: number; plannedOperatingCost: number; actualOperatingCost: number;
  stockTracked: boolean; issuedValue: number; absorbedOperatingCost: number; receivedValue: number; varianceValue: number; wipBalance: number;
  outputs?: { itemId: string; itemCode: string; itemName: string; uom: string; expectedQty: number; kind: string; rate: number }[];
  movements?: { kind: "Issue" | "Receipt" | "Overhead" | "Variance"; number: string; date: string; value: number; stockEntryId?: string | null }[];
};
export type MaintenanceDepartmentDto = { id: string; companyId: string; code: string; name: string; isActive: boolean };
export type MaintenanceRequestDto = {
  id: string; number: string; companyId: string; requestDate: string; type: "Breakdown" | "Preventive" | "Overhaul" | "Improvement"; priority: "Low" | "Normal" | "High" | "Urgent";
  workstationId?: string | null; workstationCode?: string | null; equipment: string; departmentId?: string | null; departmentName?: string | null; description: string;
  requestedBy?: string | null; status: "Open" | "InProgress" | "Completed" | "Cancelled"; downFrom?: string | null; downTo?: string | null; downtimeHours?: number | null;
  completionNote?: string | null; labour: { employeeId: string; employeeName: string; date: string; hours: number; note?: string | null }[];
  parts: { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; value: number; stockEntryNumber?: string | null; stockEntryId?: string | null }[];
  labourHours: number; partsValue: number; stockTracked: boolean; planId?: string | null;
};
export type BackPaymentMonthDto = {
  periodStart: string; periodEnd: string; ethiopianMonth: string; source: string; taxTable: string; oldGross: number; newGross: number; oldTax: number; newTax: number;
  grossArrears: number; additionalTax: number; otherDeductionsArrears: number; employerContributionsArrears: number; netArrears: number;
};
export type SalaryBackPaymentDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeNumber: string; employeeName: string; newBase: number; effectiveFrom: string; effectiveTo: string;
  payrollDate: string; reason: string; reference?: string; status: string; months: BackPaymentMonthDto[]; totalGrossArrears: number; totalAdditionalTax: number;
  totalOtherDeductions: number; totalEmployerContributions: number; netArrears: number;
  entries: { name: string; abbreviation: string; type: string; amount: number; salarySlipId?: string | null }[]; assignmentId?: string | null;
};
export type TaxTableDto = { code: string; name: string; validFrom: string; validTo?: string | null; legalSource: string; slabs: { over: number; upTo?: number | null; ratePercent: number; deduction: number }[] };
export type NamingSeriesDto = { id: string; companyId: string; documentType: string; pattern: string; example: string };
export type HolidayDto = { date: string; ethiopianDate: string; name: string; amharicName?: string | null; kind: string; companyId?: string | null };
export type CashSettingsDto = { companyId: string; enableAutoRequest: boolean; minimumBalance: number; targetBalance: number; defaultCashAccountCode: string; defaultSourceAccountCode: string };
export type LeaveRuleDto = { type: string; isPaid: boolean; counting: string; maximumDays?: number | null; usesBalance: boolean; legalBasis: string };
export type OvertimeKind = "Day" | "Night" | "RestDay" | "Holiday";
export type OvertimeLineDto = { employeeId: string; employeeNumber: string; employeeName: string; date: string; kind: OvertimeKind; hours: number; hourlyRate: number; multiplier: number; amount: number; source?: string | null };
export type OvertimeSheetDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; payrollDate: string; status: string; remark?: string | null; lines: OvertimeLineDto[]; total: number; totalHours: number;
  warnings: { employeeId: string; employeeName: string; date: string; hours: number; weekly: boolean }[]; additionalSalaryId?: string | null; additionalSalaryNumber?: string | null;
};
export type MaintenancePlanDto = {
  id: string; companyId: string; name: string; workstationId?: string | null; workstationCode?: string | null; equipment: string; departmentId?: string | null; departmentName?: string | null;
  type: MaintenanceRequestDto["type"]; priority: MaintenanceRequestDto["priority"]; work: string; everyDays?: number | null; everyRunningHours?: number | null; startDate: string;
  isActive: boolean; lastDoneAt?: string | null; openRequestId?: string | null; openRequestNumber?: string | null; runningHoursSince: number; progress: number; due: boolean; nextDate?: string | null;
};
export type BudgetPeriodDto = { index: number; label: string; from: string; to: string };
export type BudgetLineDto = { accountCode: string; accountName: string; rootType: string; costCenterId?: string | null; costCenterCode?: string | null; months: number[]; annual: number };
export type BudgetDto = {
  id: string; companyId: string; name: string; fiscalYear: string; yearStart: string; yearEnd: string; status: "Draft" | "Approved"; approvedBy?: string; approvedAt?: string;
  lines: BudgetLineDto[]; total: number; periods: BudgetPeriodDto[];
};
export type BudgetReportRowDto = {
  accountCode: string; accountName: string; costCenterCode?: string | null; budgetMonth: number; actualMonth: number; budgetToDate: number; actualToDate: number;
  variance: number; annual: number; remaining: number; percentUsed?: number | null; over: boolean; unbudgeted: boolean;
};
export type BudgetReportSectionDto = {
  name: "Income" | "Expenses" | "Capital" | "Other"; rows: BudgetReportRowDto[]; budgetMonth: number; actualMonth: number; budgetToDate: number; actualToDate: number;
  annual: number; percentUsed?: number | null;
};
export type BudgetReportDto = { budgetId: string; name: string; fiscalYear: string; period: BudgetPeriodDto; costCenterId?: string | null; sections: BudgetReportSectionDto[] };
export type InvoiceMatchLineDto = {
  itemId: string; itemCode: string; orderedQty: number; orderRate: number; receivedQty: number; billedBefore: number; invoiceQty: number; invoiceRate: number;
  againstReceipts: boolean; limit: number; issues: ("NotOnOrder" | "MoreThanReceived" | "MoreThanOrdered" | "RateAboveOrder")[];
};
/** A purchase invoice checked against its order and the goods received (GET /api/accounting/invoices/{id}/match). */
export type InvoiceMatchDto = {
  invoiceId: string; orderNumber?: string; result: "NoOrder" | "NotChecked" | "Matched" | "Differences"; problems: string[]; lines: InvoiceMatchLineDto[];
  canAccept: boolean; acceptedBy?: string; acceptedAt?: string;
};
export type CreditExposureDto = { source: string; label: string; amount: number; byDocument: Record<string, number> };
/** A customer's credit position with one more document (GET /api/core/parties/{id}/credit). */
export type CreditCheckDto = {
  customerId: string; customerName: string; limit?: number | null; parts: CreditExposureDto[]; exposure: number; thisDocument: number; after: number; overLimit: boolean; canOverride: boolean;
};
export type InvoiceLineDto = Written & { description: string; quantity: number; rate: number; amount: number; accountCode: string; isService: boolean; vatApplicable: boolean; itemId?: string; itemCode?: string };
export type InvoiceDto = {
  id: string; number?: string; kind: "Sales" | "Purchase"; companyId: string; partyId: string; partyName: string; partyTin?: string; supplierInvoiceNumber?: string;
  postingDate: string; dueDate: string; status: string; lines: InvoiceLineDto[]; netTotal: number; vatAmount: number; grandTotal: number;
  withholdingAmount: number; payableAmount: number; paidAtTill: number; outstanding: number; isReturn: boolean; returnAgainstNumber?: string; isOpening: boolean; withholdingReceiptNumber?: string; orderReference?: string;
  needsPurchaseVoucher: boolean; purchaseVoucherNumber?: string; sellerName?: string; sellerIdNumber?: string; sellerAddress?: string; sellerPhone?: string; totAmount?: number;
} & AmendmentLinks;
export type PaymentDto = {
  id: string; number?: string; kind: string; partyId: string; partyName: string; invoiceId: string; invoiceNumber?: string; amount: number; postingDate: string;
  bankAccountCode: string; reference?: string; status: string; allocations?: { invoiceId: string; invoiceNumber?: string; amount: number }[];
};
export type ProposedInvoiceDto = { invoiceId: string; number?: string; supplierInvoiceNumber?: string; postingDate: string; dueDate: string; daysOverdue: number; payableAmount: number; outstanding: number };
export type ProposedSupplierDto = { partyId: string; partyName: string; partyTin?: string; total: number; invoices: ProposedInvoiceDto[] };
export type PaymentProposalDto = { dueBy: string; suppliers: ProposedSupplierDto[]; total: number };
export type PaymentRunDto = { payments: PaymentDto[]; total: number };
export type MaterialRequestDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; type: "Purchase" | "Issue" | "Transfer"; date: string; requiredBy: string; department: string; warehouseId: string;
  warehouseCode?: string; sourceWarehouseId?: string; sourceWarehouseCode?: string; remark?: string; status: string; approval: "Pending" | "Approved" | "Rejected";
  approvedBy?: string; approvedAt?: string; rejectReason?: string; isStopped: boolean; stopReason?: string;
  state: "Draft" | "AwaitingApproval" | "Rejected" | "ToFulfil" | "PartlyFulfilled" | "Fulfilled" | "Stopped" | "Cancelled";
  lines: { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; fulfilledQty: number; remainingQty: number }[];
  percentFulfilled: number; createdBy?: string; fulfilments: { id?: string; number?: string; kind: string; date: string }[];
};
export type AssetCategoryDto = {
  id: string; companyId: string; code: string; name: string; method: "StraightLine" | "DecliningBalance"; usefulLifeMonths: number; decliningRatePercent?: number;
  taxClass: string; assetAccountCode: string; accumulatedDepreciationAccountCode: string; depreciationExpenseAccountCode: string;
};
export type DepreciationScheduleRow = { label: string; end: string; amount: number; accumulatedAfter: number; bookValueAfter: number; posted: boolean };
export type AssetDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; description: string; categoryId: string; categoryName: string; availableForUse: string; tagNumber?: string;
  location?: string; custodian?: string; parentAssetId?: string; parentAssetNumber?: string; purchaseReference?: string; cost: number; residualValue: number;
  method: "StraightLine" | "DecliningBalance"; usefulLifeMonths: number; decliningRatePercent?: number; depreciationStart: string; openingAccumulatedDepreciation: number;
  accumulatedDepreciation: number; bookValue: number; depreciatedUpTo?: string; status: string; state: "Draft" | "InUse" | "FullyDepreciated" | "Disposed" | "Cancelled";
  disposedOn?: string; disposalMethod?: string; disposalProceeds?: number; disposalReason?: string; schedule?: DepreciationScheduleRow[]; onLoanId?: string;
};
export type TripRule = "None" | "Breakfast" | "Dinner";
export type PerDiemComponentDto = { name: string; sharePercent: number; tripRule: TripRule };
export type CategoryLimitDto = { categoryId: string; monthlyLimit: number };
export type PerDiemGradeDto = {
  id: string; companyId: string; code: string; name: string; dailyRate: number; bedLimitPerNight?: number | null; monthlyExpenseLimit?: number | null; isActive: boolean;
  basis: "FixedRate" | "SalaryPercent"; salaryPercent?: number | null; components: PerDiemComponentDto[]; departureAfter?: string | null; returnBefore?: string | null;
  categoryLimits: CategoryLimitDto[];
};
export type ExpenseCategoryDto = { id: string; companyId: string; name: string; accountCode: string; isActive: boolean };
export type PerDiemLineDto = { name: string; sharePercent: number; rate: number; days: number; providedFree: number; tripRuleOff: number; amount: number };
export type BranchOfficeDto = { id: string; companyId: string; name: string; address?: string | null; phone?: string | null; isActive: boolean; employees: number };
export type UserLimitDto = { companyId: string; companyName: string; activeUsers: number; maxUsers?: number | null };
export type EmployeeGradeDto = { employeeId: string; gradeId: string; gradeCode: string };
export type PerDiemClaimDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; kind: "PerDiem" | "Expense"; employeeId: string; employeeName: string; gradeCode: string; date: string; purpose: string;
  destination?: string; fromDate?: string; toDate?: string; days: number; nights: number; dailyRate: number; perDiemAmount: number; hotelReceipts: number;
  bedLimitPerNight?: number | null; hotelRefund: number; expenseAmount: number; monthlyLimit?: number | null; usedThisMonth?: number | null; accountCode: string; total: number;
  status: string; state: "Draft" | "Pending" | "Approved" | "Rejected" | "Paid" | "Cancelled"; approvedBy?: string; approvedAt?: string; rejectReason?: string;
  paidOn?: string; paidFromAccountCode?: string; paymentReference?: string; advanceId?: string; advanceNumber?: string; fromAdvance?: number;
  basis?: "FixedRate" | "SalaryPercent"; salaryBase?: number | null; salaryPercent?: number | null; departureTime?: string | null; returnTime?: string | null;
  lines?: PerDiemLineDto[] | null; categoryId?: string | null; categoryName?: string | null; categoryLimit?: number | null; usedInCategory?: number | null;
  paidWithSalary?: boolean;
};
export type AdvanceSettlementDto = { id: string; date: string; kind: "Claim" | "CashReturned" | "Salary"; amount: number; reference?: string; sourceId?: string; accountCode?: string };
export type EmployeeAdvanceDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeName: string; date: string; purpose: string; amount: number; settleBy: string;
  status: string; state: "Draft" | "Pending" | "Approved" | "Rejected" | "Outstanding" | "Settled" | "Cancelled"; approvedBy?: string; approvedAt?: string;
  rejectReason?: string; paidOn?: string; paidFromAccountCode?: string; paymentReference?: string; settled: number; outstanding: number; overdue: boolean;
  settlements: AdvanceSettlementDto[];
};
export type ClearanceTemplateDto = { id: string; companyId: string; name: string; departments: string[] };
export type SeparationDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeName: string; dateOfJoining: string; noticeDate: string; reason: string;
  lastWorkingDay: string; monthlyWage: number; dailyWage: number; serviceYears: number; severancePayable: boolean; severancePayableByLaw: boolean;
  severanceOverride?: string; severanceDays: number; additionalDays: number; severanceAmount: number; leaveDays: number; leavePay: number;
  advancesOutstanding: number; netSettlement: number; status: string; state: "Draft" | "Clearance" | "Completed" | "Cancelled";
  clearance: { department: string; cleared: boolean; clearedBy?: string; clearedAt?: string; remark?: string }[]; remark?: string; completedAt?: string; completedBy?: string;
  paidThroughPayroll: boolean; severanceTaxable: boolean;
};
export type CollateralTypeDto = { id: string; companyId: string; name: string; isActive: boolean };
export type GuarantorDto = {
  fullName: string; dateOfBirth: string; subCity?: string | null; woreda?: string | null; kebele?: string | null; houseNumber?: string | null; phone?: string | null;
  placeOfWork?: string | null; monthlyIncome?: number | null;
};
export type EmployeeGuaranteeDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; kind: "ForOthers" | "OfEmployee"; employeeId: string; employeeName: string; date: string;
  beneficiary?: string | null; beneficiaryAddress?: string | null; guaranteedPerson?: string | null; amount?: number | null; guarantor?: GuarantorDto | null;
  collateralTypeId?: string | null; collateralTypeName?: string | null; collateralValue?: number | null; collateralDescription?: string | null;
  witnesses: { employeeId: string; employeeName: string; date: string }[]; remark?: string | null; status: string;
  state: "Draft" | "Active" | "Released" | "Cancelled"; releasedOn?: string | null; releaseReason?: string | null; releasedBy?: string | null;
};
export type DisciplinaryActionTypeDto = { id: string; companyId: string; name: string; kind: string; validityMonths?: number | null; isActive: boolean };
export type DisciplinaryActionDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeName: string; typeId: string; typeName: string; kind: string; date: string;
  incidentDate: string; knownOn: string; description: string; expiresOn?: string; suspensionFrom?: string; suspensionTo?: string; status: string;
  state: "Draft" | "InForce" | "Expired" | "Cancelled";
};
export type AppraisalTemplateDto = { id: string; companyId: string; name: string; criteria: { name: string; weight: number }[]; isActive: boolean };
export type ImprovementAreaDto = { id: string; name: string };
export type AppraisalDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeName: string; templateName: string; periodFrom: string; periodTo: string; reviewer?: string;
  scores: { name: string; weight: number; self?: number | null; reviewer?: number | null }[]; selfTotal?: number | null; total?: number | null; rating?: string;
  reflection?: string; selfAssessedAt?: string; improvementAreas: string[]; reviewerComment?: string; reviewedBy?: string; reviewedAt?: string; status: string;
  state: "Open" | "SelfAssessed" | "Reviewed" | "Cancelled";
};
export type LetterOfCreditDto = {
  id: string; companyId: string; number: string; supplierId: string; supplierName: string; bank: string; openingDate: string; expiryDate?: string; currency: string;
  foreignAmount: number; exchangeRate: number; orderId: string; orderNumber: string; status: string; fobValue: number; cifValue: number; landedCosts: number;
  landedValue: number; recoverableTaxes: number; marginDeposited: number; receiptId?: string; closedOn?: string; expired: boolean;
  costs: { id: string; date: string; kind: string; description?: string; amount: number; accountCode: string; paidFromAccountCode: string; reference?: string; landed: boolean }[];
};
export type TenderDto = AmendmentLinks & { status: string;
  id: string; number?: string; companyId: string; title: string; date: string; closingDate: string; technicalWeight: number; priceWeight: number;
  minimumTechnicalScore: number; twoEnvelope: boolean; committee: string[]; lines: { itemId: string; itemCode: string; itemName: string; uom: string; qty: number }[];
  criteria: { name: string; recommendedSpec?: string; meritPoints: number }[];
  bids: { id: string; supplierId: string; supplierName: string; submittedOn: string; unitPrices: number[]; total: number; criteria: { name: string; offeredSpec?: string; points?: number | null }[];
    scoredBy?: string; technicalPercent?: number | null; qualified: boolean; pricePercent?: number | null; combined?: number | null; rank?: number | null }[];
  stage: string; awardedBidId?: string; orderId?: string; orderNumber?: string; bidType: TenderBidType; bidDocumentPrice: number;
  documentSales: { id: string; supplierId: string; supplierName: string; date: string; amount: number; receiptNumber?: string; accountCode?: string }[];
};
export type TenderBidType = "Technical" | "TechnicalAndCommercial" | "Commercial";
export type SupplyPlanDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; date: string; department: string; fiscalYear: string; yearStart: string; yearEnd: string; status: string; remark?: string;
  lines: { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; estimatedRate: number; estimatedAmount: number; requestedQty: number; remainingQty: number;
    overPlan: boolean }[];
  estimatedTotal: number; unplanned: { itemId: string; itemCode: string; itemName: string; uom: string; requestedQty: number; requests: string[] }[]; createdBy?: string;
};
export type SpecificationComponentDto = { component: string; recommendedSpec?: string | null; meritPoints: number };
export type SpecificationTemplateDto = { id: string; itemId: string; itemCode: string; itemName: string; components: SpecificationComponentDto[]; totalPoints: number };
export type RouteDistanceDto = { id: string; fromWarehouseId: string; toWarehouseId: string; distanceKm: number };
export type TransportOrderDto = AmendmentLinks & { status: string;
  id: string; number?: string; companyId: string; date: string; transporterId: string; transporterName: string; plateNumber?: string; driverName?: string; driverPhone?: string;
  purchaseOrderId?: string; purchaseOrderNumber?: string; dispatchReference?: string; fromWarehouseId?: string; fromPlace?: string; toWarehouseId: string;
  distanceKm: number; ratePerQuintalKm: number; quintals?: number; amount: number; deliveredOn?: string; invoiceId?: string; invoiceNumber?: string; billStatus?: string;
  billAccountCode: string; remark?: string; stage: "Draft" | "OnTheRoad" | "Delivered" | "Billed" | "Cancelled";
  lines: { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; deliveredQty?: number }[];
  changes: { oldWarehouseId?: string; newWarehouseId: string; oldDistanceKm: number; newDistanceKm: number; oldAmount: number; newAmount: number; reason: string; changedBy: string; changedAt: string }[];
};
export type AssetTransferDto = { id: string; date: string; fromLocation?: string; toLocation?: string; fromCustodian?: string; toCustodian?: string; reason?: string; by?: string };
export type AssetLoanDto = {
  id: string; number?: string; companyId: string; ownerName: string; assetId: string; assetNumber: string; assetDescription: string; borrowerCompanyId?: string;
  borrowerName: string; startDate: string; expectedReturnDate?: string; returnedOn?: string; status: "OnLoan" | "Returned" | "Cancelled"; overdue: boolean;
  remark?: string; closeRemark?: string; direction: "Out" | "In";
};
export type AssetMovementsDto = { transfers: AssetTransferDto[]; loans: AssetLoanDto[] };
export type DepreciationRunDto = {
  id?: string; number?: string; companyId: string; label: string; start: string; end: string; status: "Posted" | "Cancelled" | "Preview"; total: number;
  lines: { assetId: string; assetNumber: string; description: string; amount: number; expenseAccountCode: string; accumulatedAccountCode: string }[];
  cancelReason?: string; postedAt?: string; postedBy?: string;
};
export type AssetRegisterDto = {
  asOf: string; rows: { categoryId: string; categoryName: string; taxClass: string; count: number; cost: number; accumulatedDepreciation: number; bookValue: number }[];
  cost: number; accumulatedDepreciation: number; bookValue: number;
};
export type VatClosingDto = {
  id?: string; companyId: string; label: string; start: string; end: string; dueDate: string; outputVat: number; inputVat: number; creditBroughtForward: number;
  offset: number; payable: number; creditCarriedForward: number; invoiceOutputVat: number; invoiceInputVat: number; status: "Preview" | "Closed" | "Paid" | "Cancelled";
  journalId?: string; journalNumber?: string; paidOn?: string; bankAccountCode?: string; paymentReference?: string; paymentJournalId?: string; paymentJournalNumber?: string;
  cancelReason?: string; closedAt?: string; closedBy?: string;
};
export type AgeingRow = { partyId: string; partyName: string; partyTin?: string; notDue: number; days1To30: number; days31To60: number; days61To90: number; over90: number; total: number };
export type LoanRepaymentDto = { date: string; amount: number; source: "Payroll" | "Manual"; reference?: string; inSlip: boolean };
export type EmployeeLoanDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; employeeId: string; employeeNumber: string; employeeName: string; kind: "Loan" | "StandingDeduction";
  component: string; abbreviation: string; principal?: number; instalment: number; startMonth: string; endMonth?: string;
  status: "Draft" | "Running" | "Paused" | "Completed" | "Cancelled"; recovered: number; balance?: number; remark?: string; repayments: LoanRepaymentDto[];
};
export type PartyStatementLine = { date: string; type: string; number?: string; documentId?: string; reference?: string; dueDate?: string; debit: number; credit: number; balance: number };
export type PartyStatementDto = {
  companyId: string; partyId: string; partyName: string; partyTin?: string; kind: "Sales" | "Purchase"; from: string; to: string; opening: number;
  lines: PartyStatementLine[]; totalDebit: number; totalCredit: number; closing: number; ageing: AgeingRow;
};
export type AgeingReportDto = { kind: string; asOf: string; rows: AgeingRow[]; totals: AgeingRow };
export type VatReportDto = {
  from: string; to: string; outputVat: number; inputVat: number; netPayable: number;
  rows: { kind: string; number?: string; date: string; partyName: string; partyTin?: string; net: number; vat: number }[];
};
export type WithholdingRow = {
  number?: string; date: string; partyName: string; partyTin?: string; taxableAmount: number; withheld: number; receiptNumber?: string; supplyType?: string; ratePercent: number;
};
export type WithholdingReceiptDto = {
  invoiceId: string; receiptNumber: string; date: string; status: string; agentName: string; agentTin: string; supplierName: string; supplierTin?: string;
  invoiceNumber?: string; supplierInvoiceNumber?: string; supplyType: string; taxableAmount: number; ratePercent: number; withheld: number;
};
export type TurnoverTaxRow = { number?: string; date: string; partyName: string; partyTin?: string; goods: number; goodsRatePercent: number; services: number; servicesRatePercent: number; tot: number };
export type TurnoverTaxReportDto = { from: string; to: string; goods: number; services: number; totalTot: number; rows: TurnoverTaxRow[] };
export type WithholdingReportDto = { from: string; to: string; totalWithheldFromSuppliers: number; totalWithheldByCustomers: number; fromSuppliers: WithholdingRow[]; byCustomers: WithholdingRow[] };
export type PeriodClosingDto = {
  id: string; label: string; start: string; end: string; status: "Closed" | "Reopened"; totalDebit: number; totalCredit: number; netProfit: number;
  closedAt: string; closedBy: string; reopenedAt?: string; reopenedBy?: string; reopenReason?: string;
};
export type PeriodClosingsDto = { companyId: string; lockDate?: string; closings: PeriodClosingDto[] };
export type ReportRow = { code: string; name: string; rootType: string; amount: number };
export type ProfitAndLossDto = { from: string; to: string; income: ReportRow[]; expenses: ReportRow[]; totalIncome: number; totalExpenses: number; netProfit: number };
export type BalanceSheetDto = {
  asOf: string; assets: ReportRow[]; liabilities: ReportRow[]; equity: ReportRow[]; unclosedProfit: number;
  totalAssets: number; totalLiabilities: number; totalEquity: number; balanced: boolean;
};
export type GeneralLedgerDto = {
  accountCode: string; accountName: string; from: string; to: string; opening: number; totalDebit: number; totalCredit: number; closing: number;
  rows: { date: string; voucher: string; description: string; debit: number; credit: number; balance: number; isReversal: boolean }[];
};
export type BankAccountDto = { id: string; companyId: string; name: string; bankName: string; accountNumber: string; ledgerAccountCode: string; bookBalance: number };
export type StatementLineDto = { id: string; date: string; description: string; reference?: string; amount: number; balance?: number; matched: boolean; matchedVouchers: string[] };
export type BookEntryDto = { glEntryId: string; date: string; voucher: string; description: string; amount: number; matched: boolean };
export type ReconciliationDto = {
  bankAccountId: string; from: string; to: string; statementLines: StatementLineDto[]; bookEntries: BookEntryDto[];
  suggestions: { statementLineId: string; glEntryId: string }[]; bookBalance: number; unmatchedStatement: number; unmatchedBook: number;
  expectedStatementBalance: number; statementBalance?: number; difference?: number;
};
export type CostCenterDto = { id: string; companyId: string; code: string; name: string; isMain: boolean; isActive: boolean };
export type PayrollProfileDto = { employeeId: string; paymentMethod: "BankTransfer" | "Cash"; bankName?: string; bankAccountNumber?: string; pensionNumber?: string; costCenterId?: string };
export type ItemDto = { id: string; companyId: string; code: string; name: string; uom: string; group?: string; isStockItem: boolean; isActive: boolean;
  /** Units besides the stock unit `uom`, and how much of it each holds. */
  units?: { name: string; size: number }[]; buyingUnit?: string | null; sellingUnit?: string | null;
  /** Stock kept in batches with an expiry date; a batch keeps this many days when no expiry is given. */
  tracksBatches?: boolean; shelfLifeDays?: number | null;
  /** Each unit has its own serial number; the warranty runs this many days from its delivery. */
  tracksSerials?: boolean; warrantyDays?: number | null };
export type SerialState = "InStock" | "Delivered" | "Consumed" | "Removed";
export type SerialDto = { id: string; itemId: string; itemCode: string; itemName: string; number: string; state: SerialState; warehouseId?: string | null; warehouse?: string | null;
  partyName?: string | null; receivedOn: string; deliveredOn?: string | null; warrantyUntil?: string | null; underWarranty: boolean; source?: string | null };
export type SerialMoveDto = { date: string; voucherId: string; voucher?: string | null; from?: string | null; to?: string | null; state: SerialState; cancelled: boolean };
export type SerialDetailDto = { serial: SerialDto; history: SerialMoveDto[] };
export type BatchQtyDto = { number: string; qty: number; expiry?: string | null; madeOn?: string | null };
export type BatchWarehouseDto = { warehouseId: string; warehouse: string; qty: number };
export type BatchDto = { id: string; number: string; expiry?: string | null; madeOn?: string | null; receivedOn: string; partyName?: string | null; source?: string | null;
  isExpired: boolean; qty: number; warehouses: BatchWarehouseDto[] };
export type ItemBatchesDto = { itemId: string; tracksBatches: boolean; batches: BatchDto[]; noBatch: BatchWarehouseDto[] };
export type WarehouseDto = { id: string; companyId: string; code: string; name: string; stockAccountCode: string; isTransit: boolean };
export type ItemStockSettingDto = { itemId: string; method: "MovingAverage" | "Fifo"; hasMovements: boolean };
/** An item's reorder level in one warehouse: order about reorderQty once the stock there is at or below level. */
export type ReorderLevelDto = { warehouseId: string; warehouse: string; level: number; reorderQty: number };
export type ReorderRow = {
  itemId: string; itemCode: string; itemName: string; uom: string; warehouseId: string; warehouse: string; onHand: number; level: number; reorderQty: number; shortfall: number; suggestedQty: number;
};
export type ReorderReportDto = { companyId: string; asOf: string; rows: ReorderRow[] };
export type StockEntryLineDto = Written & {
  itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate?: number; sourceWarehouseId?: string; sourceWarehouse?: string;
  targetWarehouseId?: string; targetWarehouse?: string; value: number; finalWarehouseId?: string; finalWarehouse?: string; batches?: BatchQtyDto[] | null;
  serials?: string[] | null;
};
export type StockEntryDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; purpose: "Receipt" | "Issue" | "Transfer" | "Reconciliation"; postingDate: string; status: string; counterAccountCode: string;
  remark?: string; lines: StockEntryLineDto[]; totalValue: number; partyId?: string; partyName?: string; reference?: string;
  materialRequestId?: string; materialRequestNumber?: string; viaTransit: boolean; transferReceiptId?: string;
 isReturn?: boolean; isWriteOff?: boolean;};
export type RejectionReason = "Damaged" | "Missing" | "WrongItem" | "Other";
export type TransferReceiptDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; date: string; dispatchId: string; dispatchNumber: string; status: string;
  rejectsWarehouseId?: string; rejectsWarehouse?: string; writeOffAccountCode: string; remark?: string; totalRejected: number;
  lines: { lineIndex: number; itemId: string; itemCode: string; itemName: string; uom: string; transitWarehouse?: string; warehouseId: string; warehouse?: string;
    sentQty: number; receivedQty: number; rejectedQty: number; reason?: RejectionReason; remark?: string; kept: boolean }[];
  transferEntryId?: string; transferEntryNumber?: string; writeOffEntryId?: string; writeOffEntryNumber?: string; createdBy?: string;
};
export type LandedCostDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; receiptId: string; receiptNumber: string; postingDate: string; status: string; remark?: string; totalCharges: number;
  charges: { description: string; amount: number; basis: string; accountCode: string }[];
  lines: { receiptLineIndex: number; itemId: string; itemCode: string; itemName: string; qty: number; receivedValue: number; weight?: number; volume?: number; allocated: number }[];
};
export type StockBalanceRow = { itemId: string; itemCode: string; itemName: string; uom: string; warehouseId: string; warehouse: string; qty: number; rate: number; value: number; method: string; reserved?: number; available?: number };
export type StockBalanceDto = { companyId: string; asOf: string; rows: StockBalanceRow[]; totalValue: number; reservedElsewhere?: { itemId: string; itemCode: string; qty: number }[] | null };
export type StockLedgerDto = {
  itemId: string; itemCode: string; itemName: string;
  rows: { date: string; voucher: string; warehouse: string; qty: number; rate: number; valueChange: number; qtyAfter: number; valueAfter: number }[];
};
export type PurchaseOrderLineDto = Written & { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate: number; amount: number; warehouseId?: string; receivedQty: number; billedQty: number };
export type PurchaseOrderDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; supplierId: string; supplierName: string; orderDate: string; requiredBy: string; status: string;
  state: "Draft" | "ToReceiveAndBill" | "ToReceive" | "ToBill" | "Completed" | "Closed" | "Cancelled";
  lines: PurchaseOrderLineDto[]; netTotal: number; percentReceived: number; percentBilled: number; remark?: string;
  agreementId?: string; agreementNumber?: string; billedBeyondReceived?: boolean; materialRequestNumber?: string;
  approval?: "NotRequired" | "Pending" | "Approved" | "Rejected"; approvalRequestedBy?: string | null; approvedBy?: string | null; approvedAt?: string | null;
  rejectReason?: string | null; rfqNumber?: string | null; createdBy?: string | null;
};
export type AgreementLineDto = { itemId: string; itemCode: string; itemName: string; uom: string; rate: number; plannedQty?: number; calledQty: number; calledAmount: number; remainingQty?: number };
export type BlanketAgreementDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; supplierId: string; supplierName: string; agreementDate: string; validFrom: string; validTo: string; status: string;
  state: "Draft" | "Active" | "Exhausted" | "Expired" | "Cancelled"; amountLimit?: number; calledAmount: number; remainingAmount?: number;
  lines: AgreementLineDto[]; callOffs: { orderId: string; number?: string; orderDate: string; amount: number; state: string }[]; remark?: string;
};
export type SalesOrderLineDto = Written & { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate: number; amount: number; warehouseId?: string; deliveredQty: number; billedQty: number; listRate: number; discountPercent: number };
export type SalesOrderDto = AmendmentLinks & {
  id: string; number?: string; companyId: string; customerId: string; customerName: string; orderDate: string; deliveryDate: string; status: string;
  state: "Draft" | "ToDeliverAndBill" | "ToDeliver" | "ToBill" | "Completed" | "Closed" | "Cancelled";
  lines: SalesOrderLineDto[]; netTotal: number; percentDelivered: number; percentBilled: number; remark?: string;
};

/** A message in the signed-in user's inbox. LinkKind and LinkId name the record it is about, if any. */
export type NotificationDto = { id: string; companyId: string; title: string; body?: string; linkKind?: string; linkId?: string; severity: string; createdAt: string; readAt?: string };
export type NotificationPageDto = { items: NotificationDto[]; total: number; unread: number; page: number; pageSize: number };

/** A check a module offers for alerts. ThresholdUnit is days, percent or instalments; absent when the condition has no threshold. */
export type AlertConditionDto = { id: string; name: string; description: string; requiredPermission: string; thresholdUnit?: string; defaultThreshold?: number; minThreshold?: number; maxThreshold?: number };
/** A saved alert. LastError is set when the last run could not check the condition; conditionAvailable is false when its module is not installed. */
export type AlertRuleDto = {
  id: string; companyId: string; conditionId: string; name: string; threshold?: number; userNames: string[]; roleNames: string[]; isEnabled: boolean;
  lastRunOn?: string; lastRunAt?: string; lastMatchCount: number; lastNotifiedCount: number; lastError?: string; conditionAvailable: boolean;
};
export type AlertRunDto = { ruleId: string; matched: number; notified: number; cleared: number; skipped: boolean; error?: string };

export type PieceRateDto = { id: string; companyId: string; operation: string; uom: string; rate: number; isActive: boolean };
export type PieceworkLineDto = {
  employeeId: string; employeeNumber: string; employeeName: string; date: string; operation: string; uom: string; quantity: number; rate: number; amount: number; source?: string | null;
};
export type PieceworkSheetDto = AmendmentLinks & {
  id: string; number?: string | null; companyId: string; payrollDate: string; status: string; remark?: string | null; lines: PieceworkLineDto[]; total: number;
  additionalSalaryId?: string | null; additionalSalaryNumber?: string | null;
};
export type PieceworkSuggestionDto = { lines: PieceworkLineDto[]; unrated: { operation: string; quantity: number }[]; alreadyPaid: number };

export type MachineDowntimeDto = {
  workstationId?: string | null; equipment: string; breakdowns: number; breakdownHours: number; plannedHours: number; downtimeHours: number; runningHours: number;
  mttr?: number | null; mtbf?: number | null; availability?: number | null; requests: number; labourHours: number; partsValue: number; stillDown: number;
};
export type DowntimeReportDto = { from: string; to: string; machines: MachineDowntimeDto[]; breakdowns: number; breakdownHours: number; plannedHours: number; labourHours: number; partsValue: number };

export type SalaryPaymentDistributionDto = {
  id: string; number: string; companyId: string; employeeId: string; employeeName: string; effectiveFrom: string; effectiveTo?: string | null; cashAmount: number;
  reason?: string | null; status: "Draft" | "Approved" | "Rejected" | "Cancelled"; decidedBy?: string | null; decidedAt?: string | null; rejectionReason?: string | null;
  requestedBy?: string | null;
};

export type BankUnmatchLogDto = {
  id: string; statementLineId: string; statementDate: string; statementDescription: string; statementAmount: number; vouchers: string; matchedBy?: string | null;
  matchedAt: string; reason: string; unmatchedBy: string; unmatchedAt: string;
};

export type EmployeeJobDto = { id: string; employeeId: string; fromDate: string; designation: string; department: string; location?: string | null; reason: string; sourceNumber?: string | null; remark?: string | null };
export type JobChangeLineDto = {
  employeeId: string; employeeName: string; fromDesignation?: string | null; fromDepartment?: string | null; fromLocation?: string | null; toDesignation: string; toDepartment: string;
  toLocation?: string | null; fromGradeCode?: string | null; fromStep?: number | null; fromBase?: number | null; toGradeId?: string | null; toGradeCode?: string | null; toStep?: number | null; toBase?: number | null;
};
export type JobChangeDto = AmendmentLinks & { id: string; number?: string; companyId: string; kind: "Promotion" | "Transfer"; date: string; reason: string; costCenterId?: string | null; status: string; lines: JobChangeLineDto[]; preparedBy?: string | null };

export type VacancyApplicantDto = {
  employeeId: string; employeeName: string; currentDesignation?: string | null; currentDepartment?: string | null; currentGradeCode?: string | null; appliedOn: string;
  scores: Record<string, number>; total?: number | null; rank?: number | null; status: "Applied" | "Rejected" | "Selected"; rejectReason?: string | null; selfApplied: boolean;
};
export type VacancyDto = AmendmentLinks & { status: string;
  id: string; number?: string; companyId: string; date: string; designation: string; department: string; location?: string | null; gradeId?: string | null; gradeCode?: string | null;
  positions: number; closingDate: string; passMark: number; requirements?: string | null; state: string; criteria: { name: string; weight: number }[];
  applicants: VacancyApplicantDto[]; applicantCount: number; promotionId?: string | null; promotionNumber?: string | null;
};

export type LeavePlanDto = {
  id: string; companyId: string; employeeId: string; employeeName: string; department?: string | null; fiscalYear: number; status: string;
  parts: { from: string; to: string; days: number; applicationId?: string | null }[]; totalDays: number; decidedBy?: string | null; rejectReason?: string | null;
};
export type LeaveExpiryDto = { fiscalYear: number; applied: boolean; rows: { employeeId: string; employeeNumber: string; employeeName: string; days: number }[]; totalDays: number };

export type AttendancePolicyDto = { startTime: string; graceMinutes: number; weekdayHours: number; saturdayHours: number; breakMinutes: number; weeklyHours: number };
export type PunchImportDto = { imported: number; duplicates: number; from: string; to: string; unmatched: { badge: string; punches: number }[]; unmatchedPunches: number;
  problems: { line: number; problem: string }[]; problemCount: number };
export type AttendanceDaysDto = {
  from: string; to: string;
  summary: { employeeId: string; employeeNumber: string; employeeName: string; daysPresent: number; daysLate: number; lateMinutes: number; halfDays: number; absences: number;
    missingPunches: number; hours: number; extraHours: number; restDayHours: number }[];
  days: { employeeId: string; date: string; firstIn?: string | null; lastOut?: string | null; punches: number; hours: number; normalHours: number; lateMinutes: number;
    extraHours: number; extraKind?: string | null; status: string }[];
  punches: { id: string; employeeId: string; time: string; direction: string; source: string; device?: string | null; reason?: string | null }[];
};

export type TrainingPlanDto = {
  id: string; companyId: string; fiscalYear: number; subject: string; kind: string; provider?: string | null; location?: string | null; priority: string; skillGap: string;
  expectedOutcome: string; plannedCost: number; femaleTrainees: number; maleTrainees: number; months: number[]; departments: string[]; status: string; approvedBy?: string | null;
  trainingsDelivered: number; trained: number; actualCost: number;
};
export type TrainingParticipantDto = {
  employeeId: string; employeeName: string; department?: string | null; daysPresent: number; result: string; score?: number | null; certificate?: string | null;
  feedback?: number | null; feedbackComment?: string | null; impact?: number | null; impactNote?: string | null; impactBy?: string | null;
};
export type TrainingEventDto = AmendmentLinks & { status: string;
  id: string; number?: string; companyId: string; title: string; kind: string; planId?: string | null; provider?: string | null; location?: string | null; startDate: string; endDate: string;
  days: number; cost: number; state: string; participants: TrainingParticipantDto[]; participantCount: number; passed: number; averageFeedback?: number | null; averageImpact?: number | null;
};
export type TrainingCommitmentDto = {
  id: string; companyId: string; employeeId: string; employeeName: string; program: string; institution: string; level: string; startDate: string; endDate: string; cost: number;
  serviceMonths: number; serviceEnds: string; monthsServed: number; outstandingToday: number;
  guarantor: { fullName: string; phone?: string | null; subCity?: string | null; woreda?: string | null; kebele?: string | null; houseNumber?: string | null; workplace?: string | null; monthlySalary?: number | null };
  witnesses: string[]; employeeObligation?: string | null; companyObligation?: string | null; status: string; decidedBy?: string | null; rejectReason?: string | null;
};
export type EmployeeTrainingDto = { trainings: TrainingEventDto[]; commitments: TrainingCommitmentDto[]; outstandingToday: number };

export type AddressDto = { region?: string | null; subCity?: string | null; woreda?: string | null; kebele?: string | null; houseNumber?: string | null; town?: string | null };
export type EmployeeRecordDto = {
  employeeId: string; employeeNumber: string; employeeName: string; dateOfJoining: string; dateOfBirth?: string | null; age?: number | null; retiresOn?: string | null;
  birthPlace: AddressDto; nationality: string; maritalStatus?: string | null; motherName?: string | null; spouseName?: string | null; faydaNumber?: string | null; pensionNumber?: string | null;
  phone?: string | null; personalEmail?: string | null; address: AddressDto; emergency?: { name?: string | null; relationship?: string | null; phone?: string | null } | null;
  children: { name?: string | null; sex?: string | null; dateOfBirth: string; age?: number | null }[];
  education: { level?: string | null; field?: string | null; institution?: string | null; yearCompleted: number; cgpa?: number | null; verified: boolean; verifiedBy?: string | null; verifiedOn?: string | null }[];
  experience: { employer?: string | null; position?: string | null; from: string; to: string }[];
  priorYears: number; serviceYears: number; highestEducation?: string | null;
};
export type EmployeeRecordSummaryDto = {
  employeeId: string; employeeNumber: string; employeeName: string; department?: string | null; age?: number | null; retiresOn?: string | null; highestEducation?: string | null;
  unverifiedEducation: number; priorYears: number; serviceYears: number; children: number; missing: string[];
};

export type RfqDto = AmendmentLinks & { status: string;
  id: string; number?: string; companyId: string; date: string; closingDate: string; requiredBy: string; materialRequestNumber?: string | null; terms?: string | null; state: string;
  lines: { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; warehouseId?: string | null }[];
  invited: { supplierId: string; supplierName: string; quoted: boolean }[];
  quotations: { supplierId: string; supplierName: string; reference?: string | null; quotedOn: string; validUntil: string; deliveryDays?: number | null; paymentTerms?: string | null;
    prices: { itemId: string; rate?: number | null }[]; total: number; complete: boolean; expired: boolean }[];
  lowest: Record<string, string>;
  awards: { itemId: string; supplierId: string; supplierName: string; rate: number; amount: number; reason?: string | null }[];
  orders: string[];
};

export type SalesQuotationDto = AmendmentLinks & { status: string;
  id: string; number?: string; companyId: string; date: string; customerId?: string | null; customerName?: string | null; prospectName?: string | null; tin?: string | null;
  validUntil: string; state: string;
  lines: (Written & { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate: number; discountPercent: number; netRate: number; amount: number; warehouseId?: string | null;
    unitCost?: number | null; marginPercent?: number | null; minMarginPercent?: number | null; belowMinimum: boolean; itemGroup?: string | null })[];
  discountTotal: number; netTotal: number; vatPercent: number; vatAmount: number; grandTotal: number; deliveryTerms?: string | null; paymentTerms?: string | null; remark?: string | null;
  lostReason?: string | null; orderId?: string | null; orderNumber?: string | null; createdBy?: string | null;
  /** A tender bid when it has the buyer's tender reference. */
  tenderReference?: string | null; tenderClosingDate?: string | null; productLine?: string | null; bidBondRequired?: number | null; salesOwner?: string | null;
  revision: number; costTotal?: number | null; marginPercent?: number | null; needsApproval: boolean;
  /** NotRequired, Pending, Approved or Rejected: a manager's approval of a margin under the minimum. */
  approval: string; approvedBy?: string | null;
  approvals?: { action: string; by: string; at: string; revision: number; marginPercent?: number | null; comment?: string | null }[] | null;
  bidBondHeld: number; guarantees?: SalesGuaranteeDto[] | null;
};

export type SalesGuaranteeDto = AmendmentLinks & { status: string;
  id: string; number?: string | null; companyId: string; kind: string; form: string; quotationId?: string | null; quotationNumber?: string | null; beneficiary: string;
  amount: number; issuer: string; reference?: string | null; issueDate: string; expiryDate: string; daysToExpiry: number;
  /** Active, Expired (active and past its expiry), Returned or Forfeited. */
  state: string; settledOn?: string | null; remark?: string | null;
};

export type MarginPolicyDto = { companyId: string; defaultMinPercent?: number | null; rules: { itemGroup: string; minMarginPercent: number }[]; itemGroups: string[] };

/** Per item (warehouseId null, with its cost and minimum margin) and per store. */
export type AvailabilityDto = { itemId: string; warehouseId?: string | null; onHand: number; held: number; available: number; unitCost?: number | null; minMarginPercent?: number | null };

export type PriceListDto = {
  id: string; companyId: string; name: string; isDefault: boolean; isActive: boolean;
  rules: { itemId: string; itemCode?: string | null; minQty: number; rate: number; from?: string | null; to?: string | null }[]; customers: string[];
};

export type CustomerAdvanceDto = {
  id: string; number?: string; companyId: string; customerId: string; customerName: string; postingDate: string; amount: number; vatPercent: number; vatAmount: number;
  applied: number; remaining: number; bankAccountCode: string; reference?: string | null; orderReference?: string | null; status: string;
  applications: { invoiceId: string; invoiceNumber?: string | null; date: string; amount: number; vatAmount: number }[];
};

export type SalesAnalysisDto = {
  from: string; to: string; orders: number; netOrdered: number; averageOrder: number; delivered: number; invoiced: number; toDeliver: number; discounts: number;
  quotationsSent: number; quotationsWon: number; quotationsLost: number; wonValue: number; lostReasons: { reason: string; count: number }[];
  byCustomer: { id: string; name: string; code?: string | null; orders: number; qty: number; amount: number }[];
  byItem: { id: string; name: string; code?: string | null; orders: number; qty: number; amount: number }[];
  byMonth: { ethiopianYear: number; ethiopianMonth: number; orders: number; amount: number }[];
};
export type PurchaseAnalysisDto = {
  from: string; to: string; orders: number; netOrdered: number; received: number; lateOrders: number; lateValue: number; awaitingApproval: number; approved: number;
  fromQuotations: number; fromAgreements: number; rfqsAwarded: number; quotationSavings: number; awardsWithFewerQuotes: number;
  bySupplier: { supplierId: string; supplierName: string; orders: number; amount: number; lateOrders: number }[];
  byItem: { itemId: string; itemCode: string; itemName: string; orders: number; qty: number; amount: number; lowestRate: number; highestRate: number }[];
  byMonth: { ethiopianYear: number; ethiopianMonth: number; orders: number; amount: number }[];
};


export const SERVICE_TYPES = ["DineIn", "Takeaway", "Delivery"] as const;
export type ServiceType = (typeof SERVICE_TYPES)[number];
export type DiningTableDto = { id: string; name: string; seats: number; shape: "Square" | "Rectangle" | "Round"; x: number; y: number };
export type RoomDto = { id: string; name: string; menuId?: string; tables: DiningTableDto[] };
export type StationDto = { id: string; name: string; isDefault: boolean; itemGroups: string[] };
export type OutletDto = {
  id: string; companyId: string; code: string; name: string; address?: string; phone?: string; services: ServiceType[]; dayStartsAt: string; serviceChargePercent: number;
  pricesIncludeCharges: boolean; fastingRule: "ShowFastingFirst" | "FastingOnly"; fiscalMachineNumber?: string; isActive: boolean; menuId?: string; rooms: RoomDto[];
  stations: StationDto[]; serviceMenus: { service: ServiceType; menuId: string }[]; taxName: "VAT" | "TOT" | "None"; taxPercent: number; accounts: OutletAccountsDto; warehouseId?: string; guestOrdering: boolean;
};
export type AddOnDto = { name: string; amharicName?: string; price: number; itemId?: string; quantity?: number };
export type RecipeDto = { itemId: string; itemCode: string; itemName: string; uom: string; yield: number;
  ingredients: { itemId: string; itemCode: string; itemName: string; uom: string; quantity: number; takeawayOnly: boolean }[] };
export type DishCostDto = { itemId: string; name: string; amharicName?: string; menu?: string; section?: string; price?: number; hasRecipe: boolean; isBought: boolean; cost?: number;
  foodCostPercent?: number; missingCosts: string[] };
export type TableCodeDto = { tableId: string; room: string; table: string; code: string };
export type GuestRequestDto = { id: string; tableId: string; table: string; kind: "Order" | "Waiter" | "Bill"; at: string; guests: number; total: number;
  dishes: { name: string; amharicName?: string; quantity: number; addOns: { name: string; amharicName?: string }[]; note?: string }[] };
export type SalesRowDto = { key: string; name?: string; bills: number; net: number; total: number };
export type DishSalesDto = { key: string; name: string; amharicName?: string; quantity: number; net: number; percent?: number };
export type SalesReportDto = { from: string; to: string;
  totals: { bills: number; orders: number; guests: number; net: number; serviceCharge: number; tax: number; total: number; discounts: number; refunds: number; perBill: number; perGuest: number; tableMinutes?: number };
  days: SalesRowDto[]; months: SalesRowDto[]; hours: SalesRowDto[]; services: SalesRowDto[]; waiters: SalesRowDto[]; outlets: SalesRowDto[]; payments: { method: string; amount: number }[];
  dishes: DishSalesDto[]; addOns: DishSalesDto[];
  cancelled: { at: string; businessDay: string; orderNumber: string; name: string; amharicName?: string; quantity: number; amount: number; reason: string; by: string; wasPrepared: boolean; afterBill: boolean }[];
  corrections: { kind: "Discount" | "Refund"; at: string; businessDay: string; billNumber: string; amount: number; reason?: string; by?: string }[];
  unpaid: { number: string; businessDay: string; outlet: string; waiter: string; amount: number }[]; cashiers: { cashier: string; shifts: number; missing: number; tooMuch: number }[];
  stations: { station: string; tickets: number; averageMinutes: number; longestMinutes: number }[]; regulars: { name?: string; phone: string; orders: number; total: number; lastDay: string }[] };
export type FoodCostDto = { from: string; to: string; sales: number; ingredients: number; waste: number; foodCostPercent?: number;
  shortages: { itemName: string; uom: string; quantity: number; lastReference: string }[] };
export type MenuSectionDto = { name: string; amharicName?: string; addOns: AddOnDto[] };
export type MenuLineDto = { itemId: string; itemCode: string; name: string; amharicName?: string; section: string; price: number; isFasting: boolean; isSoldOut: boolean; packaging: number };
export type MenuDto = { id: string; companyId: string; name: string; isActive: boolean; sections: MenuSectionDto[]; lines: MenuLineDto[] };
export type OfferedDishDto = MenuLineDto & { net: number; serviceCharge: number; tax: number; guestPays: number; stationId: string; station: string };
export type OfferedMenuDto = {
  outletId: string; menuId: string; menuName: string; date: string; fast?: { date: string; name: string; amharicName: string }; taxName: OutletDto["taxName"]; taxPercent: number;
  serviceChargePercent: number; sections: MenuSectionDto[]; dishes: OfferedDishDto[];
};
export type ShiftDto = {
  id: string; outletId: string; number: string; cashier: string; businessDay: string; openedAt: string; openingFloat: number; isOpen: boolean; closedAt?: string;
  countedCash?: number; remark?: string; money: { method: string; amount: number }[]; expectedCash?: number; difference?: number; invoices: string[];
};
export type OutletAccountsDto = Record<"sales" | "serviceCharge" | "cash" | "card" | "telebirr" | "cbeBirr" | "bank" | "shortage" | "surplus" | "ingredients" | "waste", string>;
export type OrderLineDto = {
  id: string; round: number; itemId: string; itemCode: string; name: string; amharicName?: string; quantity: number; unitPrice: number; addOns: AddOnDto[]; note?: string;
  isFasting: boolean; stationId: string; station: string; amount: number; packaging: number; billed: number; cancelReason?: string; cancelledBy?: string;
};
export type TicketStatus = "New" | "Preparing" | "Ready" | "Served" | "Dismissed";
export type OrderTicketDto = { id: string; round: number; stationId: string; station: string; status: TicketStatus };
export type KitchenTicketDto = {
  id: string; orderId: string; orderNumber: string; round: number; stationId: string; station: string; status: TicketStatus; service: ServiceType; tables: string[];
  waiter?: string; guestName?: string; note?: string; sentAt: string; startedAt?: string; readyAt?: string; allCancelled: boolean;
  lines: { id: string; name: string; amharicName?: string; quantity: number; addOns: AddOnDto[]; note?: string; isFasting: boolean; isCancelled: boolean }[];
};
export type OrderDto = {
  id: string; outletId: string; number: string; businessDay: string; service: ServiceType; status: "Open" | "Paid" | "Merged" | "Cancelled"; roomId?: string;
  tables: { id: string; name: string }[]; waiterId?: string; waiterName?: string; guests: number; guestName?: string; phone?: string; address?: string; note?: string;
  openedAt: string; openedBy?: string; rounds: { number: number; at: string; by: string }[]; lines: OrderLineDto[]; tickets: OrderTicketDto[]; net: number; packaging: number; serviceCharge: number;
  taxName: OutletDto["taxName"]; taxPercent: number; tax: number; total: number; mergedIntoId?: string; cancelReason?: string; billPrintedAt?: string; mayChange: boolean;
};
/** A paid bill, or a preview without a number. `net` includes `packaging`; a refund is a payment below zero. */
export type BillDto = {
  id: string; outletId: string; orderId: string; number: string; businessDay: string; at: string; cashier?: string;
  lines: { orderLineId: string; name: string; amharicName?: string; addOns: AddOnDto[]; quantity: number; amount: number }[];
  discount: number; discountReason?: string; net: number; packaging: number; serviceCharge: number; taxName: OutletDto["taxName"]; taxPercent: number; tax: number; total: number;
  refunded: number; customerId?: string; buyerName?: string; buyerTin?: string; fiscalReceiptNumber?: string;
  payments: { id: string; method: string; amount: number; transactionNumber?: string; tendered?: number; change?: number; reason?: string; by: string; at: string }[];
};
export type WaiterDto = { id: string; number: string; name: string };

// Fleet management (docs/modules/fleet.md)
export type FleetDocStatus = "Draft" | "Submitted" | "Cancelled";
export type Amendable = { amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null };
export type VehicleKind = "Car" | "Pickup" | "StationWagon" | "Minibus" | "Bus" | "Truck" | "Tanker" | "Motorcycle" | "Machinery" | "Other";
export type FuelType = "Benzine" | "Diesel" | "Electric" | "Other";
export type VehicleStatus = "Active" | "OutOfService" | "Retired";
export type VehicleDocumentKind = "AnnualInspection" | "ThirdPartyInsurance" | "ComprehensiveInsurance" | "OperatingLicence" | "Other";
export type FleetPayment = "Cash" | "OnAccount";
export type ServiceKind = "Service" | "Repair" | "Tyres" | "Battery" | "BodyWork" | "Other";
export type VehicleDocumentDto = {
  id: string; vehicleId: string; kind: VehicleDocumentKind; reference: string | null; issuer: string | null; issuedOn: string | null; expiresOn: string;
  cost: number | null; remark: string | null; current: boolean; daysLeft: number;
};
export type VehicleDto = {
  id: string; companyId: string; plateNumber: string; make: string; model: string; year: number | null; kind: VehicleKind; fuelType: FuelType;
  tankCapacityLitres: number | null; chassisNumber: string | null; engineNumber: string | null; libreNumber: string | null; assetNumber: string | null;
  department: string | null; defaultDriverId: string | null; defaultDriverName: string | null; status: VehicleStatus; odometerKm: number; odometerReadOn: string | null;
  nextServiceKm: number | null; nextServiceDate: string | null; remark: string | null; documents: VehicleDocumentDto[]; onTripId: string | null; onTripNumber: string | null;
  trackerDeviceId: number | null; monthlyFuelLitres: number | null;
};
export type DriverDto = {
  id: string; companyId: string; employeeId: string | null; name: string; phone: string | null; licenceNumber: string; licenceGrade: string | null;
  licenceExpiresOn: string; isActive: boolean; daysLeft: number;
};
export type FuelEntryDto = Amendable & {
  id: string; number: string | null; companyId: string; vehicleId: string; vehiclePlate: string; driverId: string | null; driverName: string | null; date: string;
  fuelType: FuelType; litres: number; amount: number; pricePerLitre: number; odometerKm: number; fullTank: boolean; station: string | null; receiptNumber: string | null;
  payment: FleetPayment; paidFromAccountCode: string | null; expenseAccountCode: string; remark: string | null; status: FleetDocStatus;
  kmSinceLast: number | null; kmPerLitre: number | null; time: string | null;
};
export type ServiceRecordDto = Amendable & {
  id: string; number: string | null; companyId: string; vehicleId: string; vehiclePlate: string; date: string; kind: ServiceKind; garage: string | null;
  odometerKm: number | null; description: string; partsCost: number; labourCost: number; total: number; payment: FleetPayment; paidFromAccountCode: string | null;
  expenseAccountCode: string; receiptNumber: string | null; nextServiceKm: number | null; nextServiceDate: string | null; remark: string | null; status: FleetDocStatus;
};
export type TripState = "Requested" | "Approved" | "Completed" | "Cancelled";
export type TripDto = Amendable & {
  id: string; number: string | null; companyId: string; vehicleId: string; vehiclePlate: string; driverId: string; driverName: string; departure: string;
  expectedReturn: string | null; requestedBy: string | null; purpose: string; origin: string | null; destination: string; passengers: string | null;
  returnedOn: string | null; odometerOut: number | null; odometerIn: number | null; distanceKm: number | null; returnRemark: string | null; status: FleetDocStatus;
  state: TripState; overdue: boolean; approvedBy: string | null;
};
export type DueItemDto = {
  kind: "Document" | "Licence" | "Service"; vehicleId: string | null; vehiclePlate: string | null; driverId: string | null; driverName: string | null; what: string;
  dueDate: string | null; daysLeft: number | null; dueKm: number | null; kmLeft: number | null; overdue: boolean;
};
export type FleetCostRow = {
  vehicleId: string; plateNumber: string; description: string; fills: number; litres: number; fuelCost: number; services: number; serviceCost: number;
  totalCost: number; distanceKm: number | null; kmPerLitre: number | null; costPerKm: number | null; trips: number;
};
export type FleetCostReportDto = {
  companyId: string; from: string; to: string; rows: FleetCostRow[]; litres: number; fuelCost: number; serviceCost: number; totalCost: number; distanceKm: number | null;
};

// GPS tracking through Traccar (docs/modules/fleet.md, "GPS tracking")
export type TrackingStatusDto = { configured: boolean; webUrl: string | null };
export type TrackerDeviceDto = {
  id: number; name: string; uniqueId: string; status: string; lastUpdate: string | null; vehicleId: string | null; vehiclePlate: string | null; taken: boolean;
};
export type VehiclePositionDto = {
  vehicleId: string; plateNumber: string; description: string; deviceId: number; status: string; lastUpdate: string | null; fixTime: string | null;
  latitude: number | null; longitude: number | null; speedKmh: number | null; course: number | null; ignition: boolean | null; moving: boolean | null;
  address: string | null; gpsKm: number | null; onTripId: string | null; onTripNumber: string | null; driverName: string | null;
};
export type RoutePointDto = { time: string; latitude: number; longitude: number; speedKmh: number };
export type TripGpsDto = {
  tripId: string; deviceId: number; from: string; to: string; distanceKm: number; maxSpeedKmh: number; averageSpeedKmh: number; startKm: number | null;
  endKm: number | null; engineHours: number | null; route: RoutePointDto[];
};
export type VehicleEventDto = {
  id: number; vehicleId: string; plateNumber: string; type: "deviceOverspeed" | "alarm" | "geofenceEnter" | "geofenceExit"; time: string; speedKmh: number | null;
  limitKmh: number | null; alarm: string | null; geofence: string | null; driverName: string | null; tripId: string | null; tripNumber: string | null;
};
export type FuelGpsRowDto = {
  vehicleId: string; plateNumber: string; description: string; fills: number; litres: number; firstReading: number | null; lastReading: number | null;
  readingsKm: number | null; gpsKm: number | null; differencePercent: number | null; kmPerLitreByReadings: number | null; kmPerLitreByGps: number | null;
  litresPer100KmByGps: number | null; finding: "Ok" | "ReadingsDiffer" | "NoGps" | "TooFewFills"; exactTimes: boolean;
};
export type OutsideUseReason = "Night" | "Sunday" | "Saturday" | "Holiday";
export type OutsideUseDto = {
  vehicleId: string; plateNumber: string; start: string; end: string; distanceKm: number; maxSpeedKmh: number; startAddress: string | null; endAddress: string | null;
  startLatitude: number | null; startLongitude: number | null; endLatitude: number | null; endLongitude: number | null; reason: OutsideUseReason;
  defaultDriverId: string | null; defaultDriverName: string | null;
};
export type FleetSettingsDto = { companyId: string; workStart: string; workEnd: string; saturdayWorking: boolean; minimumKm: number };
export type DriverScoreDto = {
  driverId: string; driverName: string; trips: number; tripKm: number; overspeed: number; topSpeedKmh: number | null; harshDriving: number; otherAlarms: number;
  outsideUse: number; eventsPer1000Km: number | null; score: number | null; incidents: number; fines: number;
};
export type IncidentKind = "Accident" | "TrafficFine" | "Theft" | "Damage" | "Other";
export type ClaimStatus = "None" | "Lodged" | "Approved" | "Rejected" | "Settled";
export type IncidentDto = {
  id: string; number: string; companyId: string; kind: IncidentKind; vehicleId: string; vehiclePlate: string; driverId: string | null; driverName: string | null;
  occurredOn: string; occurredAt: string | null; place: string | null; description: string; policeReference: string | null; thirdParty: string | null; injuries: boolean;
  fineAmount: number | null; repairCost: number | null; insurer: string | null; claimNumber: string | null; claimStatus: ClaimStatus; claimedAmount: number | null;
  settledAmount: number | null; recoverFromDriver: number | null; netCost: number; isClosed: boolean; closedOn: string | null; remark: string | null; daysOpen: number | null;
};
export type FuelQuotaRowDto = {
  vehicleId: string; plateNumber: string; description: string; department: string | null; quotaLitres: number | null; litres: number; amount: number; fills: number;
  leftLitres: number | null; percentUsed: number | null; over: boolean;
};
export type FuelQuotaReportDto = { companyId: string; month: string; from: string; to: string; rows: FuelQuotaRowDto[] };

// ---------------------------------------------------------------- Savings and Loans (microfinance)
export type MemberDto = {
  id: string; companyId: string; number: string; firstName: string; fatherName: string; grandfatherName?: string | null; fullName: string; gender: "Male" | "Female";
  dateOfBirth?: string | null; phone?: string | null; nationalId?: string | null; address?: string | null; branchId: string; branchName: string; joinedOn: string;
  status: "Active" | "Exited"; exitedOn?: string | null; employer?: string | null; groupName?: string | null; remark?: string | null; savings: number; loansOutstanding: number;
  language: "am" | "en"; shares: number;
};
export type SavingsKind = "Compulsory" | "Voluntary" | "FixedTerm";
export type RepaymentFrequency = "Monthly" | "Fortnightly" | "Weekly";
export type SavingsProductDto = {
  id: string; companyId: string; code: string; name: string; kind: SavingsKind; annualRate: number; minimumBalance: number; interestTaxRate: number; accountCode: string;
  interestExpenseAccountCode: string; taxAccountCode: string; isActive: boolean; interestPostedTo?: string | null; termMonths?: number | null; earlyRate?: number | null;
};
export type LoanProductDto = {
  id: string; companyId: string; code: string; name: string; annualRate: number; method: "DecliningBalance" | "Flat"; minAmount: number; maxAmount?: number | null;
  maxTermMonths: number; serviceFeeRate: number; requiredSavingsRate: number; guarantorsRequired: number; portfolioAccountCode: string; interestIncomeAccountCode: string;
  feeIncomeAccountCode: string; isActive: boolean; frequency: RepaymentFrequency; penaltyRate: number; penaltyGraceDays: number; penaltyIncomeAccountCode: string;
  maxDebtServiceRatio?: number | null; minMembershipMonths: number;
};
export type SavingsAccountDto = {
  id: string; companyId: string; number: string; memberId: string; memberNumber: string; memberName: string; productId: string; productCode: string; kind: SavingsKind;
  branchId: string; branchName: string; accountCode: string; openedOn: string; status: "Open" | "Closed"; closedOn?: string | null; balance: number; interestPostedTo?: string | null;
  termMonths?: number | null; fixedRate?: number | null; earlyRate?: number | null; depositedOn?: string | null; maturesOn?: string | null; takenOn: boolean;
};
export type SavingsTransactionDto = {
  id: string; number?: string | null; accountId: string; accountNumber: string; memberName: string; date: string; kind: "Deposit" | "Withdrawal" | "Interest" | "Dividend"; amount: number;
  grossInterest?: number | null; tax?: number | null; cashAccountCode?: string | null; reference?: string | null; closes: boolean; status: "Submitted" | "Cancelled";
  balanceAfter?: number | null; interestRunId?: string | null; amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null;
  takenOn: boolean; dividendRunId?: string | null; transferId?: string | null;
};
export type SavingsStatementDto = {
  account: SavingsAccountDto; transactions: SavingsTransactionDto[]; deposits: number; withdrawals: number; interest: number; dividends: number; payoutToday?: number | null;
  matured?: boolean | null;
};
export type InterestLineDto = { accountId: string; accountNumber: string; memberName: string; averageBalance: number; gross: number; tax: number; net: number };
export type InterestRunDto = {
  id?: string | null; number?: string | null; companyId: string; productId: string; productCode: string; from: string; to: string; annualRate: number; accounts: number;
  gross: number; tax: number; net: number; status: "Preview" | "Submitted" | "Cancelled"; lines: InterestLineDto[];
};
export type LoanStatus = "Applied" | "Appraised" | "Approved" | "Active" | "Closed" | "WrittenOff" | "Cancelled" | "Rejected";
export type LoanClass = "Pass" | "SpecialMention" | "Substandard" | "Doubtful" | "Loss";
export type LoanGuarantorDto = { memberId: string; memberNumber: string; memberName: string; amount?: number | null };
export type LoanInstallmentDto = {
  number: number; dueOn: string; principal: number; interest: number; total: number; principalPaid: number; interestPaid: number; interestWaived: number; left: number;
  balanceAfter: number; status: "Paid" | "Overdue" | "Due" | "Upcoming"; penaltyPaid: number;
};
export type MfRepaymentDto = {
  id: string; number?: string | null; loanId: string; loanNumber: string; memberName: string; date: string; amount: number; principal: number; interest: number;
  cashAccountCode: string; reference?: string | null; status: "Submitted" | "Cancelled"; penalty: number; takenOn: boolean;
};
export type LoanRecoveryDto = {
  id: string; number?: string | null; loanId: string; loanNumber: string; memberName: string; date: string; amount: number; cashAccountCode: string; incomeAccountCode: string;
  reference?: string | null; status: "Submitted" | "Cancelled";
};
export type LoanDto = {
  id: string; number?: string | null; companyId: string; memberId: string; memberNumber: string; memberName: string; productId: string; productCode: string; branchId: string;
  branchName: string; loanOfficerId?: string | null; loanOfficerName?: string | null; appliedOn: string; principal: number; annualRate: number; method: "DecliningBalance" | "Flat";
  termMonths: number; purpose: string; serviceFee: number; status: LoanStatus; docStatus: "Draft" | "Submitted" | "Cancelled"; approvedBy?: string | null;
  disbursedOn?: string | null; firstRepaymentOn?: string | null; disbursedFromAccountCode?: string | null; principalRepaid: number; interestRepaid: number; outstanding: number;
  daysInArrears: number; overdue: number; classification?: LoanClass | null; payoffToday?: number | null; closedOn?: string | null; writtenOffOn?: string | null;
  writtenOffAmount?: number | null; writeOffReference?: string | null; guarantors: LoanGuarantorDto[]; schedule: LoanInstallmentDto[]; repayments: MfRepaymentDto[];
  amendedFromId?: string | null; amendedFromNumber?: string | null; amendedById?: string | null; amendedByNumber?: string | null;
  frequency: RepaymentFrequency; instalments: number; penaltyRate: number; penaltyGraceDays: number; penaltyRepaid: number; penaltyToday: number; capitalisedInterest: number;
  reschedules: number; rescheduledOn?: string | null; rescheduleReason?: string | null; recoveredAmount: number; takenOn: boolean; takeOnReference?: string | null;
  takenOnOn?: string | null; recoveries: LoanRecoveryDto[]; requestedAmount: number; appraisal?: LoanAppraisalDto | null; approvedOn?: string | null;
  committeeReference?: string | null; approvalNote?: string | null; rejectedBy?: string | null; rejectedOn?: string | null; rejectionReason?: string | null;
  agreementSignedOn?: string | null; agreementReference?: string | null; enteredBy?: string | null; rules: LoanRulesDto;
};
/** A loan's appraisal as recorded: amounts a month, the ratio a share of the income. */
export type LoanAppraisalDto = {
  monthlyIncome: number; otherObligations: number; existingInstalments: number; debtServiceRatio: number; maxEligibleAmount: number; recommendedAmount: number;
  notes?: string | null; appraisedBy?: string | null; appraisedOn: string;
};
export type LoanRulesDto = { requireAppraisal: boolean; allowSelfApproval: boolean; committeeThreshold?: number | null; requireSignedAgreement: boolean };
export type AppraisalPreviewDto = {
  monthlyIncome: number; otherObligations: number; existingInstalments: number; amount: number; proposedInstalment: number; debtServiceRatio: number;
  maxDebtServiceRatio?: number | null; affordableInstalment?: number | null; maxByAffordability?: number | null; maxBySavings?: number | null; maxByProduct?: number | null;
  maxEligible: number; compulsorySavings: number;
  otherLoans: { id: string; number?: string | null; productCode: string; status: LoanStatus; outstanding: number; monthlyInstalment: number }[];
};
export type PortfolioRowDto = {
  loanId: string; number: string; memberId: string; memberName: string; branchName: string; loanOfficerName?: string | null; productCode: string; disbursedOn: string;
  principal: number; outstanding: number; overdue: number; daysInArrears: number; classification: LoanClass; provisionRate: number; provision: number; reschedules: number;
};
export type PortfolioClassDto = { classification: LoanClass; fromDays: number; loans: number; outstanding: number; rate: number; provision: number };
export type PortfolioBranchDto = { branchId: string; branchName: string; loans: number; outstanding: number; atRisk30: number; par30: number; provision: number };
export type PortfolioDto = {
  asOf: string; loans: PortfolioRowDto[]; classes: PortfolioClassDto[]; branches: PortfolioBranchDto[]; count: number; outstanding: number; atRisk30: number; par30: number;
  required: number; booked: number; adjustment: number; writtenOff: number; rescheduled: number; recovered: number;
};
export type DueRowDto = {
  loanId: string; loanNumber: string; memberId: string; memberName: string; phone?: string | null; branchName: string; loanOfficerName?: string | null; installment: number;
  dueOn: string; principal: number; interest: number; left: number; daysLate: number; penalty: number;
};
export type ProvisionRunDto = { id: string; number?: string | null; date: string; portfolio: number; required: number; bookedBefore: number; adjustment: number; status: "Submitted" | "Cancelled" };
export type MicrofinanceSettingsDto = {
  companyId: string; specialMentionDays: number; substandardDays: number; doubtfulDays: number; lossDays: number; passRate: number; specialMentionRate: number;
  substandardRate: number; doubtfulRate: number; lossRate: number; provisionAccountCode: string; provisionExpenseAccountCode: string; recoveryIncomeAccountCode: string;
  takeOnAccountCode: string; shareValue: number; minimumShares: number; shareCapitalAccountCode: string; dividendTaxRate: number; dividendTaxAccountCode: string;
  dividendSourceAccountCode: string; remindersEnabled: boolean; reminderDaysBefore: number; smsSignature?: string | null; smsGateway: boolean;
  requireAppraisal: boolean; allowSelfApproval: boolean; committeeThreshold?: number | null; requireSignedAgreement: boolean;
  requireKyc: boolean; requireMinimumShares: boolean; maxDaysInArrears?: number | null; maxOpenLoans?: number | null;
};
/** One step in collecting a late loan, with its promise to pay as the repayments show it. */
export type LoanFollowUpDto = {
  id: string; loanId: string; loanNumber: string; memberId: string; memberName: string; branchName: string; date: string; kind: string; outcome: string;
  contact?: string | null; notes?: string | null; promisedAmount?: number | null; promisedOn?: string | null; promiseStatus?: "Pending" | "Kept" | "Broken" | null;
  paidTowardsPromise: number; nextActionOn?: string | null; daysLateThen: number; overdueThen: number; recordedBy?: string | null; recordedAt: string;
};
export type CollectionRowDto = {
  loanId: string; number: string; memberId: string; memberName: string; phone?: string | null; branchName: string; loanOfficerName?: string | null; status: string;
  daysInArrears: number; overdue: number; outstanding: number; classification?: string | null; followUps: number; lastFollowUpOn?: string | null; lastKind?: string | null;
  lastOutcome?: string | null; promisedAmount?: number | null; promisedOn?: string | null; promiseStatus?: "Pending" | "Kept" | "Broken" | null; nextActionOn?: string | null;
  reason: "Broken" | "PromiseDue" | "NextDue" | "NoFollowUp" | "Promised" | "Planned" | "FollowedUp"; due: boolean;
};
export type CollectionsDto = {
  asOf: string; loans: number; due: number; overdue: number; brokenPromises: number; promisesDue: number; notFollowedUp: number; promisesKept: number; rows: CollectionRowDto[];
};
/** Who may borrow from a product: each check, passed or not, and in words what was found. */
export type EligibilityDto = {
  memberId: string; productId: string; on: string; eligible: boolean;
  checks: { code: "member" | "kyc" | "membership" | "shares" | "arrears" | "loans"; passed: boolean; message: string }[];
};
export type ShareTransactionDto = {
  id: string; number?: string | null; memberId: string; memberNumber: string; memberName: string; date: string; kind: "Purchase" | "Redemption"; shares: number;
  shareValue: number; amount: number; cashAccountCode: string; reference?: string | null; takenOn: boolean; status: "Submitted" | "Cancelled";
};
export type ShareholderDto = { memberId: string; memberNumber: string; memberName: string; branchName: string; status: "Active" | "Exited"; shares: number; value: number };
export type SharesDto = { shareValue: number; minimumShares: number; members: number; shares: number; capital: number; holders: ShareholderDto[] };
export type DividendLineDto = { memberId: string; memberNumber: string; memberName: string; shareDays: number; averageShares: number; gross: number; tax: number; net: number };
export type DividendRunDto = {
  id?: string | null; number?: string | null; companyId: string; from: string; to: string; paidOn: string; declared: number; gross: number; tax: number; net: number;
  taxRate: number; members: number; reference: string; savingsProductId: string; savingsProductCode: string; status: "Preview" | "Submitted" | "Cancelled"; lines: DividendLineDto[];
};
export type SmsMessageDto = {
  id: string; memberId: string; memberName: string; phone: string; loanId: string; loanNumber: string; installmentNumber: number; dueOn: string; amount: number;
  kind: "DueSoon" | "Overdue" | "LongOverdue"; language: string; text: string; status: "Sent" | "Failed" | "NotSent"; error?: string | null; sentAt?: string | null;
};
export type ReminderRunDto = { date: string; sent: number; failed: number; notSent: number; noPhone: number; messages: SmsMessageDto[] };
