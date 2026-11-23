// The API's response shapes (see the *.Contracts projects).

export type ModuleDto = { id: string; name: string; version: string; enhances: string[] };
export type MeDto = {
  id: string; username: string; email?: string; fullName?: string; language: "en" | "am";
  calendar: "Ethiopian" | "Gregorian" | "Both"; defaultCompanyId?: string; roles: string[]; permissions: string[];
  accessAllCompanies: boolean; companyIds: string[]; employeeId?: string;
};
export type CompanyDto = {
  id: string; name: string; abbreviation: string; legalForm: string; tin: string; vatRegistrationNumber?: string; tradeLicenseNumber?: string;
  defaultCurrency: string; fiscalYearType: string; timeZone: string;
};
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
export type SalaryStructureAssignmentDto = { id: string; employeeId: string; structureId: string; base: number; fromDate: string; values?: Record<string, number> };
export type SalaryLineDto = { component: string; abbreviation: string; type: string; amount: number; formula?: string };
export type SalarySlipDto = {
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
export type AdditionalSalaryDto = {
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

export type LeaveApplicationDto = {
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
export type PettyCashRequestDto = {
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
};
export type TrialBalanceDto = {
  companyId: string; asOf: string; totalDebit: number; totalCredit: number;
  rows: { code: string; name: string; rootType: string; debit: number; credit: number; balance: number }[];
};

export type PartyDto = { id: string; companyId: string; name: string; type: "Customer" | "Supplier" | "Both"; tin?: string; vatRegistrationNumber?: string; phone?: string; creditLimit?: number | null };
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
export type WorkstationCostComponentDto = { name: string; kind: string; quantityPerHour: number; rate: number; unit?: string | null; costPerHour: number };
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
export type WorkOrderDto = {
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
export type SalaryBackPaymentDto = {
  id: string; number?: string; companyId: string; employeeId: string; employeeNumber: string; employeeName: string; newBase: number; effectiveFrom: string; effectiveTo: string;
  payrollDate: string; reason: string; reference?: string; status: string; months: BackPaymentMonthDto[]; totalGrossArrears: number; totalAdditionalTax: number;
  totalOtherDeductions: number; totalEmployerContributions: number; netArrears: number;
  entries: { name: string; abbreviation: string; type: string; amount: number; salarySlipId?: string | null }[];
};
export type TaxTableDto = { code: string; name: string; validFrom: string; validTo?: string | null; legalSource: string; slabs: { over: number; upTo?: number | null; ratePercent: number; deduction: number }[] };
export type NamingSeriesDto = { id: string; companyId: string; documentType: string; pattern: string; example: string };
export type HolidayDto = { date: string; ethiopianDate: string; name: string; amharicName?: string | null; kind: string; companyId?: string | null };
export type CashSettingsDto = { companyId: string; enableAutoRequest: boolean; minimumBalance: number; targetBalance: number; defaultCashAccountCode: string; defaultSourceAccountCode: string };
export type LeaveRuleDto = { type: string; isPaid: boolean; counting: string; maximumDays?: number | null; usesBalance: boolean; legalBasis: string };
export type OvertimeKind = "Day" | "Night" | "RestDay" | "Holiday";
export type OvertimeLineDto = { employeeId: string; employeeNumber: string; employeeName: string; date: string; kind: OvertimeKind; hours: number; hourlyRate: number; multiplier: number; amount: number; source?: string | null };
export type OvertimeSheetDto = {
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
export type InvoiceLineDto = { description: string; quantity: number; rate: number; amount: number; accountCode: string; isService: boolean; vatApplicable: boolean; itemId?: string; itemCode?: string };
export type InvoiceDto = {
  id: string; number?: string; kind: "Sales" | "Purchase"; companyId: string; partyId: string; partyName: string; partyTin?: string; supplierInvoiceNumber?: string;
  postingDate: string; dueDate: string; status: string; lines: InvoiceLineDto[]; netTotal: number; vatAmount: number; grandTotal: number;
  withholdingAmount: number; payableAmount: number; outstanding: number; isReturn: boolean; returnAgainstNumber?: string; isOpening: boolean; withholdingReceiptNumber?: string; orderReference?: string;
};
export type PaymentDto = {
  id: string; number?: string; kind: string; partyId: string; partyName: string; invoiceId: string; invoiceNumber?: string; amount: number; postingDate: string;
  bankAccountCode: string; reference?: string; status: string; allocations?: { invoiceId: string; invoiceNumber?: string; amount: number }[];
};
export type ProposedInvoiceDto = { invoiceId: string; number?: string; supplierInvoiceNumber?: string; postingDate: string; dueDate: string; daysOverdue: number; payableAmount: number; outstanding: number };
export type ProposedSupplierDto = { partyId: string; partyName: string; partyTin?: string; total: number; invoices: ProposedInvoiceDto[] };
export type PaymentProposalDto = { dueBy: string; suppliers: ProposedSupplierDto[]; total: number };
export type PaymentRunDto = { payments: PaymentDto[]; total: number };
export type MaterialRequestDto = {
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
export type AssetDto = {
  id: string; number?: string; companyId: string; description: string; categoryId: string; categoryName: string; availableForUse: string; tagNumber?: string;
  location?: string; custodian?: string; parentAssetId?: string; parentAssetNumber?: string; purchaseReference?: string; cost: number; residualValue: number;
  method: "StraightLine" | "DecliningBalance"; usefulLifeMonths: number; decliningRatePercent?: number; depreciationStart: string; openingAccumulatedDepreciation: number;
  accumulatedDepreciation: number; bookValue: number; depreciatedUpTo?: string; status: string; state: "Draft" | "InUse" | "FullyDepreciated" | "Disposed" | "Cancelled";
  disposedOn?: string; disposalMethod?: string; disposalProceeds?: number; disposalReason?: string; schedule?: DepreciationScheduleRow[];
};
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
export type EmployeeLoanDto = {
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
export type ItemDto = { id: string; companyId: string; code: string; name: string; uom: string; group?: string; isStockItem: boolean; isActive: boolean };
export type WarehouseDto = { id: string; companyId: string; code: string; name: string; stockAccountCode: string };
export type ItemStockSettingDto = { itemId: string; method: "MovingAverage" | "Fifo"; hasMovements: boolean };
/** An item's reorder level in one warehouse: order about reorderQty once the stock there is at or below level. */
export type ReorderLevelDto = { warehouseId: string; warehouse: string; level: number; reorderQty: number };
export type ReorderRow = {
  itemId: string; itemCode: string; itemName: string; uom: string; warehouseId: string; warehouse: string; onHand: number; level: number; reorderQty: number; shortfall: number; suggestedQty: number;
};
export type ReorderReportDto = { companyId: string; asOf: string; rows: ReorderRow[] };
export type StockEntryLineDto = {
  itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate?: number; sourceWarehouseId?: string; sourceWarehouse?: string;
  targetWarehouseId?: string; targetWarehouse?: string; value: number;
};
export type StockEntryDto = {
  id: string; number?: string; companyId: string; purpose: "Receipt" | "Issue" | "Transfer" | "Reconciliation"; postingDate: string; status: string; counterAccountCode: string;
  remark?: string; lines: StockEntryLineDto[]; totalValue: number; partyId?: string; partyName?: string; reference?: string;
  materialRequestId?: string; materialRequestNumber?: string;
};
export type LandedCostDto = {
  id: string; number?: string; companyId: string; receiptId: string; receiptNumber: string; postingDate: string; status: string; remark?: string; totalCharges: number;
  charges: { description: string; amount: number; basis: string; accountCode: string }[];
  lines: { receiptLineIndex: number; itemId: string; itemCode: string; itemName: string; qty: number; receivedValue: number; weight?: number; volume?: number; allocated: number }[];
};
export type StockBalanceRow = { itemId: string; itemCode: string; itemName: string; uom: string; warehouseId: string; warehouse: string; qty: number; rate: number; value: number; method: string };
export type StockBalanceDto = { companyId: string; asOf: string; rows: StockBalanceRow[]; totalValue: number };
export type StockLedgerDto = {
  itemId: string; itemCode: string; itemName: string;
  rows: { date: string; voucher: string; warehouse: string; qty: number; rate: number; valueChange: number; qtyAfter: number; valueAfter: number }[];
};
export type PurchaseOrderLineDto = { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate: number; amount: number; warehouseId?: string; receivedQty: number; billedQty: number };
export type PurchaseOrderDto = {
  id: string; number?: string; companyId: string; supplierId: string; supplierName: string; orderDate: string; requiredBy: string; status: string;
  state: "Draft" | "ToReceiveAndBill" | "ToReceive" | "ToBill" | "Completed" | "Closed" | "Cancelled";
  lines: PurchaseOrderLineDto[]; netTotal: number; percentReceived: number; percentBilled: number; remark?: string;
  agreementId?: string; agreementNumber?: string; billedBeyondReceived?: boolean; materialRequestNumber?: string;
};
export type AgreementLineDto = { itemId: string; itemCode: string; itemName: string; uom: string; rate: number; plannedQty?: number; calledQty: number; calledAmount: number; remainingQty?: number };
export type BlanketAgreementDto = {
  id: string; number?: string; companyId: string; supplierId: string; supplierName: string; agreementDate: string; validFrom: string; validTo: string; status: string;
  state: "Draft" | "Active" | "Exhausted" | "Expired" | "Cancelled"; amountLimit?: number; calledAmount: number; remainingAmount?: number;
  lines: AgreementLineDto[]; callOffs: { orderId: string; number?: string; orderDate: string; amount: number; state: string }[]; remark?: string;
};
export type SalesOrderLineDto = { itemId: string; itemCode: string; itemName: string; uom: string; qty: number; rate: number; amount: number; warehouseId?: string; deliveredQty: number; billedQty: number };
export type SalesOrderDto = {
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
export type PieceworkSheetDto = {
  id: string; number?: string | null; companyId: string; payrollDate: string; status: string; remark?: string | null; lines: PieceworkLineDto[]; total: number;
  additionalSalaryId?: string | null; additionalSalaryNumber?: string | null;
};
export type PieceworkSuggestionDto = { lines: PieceworkLineDto[]; unrated: { operation: string; quantity: number }[]; alreadyPaid: number };

export type MachineDowntimeDto = {
  workstationId?: string | null; equipment: string; breakdowns: number; breakdownHours: number; plannedHours: number; downtimeHours: number; runningHours: number;
  mttr?: number | null; mtbf?: number | null; availability?: number | null; requests: number; labourHours: number; partsValue: number; stillDown: number;
};
export type DowntimeReportDto = { from: string; to: string; machines: MachineDowntimeDto[]; breakdowns: number; breakdownHours: number; plannedHours: number; labourHours: number; partsValue: number };
