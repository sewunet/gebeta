import { Outlet, createRootRoute, createRoute, createRouter, lazyRouteComponent, redirect, useRouterState } from "@tanstack/react-router";
import { ConfirmHost } from "../ui/fiori";
import { validateKind } from "../pages/accounting/invoices/shared";
import { lifecycleSearch, type LifecycleSearch } from "../lib/lifecycle";
import { validateItem, validatePurpose, validateRequestType } from "../pages/stock/search";
import { posView } from "../pages/pos/view";
import { LIST_PARAM } from "../lib/listAddress";
import { Layout } from "./Layout";
import { ScreenFailed, ScreenMissing } from "./Problem";
import { FormCheck } from "./FormCheck";
import { UnsavedGuard } from "./UnsavedGuard";

/** The till and the kitchen display are pages of their own, without the shell bar and the menu. */
function Root() {
  const alone = useRouterState({ select: (s) => /^\/(pos|kds)\/?$/.test(s.location.pathname) });
  return alone ? <><Outlet /><ConfirmHost /></> : <><Layout /><UnsavedGuard /><FormCheck /></>;
}

const root = createRootRoute({
  component: Root,
  // Every list keeps its filters in the address (ui/useListAddress), also on a page that checks its own parameters.
  validateSearch: (s: Record<string, unknown>): { [LIST_PARAM]?: string } => (typeof s[LIST_PARAM] === "string" ? { [LIST_PARAM]: s[LIST_PARAM] } : {}),
});

const inbox = createRoute({ getParentRoute: () => root, path: "/inbox", component: lazyRouteComponent(() => import("../pages/Inbox"), "Inbox") });
const salesOrders = createRoute({ getParentRoute: () => root, path: "/selling/orders", component: lazyRouteComponent(() => import("../pages/selling/SalesOrders"), "SalesOrders") });
const quotations = createRoute({ getParentRoute: () => root, path: "/selling/quotations", component: lazyRouteComponent(() => import("../pages/selling/Quotations"), "Quotations") });
const quotationOpen = createRoute({ getParentRoute: () => root, path: "/selling/quotations/$id", component: lazyRouteComponent(() => import("../pages/selling/Quotations"), "QuotationOpen") });
const margins = createRoute({ getParentRoute: () => root, path: "/selling/margins", component: lazyRouteComponent(() => import("../pages/selling/Margins"), "Margins") });
const salesGuarantees = createRoute({ getParentRoute: () => root, path: "/selling/guarantees", component: lazyRouteComponent(() => import("../pages/selling/Guarantees"), "SalesGuarantees") });
const priceLists = createRoute({ getParentRoute: () => root, path: "/selling/price-lists", component: lazyRouteComponent(() => import("../pages/selling/PriceLists"), "PriceLists") });
const salesAnalysis = createRoute({ getParentRoute: () => root, path: "/selling/analysis", component: lazyRouteComponent(() => import("../pages/selling/Analysis"), "SalesAnalysis") });
const purchaseAnalysis = createRoute({ getParentRoute: () => root, path: "/buying/analysis", component: lazyRouteComponent(() => import("../pages/selling/Analysis"), "PurchaseAnalysis") });
const printQuotation = createRoute({ getParentRoute: () => root, path: "/print/quotation/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "QuotationPrint") });
const salesOrderNew = createRoute({ getParentRoute: () => root, path: "/selling/orders/new", component: lazyRouteComponent(() => import("../pages/selling/SalesOrders"), "SalesOrderCreate"),
  validateSearch: lifecycleSearch });
const salesOrder = createRoute({ getParentRoute: () => root, path: "/selling/orders/$id", component: lazyRouteComponent(() => import("../pages/selling/SalesOrders"), "SalesOrderDetail") });
const tenders = createRoute({ getParentRoute: () => root, path: "/buying/tenders", component: lazyRouteComponent(() => import("../pages/buying/Tenders"), "Tenders") });
const rfqs = createRoute({ getParentRoute: () => root, path: "/buying/rfqs", component: lazyRouteComponent(() => import("../pages/buying/Rfqs"), "Rfqs") });
const printRfq = createRoute({ getParentRoute: () => root, path: "/print/rfq/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "RfqPrint") });
const lettersOfCredit = createRoute({ getParentRoute: () => root, path: "/buying/letters-of-credit", component: lazyRouteComponent(() => import("../pages/buying/LettersOfCredit"), "LettersOfCredit") });
const purchaseOrders = createRoute({ getParentRoute: () => root, path: "/buying/orders", component: lazyRouteComponent(() => import("../pages/buying/PurchaseOrders"), "PurchaseOrders") });
const purchaseOrderNew = createRoute({ getParentRoute: () => root, path: "/buying/orders/new", component: lazyRouteComponent(() => import("../pages/buying/PurchaseOrders"), "PurchaseOrderCreate"),
  validateSearch: (s: Record<string, unknown>): { agreement?: string; reorder?: string; mr?: string } & LifecycleSearch =>
    ({ agreement: typeof s.agreement === "string" ? s.agreement : undefined, reorder: typeof s.reorder === "string" ? s.reorder : undefined,
      mr: typeof s.mr === "string" ? s.mr : undefined, ...lifecycleSearch(s) }) });
const purchaseOrder = createRoute({ getParentRoute: () => root, path: "/buying/orders/$id", component: lazyRouteComponent(() => import("../pages/buying/PurchaseOrders"), "PurchaseOrderDetail") });
const agreements = createRoute({ getParentRoute: () => root, path: "/buying/agreements", component: lazyRouteComponent(() => import("../pages/buying/Agreements"), "Agreements") });
const agreementNew = createRoute({ getParentRoute: () => root, path: "/buying/agreements/new", component: lazyRouteComponent(() => import("../pages/buying/Agreements"), "AgreementCreate"), validateSearch: lifecycleSearch });
const agreement = createRoute({ getParentRoute: () => root, path: "/buying/agreements/$id", component: lazyRouteComponent(() => import("../pages/buying/Agreements"), "AgreementDetail") });
const items = createRoute({ getParentRoute: () => root, path: "/items", component: lazyRouteComponent(() => import("../pages/stock/Items"), "Items") });
const item = createRoute({ getParentRoute: () => root, path: "/items/$id", component: lazyRouteComponent(() => import("../pages/stock/Items"), "ItemDetail") });
const warehouses = createRoute({ getParentRoute: () => root, path: "/stock/warehouses", component: lazyRouteComponent(() => import("../pages/stock/Warehouses"), "Warehouses") });
const stockEntries = createRoute({ getParentRoute: () => root, path: "/stock/entries", component: lazyRouteComponent(() => import("../pages/stock/StockEntries"), "StockEntries") });
const stockEntryNew = createRoute({ getParentRoute: () => root, path: "/stock/entries/new", component: lazyRouteComponent(() => import("../pages/stock/StockEntries"), "StockEntryCreate"),
  validateSearch: validatePurpose });
const serials = createRoute({ getParentRoute: () => root, path: "/stock/serials", component: lazyRouteComponent(() => import("../pages/stock/Serials"), "Serials") });
const serial = createRoute({ getParentRoute: () => root, path: "/stock/serials/$id", component: lazyRouteComponent(() => import("../pages/stock/Serials"), "SerialDetail") });
const stockEntry = createRoute({ getParentRoute: () => root, path: "/stock/entries/$id", component: lazyRouteComponent(() => import("../pages/stock/StockEntries"), "StockEntryDetail") });
const transportOrders = createRoute({ getParentRoute: () => root, path: "/buying/transport", component: lazyRouteComponent(() => import("../pages/buying/Transport"), "Transport") });
const transit = createRoute({ getParentRoute: () => root, path: "/stock/transit", component: lazyRouteComponent(() => import("../pages/stock/Transit"), "Transit"),
  validateSearch: (s: Record<string, unknown>): { receive?: string } => ({ receive: typeof s.receive === "string" ? s.receive : undefined }) });
const supplyPlans = createRoute({ getParentRoute: () => root, path: "/stock/supply-plans", component: lazyRouteComponent(() => import("../pages/stock/SupplyPlans"), "SupplyPlans") });
const materialRequests = createRoute({ getParentRoute: () => root, path: "/stock/material-requests", component: lazyRouteComponent(() => import("../pages/stock/MaterialRequests"), "MaterialRequests") });
const materialRequestNew = createRoute({ getParentRoute: () => root, path: "/stock/material-requests/new", component: lazyRouteComponent(() => import("../pages/stock/MaterialRequests"), "MaterialRequestCreate"),
  validateSearch: validateRequestType });
const materialRequest = createRoute({ getParentRoute: () => root, path: "/stock/material-requests/$id", component: lazyRouteComponent(() => import("../pages/stock/MaterialRequests"), "MaterialRequestDetail") });
const stockBalance = createRoute({ getParentRoute: () => root, path: "/stock/balance", component: lazyRouteComponent(() => import("../pages/stock/StockReports"), "StockBalance") });
const stockReorder = createRoute({ getParentRoute: () => root, path: "/stock/reorder", component: lazyRouteComponent(() => import("../pages/stock/StockReports"), "StockReorder") });
const stockLedger = createRoute({ getParentRoute: () => root, path: "/stock/ledger", component: lazyRouteComponent(() => import("../pages/stock/StockReports"), "StockLedger"),
  validateSearch: validateItem });

const dashboard = createRoute({ getParentRoute: () => root, path: "/", component: lazyRouteComponent(() => import("../pages/Home"), "Home") });
const companies = createRoute({ getParentRoute: () => root, path: "/companies", component: lazyRouteComponent(() => import("../pages/Companies"), "Companies") });
const employees = createRoute({ getParentRoute: () => root, path: "/employees", component: lazyRouteComponent(() => import("../pages/Employees"), "Employees") });
const printDesigns = createRoute({ getParentRoute: () => root, path: "/settings/print-designs", component: lazyRouteComponent(() => import("../pages/settings/PrintDesigns"), "PrintDesigns"),
  validateSearch: (s: Record<string, unknown>) => (typeof s.kind === "string" ? { kind: s.kind } : {}) as { kind?: string } });
const printDesign = createRoute({ getParentRoute: () => root, path: "/settings/print-designs/$id", component: lazyRouteComponent(() => import("../pages/settings/PrintDesigns"), "PrintDesignEditor"),
  validateSearch: (s: Record<string, unknown>) => (typeof s.kind === "string" ? { kind: s.kind } : {}) as { kind?: string } });
const alerts = createRoute({ getParentRoute: () => root, path: "/alerts", component: lazyRouteComponent(() => import("../pages/Alerts"), "Alerts") });
const departments = createRoute({ getParentRoute: () => root, path: "/departments", component: lazyRouteComponent(() => import("../pages/Departments"), "Departments") });
const letters = createRoute({ getParentRoute: () => root, path: "/letters/incoming", component: lazyRouteComponent(() => import("../pages/documents/Letters"), "Letters") });
const letterOne = createRoute({ getParentRoute: () => root, path: "/letters/incoming/$id", component: lazyRouteComponent(() => import("../pages/documents/LetterDetail"), "LetterDetail") });
const overdueLetters = createRoute({ getParentRoute: () => root, path: "/letters/overdue", component: lazyRouteComponent(() => import("../pages/documents/Registers"), "OverdueLetters") });
const printRegister = createRoute({ getParentRoute: () => root, path: "/print/letter-register",
  validateSearch: (s: Record<string, unknown>): { kind?: "Incoming" | "Letters" | "Memos"; from?: string; to?: string } => {
    const day = (v: unknown) => (typeof v === "string" && /^\d{4}-\d\d-\d\d$/.test(v) ? v : undefined);
    return { kind: s.kind === "Incoming" || s.kind === "Letters" || s.kind === "Memos" ? s.kind : undefined, from: day(s.from), to: day(s.to) };
  }, component: lazyRouteComponent(() => import("../pages/documents/Registers"), "RegisterPrint") });
const myLetters = createRoute({ getParentRoute: () => root, path: "/me/letters", component: lazyRouteComponent(() => import("../pages/documents/Letters"), "MyLetters") });
const outgoing = createRoute({ getParentRoute: () => root, path: "/letters/outgoing", component: lazyRouteComponent(() => import("../pages/documents/Outgoing"), "OutgoingLetters") });
const mySignature = createRoute({ getParentRoute: () => root, path: "/me/signature", component: lazyRouteComponent(() => import("../pages/documents/Seals"), "MySignature") });
const stamps = createRoute({ getParentRoute: () => root, path: "/letters/stamps", component: lazyRouteComponent(() => import("../pages/documents/Seals"), "Stamps") });
const outgoingNew = createRoute({ getParentRoute: () => root, path: "/letters/outgoing/new", validateSearch: (s: Record<string, unknown>): { answers?: string } => (typeof s.answers === "string" ? { answers: s.answers } : {}), component: lazyRouteComponent(() => import("../pages/documents/OutgoingForm"), "OutgoingForm") });
const outgoingOne = createRoute({ getParentRoute: () => root, path: "/letters/outgoing/$id", component: lazyRouteComponent(() => import("../pages/documents/OutgoingDetail"), "OutgoingDetail") });
const outgoingEdit = createRoute({ getParentRoute: () => root, path: "/letters/outgoing/$id/edit", component: lazyRouteComponent(() => import("../pages/documents/OutgoingForm"), "OutgoingForm") });
const myWriting = createRoute({ getParentRoute: () => root, path: "/me/writing", component: lazyRouteComponent(() => import("../pages/documents/Outgoing"), "MyWriting") });
const printLetter = createRoute({ getParentRoute: () => root, path: "/print/letter/$id", component: lazyRouteComponent(() => import("../pages/documents/LetterPrint"), "LetterPrint") });
const costCenters = createRoute({ getParentRoute: () => root, path: "/cost-centers", component: lazyRouteComponent(() => import("../pages/CostCenters"), "CostCenters") });
const companyPage = createRoute({ getParentRoute: () => root, path: "/companies/$id", component: lazyRouteComponent(() => import("../pages/Companies"), "CompanyDetail") });
const users = createRoute({ getParentRoute: () => root, path: "/users", component: lazyRouteComponent(() => import("../pages/Users"), "Users") });
const userPage = createRoute({ getParentRoute: () => root, path: "/users/$id", component: lazyRouteComponent(() => import("../pages/Users"), "UserDetail") });
const roles = createRoute({ getParentRoute: () => root, path: "/roles", component: lazyRouteComponent(() => import("../pages/Roles"), "Roles") });
const roleNew = createRoute({ getParentRoute: () => root, path: "/roles/new", component: lazyRouteComponent(() => import("../pages/Roles"), "RoleCreate"),
  validateSearch: (s: Record<string, unknown>): { from?: string } => (typeof s.from === "string" ? { from: s.from } : {}) });
const rolePage = createRoute({ getParentRoute: () => root, path: "/roles/$id", component: lazyRouteComponent(() => import("../pages/Roles"), "RoleDetail") });
const myPayslips = createRoute({ getParentRoute: () => root, path: "/me/payslips", component: lazyRouteComponent(() => import("../pages/me/MyPayslips"), "MyPayslips") });
const myPayslip = createRoute({ getParentRoute: () => root, path: "/me/payslips/$id", component: lazyRouteComponent(() => import("../pages/me/MyPayslips"), "MyPayslip") });
const myLeave = createRoute({ getParentRoute: () => root, path: "/me/leave", component: lazyRouteComponent(() => import("../pages/me/MyLeave"), "MyLeave") });
const employeePage = createRoute({ getParentRoute: () => root, path: "/employees/$id", component: lazyRouteComponent(() => import("../pages/Employees"), "EmployeeDetail") });
const slips = createRoute({ getParentRoute: () => root, path: "/payroll/slips", component: lazyRouteComponent(() => import("../pages/payroll/Slips"), "Slips") });
const slip = createRoute({ getParentRoute: () => root, path: "/payroll/slips/$id", component: lazyRouteComponent(() => import("../pages/payroll/SlipDetail"), "SlipDetail") });
const run = createRoute({ getParentRoute: () => root, path: "/payroll/run", component: lazyRouteComponent(() => import("../pages/payroll/Run"), "Run") });
const structures = createRoute({ getParentRoute: () => root, path: "/payroll/structures", component: lazyRouteComponent(() => import("../pages/payroll/Structures"), "Structures") });
const structureNew = createRoute({ getParentRoute: () => root, path: "/payroll/structures/new", component: lazyRouteComponent(() => import("../pages/payroll/Structures"), "StructureCreate") });
const structure = createRoute({ getParentRoute: () => root, path: "/payroll/structures/$id", component: lazyRouteComponent(() => import("../pages/payroll/Structures"), "StructureDetail") });
const additionalSalaries = createRoute({ getParentRoute: () => root, path: "/payroll/additional-salary", component: lazyRouteComponent(() => import("../pages/payroll/AdditionalSalaries"), "AdditionalSalaries") });
const additionalSalaryNew = createRoute({ getParentRoute: () => root, path: "/payroll/additional-salary/new", component: lazyRouteComponent(() => import("../pages/payroll/AdditionalSalaries"), "AdditionalSalaryCreate"),
  validateSearch: lifecycleSearch });
const loans = createRoute({ getParentRoute: () => root, path: "/payroll/loans", component: lazyRouteComponent(() => import("../pages/payroll/Loans"), "Loans") });
const distributions = createRoute({ getParentRoute: () => root, path: "/payroll/distributions", component: lazyRouteComponent(() => import("../pages/payroll/Distributions"), "Distributions") });
const salaryScale = createRoute({ getParentRoute: () => root, path: "/payroll/salary-scale", component: lazyRouteComponent(() => import("../pages/payroll/SalaryScale"), "SalaryScale") });
const loanNew = createRoute({ getParentRoute: () => root, path: "/payroll/loans/new", component: lazyRouteComponent(() => import("../pages/payroll/Loans"), "LoanCreate"),
  validateSearch: lifecycleSearch });
const loan = createRoute({ getParentRoute: () => root, path: "/payroll/loans/$id", component: lazyRouteComponent(() => import("../pages/payroll/Loans"), "LoanDetail") });
const additionalSalary = createRoute({ getParentRoute: () => root, path: "/payroll/additional-salary/$id", component: lazyRouteComponent(() => import("../pages/payroll/AdditionalSalaries"), "AdditionalSalaryDetail") });
const calculator = createRoute({ getParentRoute: () => root, path: "/payroll/calculator", component: lazyRouteComponent(() => import("../pages/payroll/Calculator"), "Calculator") });
const leave = createRoute({ getParentRoute: () => root, path: "/hr/leave", component: lazyRouteComponent(() => import("../pages/hr/Leave"), "Leave") });
const leavePlans = createRoute({ getParentRoute: () => root, path: "/hr/leave-plans", component: lazyRouteComponent(() => import("../pages/hr/LeavePlans"), "LeavePlans") });
const claims = createRoute({ getParentRoute: () => root, path: "/hr/claims", component: lazyRouteComponent(() => import("../pages/hr/Claims"), "Claims") });
const advances = createRoute({ getParentRoute: () => root, path: "/hr/advances", component: lazyRouteComponent(() => import("../pages/hr/Claims"), "Advances") });
const separations = createRoute({ getParentRoute: () => root, path: "/hr/separations", component: lazyRouteComponent(() => import("../pages/hr/Separations"), "Separations") });
const discipline = createRoute({ getParentRoute: () => root, path: "/hr/discipline", component: lazyRouteComponent(() => import("../pages/hr/Discipline"), "Discipline") });
const guarantees = createRoute({ getParentRoute: () => root, path: "/hr/guarantees", component: lazyRouteComponent(() => import("../pages/hr/Guarantees"), "Guarantees") });
const jobChanges = createRoute({ getParentRoute: () => root, path: "/hr/job-changes", component: lazyRouteComponent(() => import("../pages/hr/JobChanges"), "JobChanges") });
const vacancies = createRoute({ getParentRoute: () => root, path: "/hr/vacancies", component: lazyRouteComponent(() => import("../pages/hr/Vacancies"), "Vacancies") });
const myVacancies = createRoute({ getParentRoute: () => root, path: "/me/vacancies", component: lazyRouteComponent(() => import("../pages/hr/Vacancies"), "MyVacancies") });
const printVacancy = createRoute({ getParentRoute: () => root, path: "/print/vacancy/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "VacancyPrint") });
const printJobChange = createRoute({ getParentRoute: () => root, path: "/print/job-change/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "JobChangePrint") });
const appraisals = createRoute({ getParentRoute: () => root, path: "/hr/appraisals", component: lazyRouteComponent(() => import("../pages/hr/Appraisals"), "Appraisals") });
const myAppraisals = createRoute({ getParentRoute: () => root, path: "/me/appraisals", component: lazyRouteComponent(() => import("../pages/hr/Appraisals"), "MyAppraisals") });
const perDiemGrades = createRoute({ getParentRoute: () => root, path: "/hr/per-diem-grades", component: lazyRouteComponent(() => import("../pages/hr/Claims"), "PerDiemGrades") });
const attendance = createRoute({ getParentRoute: () => root, path: "/hr/attendance", component: lazyRouteComponent(() => import("../pages/hr/Attendance"), "Attendance") });
const branchOffices = createRoute({ getParentRoute: () => root, path: "/hr/branch-offices", component: lazyRouteComponent(() => import("../pages/hr/BranchOffices"), "BranchOffices") });
const timeClock = createRoute({ getParentRoute: () => root, path: "/hr/time-clock", component: lazyRouteComponent(() => import("../pages/hr/TimeClock"), "TimeClock") });
const training = createRoute({ getParentRoute: () => root, path: "/hr/training", component: lazyRouteComponent(() => import("../pages/hr/Training"), "Training"),
  validateSearch: (s: Record<string, unknown>): { tab?: "plan" | "commitments" } => (s.tab === "plan" || s.tab === "commitments" ? { tab: s.tab } : {}) });
const records = createRoute({ getParentRoute: () => root, path: "/hr/records", component: lazyRouteComponent(() => import("../pages/hr/Records"), "Records") });
const myRecord = createRoute({ getParentRoute: () => root, path: "/me/record", component: lazyRouteComponent(() => import("../pages/hr/Records"), "MyRecord") });
const myTraining = createRoute({ getParentRoute: () => root, path: "/me/training", component: lazyRouteComponent(() => import("../pages/hr/Training"), "MyTraining") });
const printCommitment = createRoute({ getParentRoute: () => root, path: "/print/training-commitment/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "TrainingCommitmentPrint") });
const cashiers = createRoute({ getParentRoute: () => root, path: "/cash/cashiers", component: lazyRouteComponent(() => import("../pages/cash/Cashiers"), "Cashiers") });
const cashier = createRoute({ getParentRoute: () => root, path: "/cash/cashiers/$id", component: lazyRouteComponent(() => import("../pages/cash/CashierDetail"), "CashierDetail") });
const pettyCash = createRoute({ getParentRoute: () => root, path: "/cash/petty-cash", component: lazyRouteComponent(() => import("../pages/cash/PettyCash"), "PettyCash") });
const accounts = createRoute({ getParentRoute: () => root, path: "/accounting/accounts", component: lazyRouteComponent(() => import("../pages/accounting/Accounts"), "Accounts") });
const journals = createRoute({ getParentRoute: () => root, path: "/accounting/journals", component: lazyRouteComponent(() => import("../pages/accounting/journals/JournalList"), "JournalList") });
const journalNew = createRoute({ getParentRoute: () => root, path: "/accounting/journals/new", component: lazyRouteComponent(() => import("../pages/accounting/journals/JournalCreate"), "JournalCreate"),
  validateSearch: lifecycleSearch });
const journalVoucher = createRoute({ getParentRoute: () => root, path: "/accounting/journals/$id/voucher", component: lazyRouteComponent(() => import("../pages/vouchers/Vouchers"), "JournalVoucher") });
const paymentVoucher = createRoute({ getParentRoute: () => root, path: "/accounting/payments/$id/voucher", component: lazyRouteComponent(() => import("../pages/vouchers/Vouchers"), "PaymentVoucher") });
const purchaseVoucher = createRoute({ getParentRoute: () => root, path: "/accounting/invoices/$id/voucher", component: lazyRouteComponent(() => import("../pages/vouchers/Vouchers"), "PurchaseVoucher") });
const cashVoucher = createRoute({ getParentRoute: () => root, path: "/cash/cashiers/$id/voucher/$number", component: lazyRouteComponent(() => import("../pages/vouchers/Vouchers"), "CashVoucher") });
const printStockEntry = createRoute({ getParentRoute: () => root, path: "/print/stock-entry/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "StockEntryPrint") });
const printPurchaseOrder = createRoute({ getParentRoute: () => root, path: "/print/purchase-order/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "PurchaseOrderPrint") });
const printSalesOrder = createRoute({ getParentRoute: () => root, path: "/print/sales-order/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "SalesOrderPrint") });
const printMaterialRequest = createRoute({ getParentRoute: () => root, path: "/print/material-request/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "MaterialRequestPrint") });
const printTransportOrder = createRoute({ getParentRoute: () => root, path: "/print/transport-order/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "TransportOrderPrint") });
const printClaim = createRoute({ getParentRoute: () => root, path: "/print/claim/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "ClaimPrint") });
const printCustomerAdvance = createRoute({ getParentRoute: () => root, path: "/print/customer-advance/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "CustomerAdvancePrint") });
const printSeparation = createRoute({ getParentRoute: () => root, path: "/print/separation/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "ClearancePrint") });
const printDiscipline = createRoute({ getParentRoute: () => root, path: "/print/discipline/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "DisciplinePrint") });
const printGuarantee = createRoute({ getParentRoute: () => root, path: "/print/guarantee/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "GuaranteePrint") });
const printAssetLoan = createRoute({ getParentRoute: () => root, path: "/print/asset-loan/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "AssetLoanPrint") });
const journal = createRoute({ getParentRoute: () => root, path: "/accounting/journals/$id", component: lazyRouteComponent(() => import("../pages/accounting/journals/JournalDetail"), "JournalDetail") });
const trialBalance = createRoute({ getParentRoute: () => root, path: "/accounting/trial-balance", component: lazyRouteComponent(() => import("../pages/accounting/TrialBalance"), "TrialBalance") });
const parties = createRoute({ getParentRoute: () => root, path: "/accounting/parties", component: lazyRouteComponent(() => import("../pages/accounting/Parties"), "Parties") });
const partyStatement = createRoute({ getParentRoute: () => root, path: "/accounting/parties/$id/statement", component: lazyRouteComponent(() => import("../pages/accounting/PartyStatement"), "PartyStatement") });
const party = createRoute({ getParentRoute: () => root, path: "/accounting/parties/$id", component: lazyRouteComponent(() => import("../pages/accounting/PartyDetail"), "PartyDetail") });
const invoices = createRoute({ getParentRoute: () => root, path: "/accounting/invoices", component: lazyRouteComponent(() => import("../pages/accounting/invoices/InvoiceList"), "InvoiceList"), validateSearch: validateKind });
const advancesPage = createRoute({ getParentRoute: () => root, path: "/accounting/advances", component: lazyRouteComponent(() => import("../pages/accounting/Advances"), "Advances") });
const printAdvance = createRoute({ getParentRoute: () => root, path: "/print/advance/$id", component: lazyRouteComponent(() => import("../pages/vouchers/Documents"), "AdvancePrint") });
const invoiceNew = createRoute({ getParentRoute: () => root, path: "/accounting/invoices/new", component: lazyRouteComponent(() => import("../pages/accounting/invoices/InvoiceCreate"), "InvoiceCreate"), validateSearch: validateKind });
const invoice = createRoute({ getParentRoute: () => root, path: "/accounting/invoices/$id", component: lazyRouteComponent(() => import("../pages/accounting/invoices/InvoiceDetail"), "InvoiceDetail") });
const recurringList = createRoute({ getParentRoute: () => root, path: "/accounting/recurring", component: lazyRouteComponent(() => import("../pages/accounting/Recurring"), "RecurringList") });
const recurringOne = createRoute({ getParentRoute: () => root, path: "/accounting/recurring/$id", component: lazyRouteComponent(() => import("../pages/accounting/Recurring"), "RecurringDetail") });
const budgetList = createRoute({ getParentRoute: () => root, path: "/accounting/budgets", component: lazyRouteComponent(() => import("../pages/accounting/Budgets"), "BudgetList") });
const budgetOne = createRoute({ getParentRoute: () => root, path: "/accounting/budgets/$id", component: lazyRouteComponent(() => import("../pages/accounting/Budgets"), "BudgetDetail") });
const workstations = createRoute({ getParentRoute: () => root, path: "/manufacturing/workstations", component: lazyRouteComponent(() => import("../pages/manufacturing/Manufacturing"), "Workstations") });
const boms = createRoute({ getParentRoute: () => root, path: "/manufacturing/boms", component: lazyRouteComponent(() => import("../pages/manufacturing/Manufacturing"), "BomList") });
const bomNew = createRoute({ getParentRoute: () => root, path: "/manufacturing/boms/new", component: lazyRouteComponent(() => import("../pages/manufacturing/Manufacturing"), "BomCreate") });
const bom = createRoute({ getParentRoute: () => root, path: "/manufacturing/boms/$id", component: lazyRouteComponent(() => import("../pages/manufacturing/Manufacturing"), "BomDetail") });
const workOrders = createRoute({ getParentRoute: () => root, path: "/manufacturing/work-orders", component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "WorkOrderList") });
const workOrderNew = createRoute({ getParentRoute: () => root, path: "/manufacturing/work-orders/new", validateSearch: lifecycleSearch, component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "WorkOrderCreate") });
const workOrder = createRoute({ getParentRoute: () => root, path: "/manufacturing/work-orders/$id", component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "WorkOrderDetail") });
const jobCards = createRoute({ getParentRoute: () => root, path: "/manufacturing/job-cards", component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "JobCards") });
const maintenanceList = createRoute({ getParentRoute: () => root, path: "/manufacturing/maintenance", component: lazyRouteComponent(() => import("../pages/manufacturing/Maintenance"), "MaintenanceList") });
const maintenanceOne = createRoute({ getParentRoute: () => root, path: "/manufacturing/maintenance/$id", component: lazyRouteComponent(() => import("../pages/manufacturing/Maintenance"), "MaintenanceDetail") });
const backPayments = createRoute({ getParentRoute: () => root, path: "/payroll/back-payments", component: lazyRouteComponent(() => import("../pages/payroll/BackPayments"), "BackPaymentList"),
  validateSearch: lifecycleSearch });
const backPayment = createRoute({ getParentRoute: () => root, path: "/payroll/back-payments/$id", component: lazyRouteComponent(() => import("../pages/payroll/BackPayments"), "BackPaymentDetail") });
const taxTables = createRoute({ getParentRoute: () => root, path: "/payroll/tax-tables", component: lazyRouteComponent(() => import("../pages/payroll/TaxTables"), "TaxTables") });
const namingSeries = createRoute({ getParentRoute: () => root, path: "/settings/naming-series", component: lazyRouteComponent(() => import("../pages/Settings"), "NamingSeries") });
const holidays = createRoute({ getParentRoute: () => root, path: "/settings/holidays", component: lazyRouteComponent(() => import("../pages/Settings"), "Holidays") });
const pieceRates = createRoute({ getParentRoute: () => root, path: "/payroll/piece-rates", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceRates") });
const pieceworkList = createRoute({ getParentRoute: () => root, path: "/payroll/piecework", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceworkList") });
const pieceworkNew = createRoute({ getParentRoute: () => root, path: "/payroll/piecework/new", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceworkCreate") });
const pieceworkOne = createRoute({ getParentRoute: () => root, path: "/payroll/piecework/$id", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceworkDetail") });
const overtimeList = createRoute({ getParentRoute: () => root, path: "/payroll/overtime", component: lazyRouteComponent(() => import("../pages/payroll/Overtime"), "OvertimeList") });
const overtimeNew = createRoute({ getParentRoute: () => root, path: "/payroll/overtime/new", component: lazyRouteComponent(() => import("../pages/payroll/Overtime"), "OvertimeCreate"),
  validateSearch: (s: Record<string, unknown>): { from?: string; to?: string; source?: "JobCards" | "Attendance" } => ({
    from: typeof s.from === "string" ? s.from : undefined, to: typeof s.to === "string" ? s.to : undefined,
    source: s.source === "Attendance" || s.source === "JobCards" ? s.source : undefined }) });
const overtimeOne = createRoute({ getParentRoute: () => root, path: "/payroll/overtime/$id", component: lazyRouteComponent(() => import("../pages/payroll/Overtime"), "OvertimeDetail") });
const downtime = createRoute({ getParentRoute: () => root, path: "/manufacturing/downtime", component: lazyRouteComponent(() => import("../pages/manufacturing/Downtime"), "DowntimeReport") });
const jobCard = createRoute({ getParentRoute: () => root, path: "/manufacturing/job-cards/$id", component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "JobCardDetail") });
const maintenancePlans = createRoute({ getParentRoute: () => root, path: "/manufacturing/maintenance-plans", component: lazyRouteComponent(() => import("../pages/manufacturing/MaintenancePlans"), "MaintenancePlans") });
const taxReports = createRoute({ getParentRoute: () => root, path: "/accounting/tax", component: lazyRouteComponent(() => import("../pages/accounting/TaxReports"), "TaxReports") });
const periods = createRoute({ getParentRoute: () => root, path: "/accounting/periods", component: lazyRouteComponent(() => import("../pages/accounting/Periods"), "Periods") });
const financial = createRoute({ getParentRoute: () => root, path: "/accounting/reports", component: lazyRouteComponent(() => import("../pages/accounting/FinancialReports"), "FinancialReports") });
const receipt = createRoute({ getParentRoute: () => root, path: "/accounting/invoices/$id/receipt", component: lazyRouteComponent(() => import("../pages/accounting/WithholdingReceipt"), "WithholdingReceipt") });
const banking = createRoute({ getParentRoute: () => root, path: "/accounting/banking", component: lazyRouteComponent(() => import("../pages/accounting/Banking"), "Banking") });
const paymentProposal = createRoute({ getParentRoute: () => root, path: "/accounting/payment-proposal", component: lazyRouteComponent(() => import("../pages/accounting/PaymentProposal"), "PaymentProposal") });
const vatClosing = createRoute({ getParentRoute: () => root, path: "/accounting/vat-closing", component: lazyRouteComponent(() => import("../pages/accounting/VatClosing"), "VatClosing") });
const assetList = createRoute({ getParentRoute: () => root, path: "/assets", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "AssetList") });
const assetNew = createRoute({ getParentRoute: () => root, path: "/assets/new", validateSearch: lifecycleSearch, component: lazyRouteComponent(() => import("../pages/assets/Assets"), "AssetCreate") });
const assetCategories = createRoute({ getParentRoute: () => root, path: "/assets/categories", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "AssetCategories") });
const depreciation = createRoute({ getParentRoute: () => root, path: "/assets/depreciation", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "Depreciation") });
const assetLoans = createRoute({ getParentRoute: () => root, path: "/assets/loans", component: lazyRouteComponent(() => import("../pages/assets/AssetLoans"), "AssetLoans") });
const assetOne = createRoute({ getParentRoute: () => root, path: "/assets/$id", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "AssetDetail") });

// Fleet management: vehicles and their papers, drivers, fuel, services, trips, what is due and what it costs.
const withVehicle = (s: Record<string, unknown>): LifecycleSearch & { vehicle?: string } =>
  (typeof s.vehicle === "string" && s.vehicle ? { ...lifecycleSearch(s), vehicle: s.vehicle } : lifecycleSearch(s));
const vehicles = createRoute({ getParentRoute: () => root, path: "/fleet/vehicles", component: lazyRouteComponent(() => import("../pages/fleet/Vehicles"), "VehicleList") });
const vehicleNew = createRoute({ getParentRoute: () => root, path: "/fleet/vehicles/new", component: lazyRouteComponent(() => import("../pages/fleet/Vehicles"), "VehicleForm"),
  validateSearch: (s: Record<string, unknown>): { edit?: string } => (typeof s.edit === "string" && s.edit ? { edit: s.edit } : {}) });
const vehicleOne = createRoute({ getParentRoute: () => root, path: "/fleet/vehicles/$id", component: lazyRouteComponent(() => import("../pages/fleet/Vehicles"), "VehicleDetail") });
const drivers = createRoute({ getParentRoute: () => root, path: "/fleet/drivers", component: lazyRouteComponent(() => import("../pages/fleet/Drivers"), "DriverList") });
const fuel = createRoute({ getParentRoute: () => root, path: "/fleet/fuel", component: lazyRouteComponent(() => import("../pages/fleet/Fuel"), "FuelList") });
const fuelNew = createRoute({ getParentRoute: () => root, path: "/fleet/fuel/new", component: lazyRouteComponent(() => import("../pages/fleet/Fuel"), "FuelForm"), validateSearch: withVehicle });
const fuelOne = createRoute({ getParentRoute: () => root, path: "/fleet/fuel/$id", component: lazyRouteComponent(() => import("../pages/fleet/Fuel"), "FuelDetail") });
const vehicleServices = createRoute({ getParentRoute: () => root, path: "/fleet/services", component: lazyRouteComponent(() => import("../pages/fleet/Services"), "ServiceList") });
const vehicleServiceNew = createRoute({ getParentRoute: () => root, path: "/fleet/services/new", component: lazyRouteComponent(() => import("../pages/fleet/Services"), "ServiceForm"), validateSearch: withVehicle });
const vehicleServiceOne = createRoute({ getParentRoute: () => root, path: "/fleet/services/$id", component: lazyRouteComponent(() => import("../pages/fleet/Services"), "ServiceDetail") });
const trips = createRoute({ getParentRoute: () => root, path: "/fleet/trips", component: lazyRouteComponent(() => import("../pages/fleet/Trips"), "TripList") });
const tripNew = createRoute({ getParentRoute: () => root, path: "/fleet/trips/new", component: lazyRouteComponent(() => import("../pages/fleet/Trips"), "TripForm"), validateSearch: lifecycleSearch });
const tripOne = createRoute({ getParentRoute: () => root, path: "/fleet/trips/$id", component: lazyRouteComponent(() => import("../pages/fleet/Trips"), "TripDetail") });
const fleetDue = createRoute({ getParentRoute: () => root, path: "/fleet/due", component: lazyRouteComponent(() => import("../pages/fleet/FleetReports"), "FleetDue") });
const liveMap = createRoute({ getParentRoute: () => root, path: "/fleet/map", component: lazyRouteComponent(() => import("../pages/fleet/LiveMap"), "LiveMap") });
const gpsEvents = createRoute({ getParentRoute: () => root, path: "/fleet/gps-events", component: lazyRouteComponent(() => import("../pages/fleet/GpsReports"), "GpsEvents") });
const fuelGps = createRoute({ getParentRoute: () => root, path: "/fleet/fuel-check", component: lazyRouteComponent(() => import("../pages/fleet/GpsReports"), "FuelGpsCheck") });
const outsideUse = createRoute({ getParentRoute: () => root, path: "/fleet/outside-use", component: lazyRouteComponent(() => import("../pages/fleet/FleetControl"), "OutsideUse") });
const driverScores = createRoute({ getParentRoute: () => root, path: "/fleet/driver-scores", component: lazyRouteComponent(() => import("../pages/fleet/FleetControl"), "DriverScores") });
const fuelQuota = createRoute({ getParentRoute: () => root, path: "/fleet/fuel-quota", component: lazyRouteComponent(() => import("../pages/fleet/FleetControl"), "FuelQuota") });
const incidents = createRoute({ getParentRoute: () => root, path: "/fleet/incidents", component: lazyRouteComponent(() => import("../pages/fleet/Incidents"), "IncidentList") });
const withMember = (s: Record<string, unknown>): LifecycleSearch & { member?: string } =>
  (typeof s.member === "string" && s.member ? { ...lifecycleSearch(s), member: s.member } : lifecycleSearch(s));
const mfMembers = createRoute({ getParentRoute: () => root, path: "/savings-loans/members", component: lazyRouteComponent(() => import("../pages/savings-loans/Members"), "MemberList") });
const mfMember = createRoute({ getParentRoute: () => root, path: "/savings-loans/members/$id", component: lazyRouteComponent(() => import("../pages/savings-loans/Members"), "MemberDetail") });
const mfAccounts = createRoute({ getParentRoute: () => root, path: "/savings-loans/accounts", component: lazyRouteComponent(() => import("../pages/savings-loans/Savings"), "SavingsAccountList") });
const mfAccount = createRoute({ getParentRoute: () => root, path: "/savings-loans/accounts/$id", component: lazyRouteComponent(() => import("../pages/savings-loans/Savings"), "SavingsAccountDetail") });
const mfCounter = createRoute({ getParentRoute: () => root, path: "/savings-loans/transactions", component: lazyRouteComponent(() => import("../pages/savings-loans/Savings"), "SavingsTransactionList") });
const mfInterest = createRoute({ getParentRoute: () => root, path: "/savings-loans/interest", component: lazyRouteComponent(() => import("../pages/savings-loans/Savings"), "InterestRuns") });
const mfLoans = createRoute({ getParentRoute: () => root, path: "/savings-loans/loans", component: lazyRouteComponent(() => import("../pages/savings-loans/Loans"), "LoanList") });
const mfLoanNew = createRoute({ getParentRoute: () => root, path: "/savings-loans/loans/new", component: lazyRouteComponent(() => import("../pages/savings-loans/Loans"), "LoanForm"),
  validateSearch: withMember });
const mfLoan = createRoute({ getParentRoute: () => root, path: "/savings-loans/loans/$id", component: lazyRouteComponent(() => import("../pages/savings-loans/Loans"), "LoanDetail") });
const mfPortfolio = createRoute({ getParentRoute: () => root, path: "/savings-loans/portfolio", component: lazyRouteComponent(() => import("../pages/savings-loans/Book"), "Portfolio") });
const mfCollections = createRoute({ getParentRoute: () => root, path: "/savings-loans/collections", component: lazyRouteComponent(() => import("../pages/savings-loans/Collections"), "CollectionsWorklist") });
const mfCollection = createRoute({ getParentRoute: () => root, path: "/savings-loans/collection", component: lazyRouteComponent(() => import("../pages/savings-loans/Book"), "CollectionSheet") });
const mfProducts = createRoute({ getParentRoute: () => root, path: "/savings-loans/products", component: lazyRouteComponent(() => import("../pages/savings-loans/Book"), "Products") });
const mfSettings = createRoute({ getParentRoute: () => root, path: "/savings-loans/settings", component: lazyRouteComponent(() => import("../pages/savings-loans/Book"), "MicrofinanceSettings") });
const mfTakeOn = createRoute({ getParentRoute: () => root, path: "/savings-loans/take-on", component: lazyRouteComponent(() => import("../pages/savings-loans/Servicing"), "TakeOn") });
const mfShares = createRoute({ getParentRoute: () => root, path: "/savings-loans/shares", component: lazyRouteComponent(() => import("../pages/savings-loans/Servicing"), "Shares") });
const mfDividends = createRoute({ getParentRoute: () => root, path: "/savings-loans/dividends", component: lazyRouteComponent(() => import("../pages/savings-loans/Servicing"), "Dividends") });
const mfReminders = createRoute({ getParentRoute: () => root, path: "/savings-loans/reminders", component: lazyRouteComponent(() => import("../pages/savings-loans/Servicing"), "Reminders") });
const fleetCosts = createRoute({ getParentRoute: () => root, path: "/fleet/costs", component: lazyRouteComponent(() => import("../pages/fleet/FleetReports"), "FleetCosts") });
// The sugar estate: fields and crops, field job cards, weighbridge tickets, yields and costs.
const withField = (s: Record<string, unknown>): { field?: string } & LifecycleSearch => ({ field: typeof s.field === "string" ? s.field : undefined, ...lifecycleSearch(s) });
const caneFields = createRoute({ getParentRoute: () => root, path: "/sugar/fields", component: lazyRouteComponent(() => import("../pages/sugar/Fields"), "FieldList") });
const caneFieldNew = createRoute({ getParentRoute: () => root, path: "/sugar/fields/new", component: lazyRouteComponent(() => import("../pages/sugar/Fields"), "FieldForm"),
  validateSearch: (s: Record<string, unknown>): { edit?: string } => ({ edit: typeof s.edit === "string" ? s.edit : undefined }) });
const caneField = createRoute({ getParentRoute: () => root, path: "/sugar/fields/$id", component: lazyRouteComponent(() => import("../pages/sugar/Fields"), "FieldDetail") });
const fieldJobCards = createRoute({ getParentRoute: () => root, path: "/sugar/job-cards", component: lazyRouteComponent(() => import("../pages/sugar/JobCards"), "JobCardList") });
const fieldJobCardNew = createRoute({ getParentRoute: () => root, path: "/sugar/job-cards/new", component: lazyRouteComponent(() => import("../pages/sugar/JobCards"), "JobCardForm"), validateSearch: withField });
const fieldJobCard = createRoute({ getParentRoute: () => root, path: "/sugar/job-cards/$id", component: lazyRouteComponent(() => import("../pages/sugar/JobCards"), "JobCardDetail") });
const caneTickets = createRoute({ getParentRoute: () => root, path: "/sugar/tickets", component: lazyRouteComponent(() => import("../pages/sugar/Tickets"), "TicketList") });
const caneTicketNew = createRoute({ getParentRoute: () => root, path: "/sugar/tickets/new", component: lazyRouteComponent(() => import("../pages/sugar/Tickets"), "TicketForm"), validateSearch: withField });
const caneTicket = createRoute({ getParentRoute: () => root, path: "/sugar/tickets/$id", component: lazyRouteComponent(() => import("../pages/sugar/Tickets"), "TicketDetail") });
const caneYield = createRoute({ getParentRoute: () => root, path: "/sugar/yield", component: lazyRouteComponent(() => import("../pages/sugar/Reports"), "YieldReport") });
const caneSupply = createRoute({ getParentRoute: () => root, path: "/sugar/cane-supply", component: lazyRouteComponent(() => import("../pages/sugar/Reports"), "CaneSupply") });
const fieldCosts = createRoute({ getParentRoute: () => root, path: "/sugar/field-costs", component: lazyRouteComponent(() => import("../pages/sugar/Reports"), "FieldCosts") });
const growersPage = createRoute({ getParentRoute: () => root, path: "/sugar/growers", component: lazyRouteComponent(() => import("../pages/sugar/Growers"), "GrowerList") });
const growerNew = createRoute({ getParentRoute: () => root, path: "/sugar/growers/new", component: lazyRouteComponent(() => import("../pages/sugar/Growers"), "GrowerForm"),
  validateSearch: (s: Record<string, unknown>): { edit?: string } => ({ edit: typeof s.edit === "string" ? s.edit : undefined }) });
const growerOne = createRoute({ getParentRoute: () => root, path: "/sugar/growers/$id", component: lazyRouteComponent(() => import("../pages/sugar/Growers"), "GrowerDetail") });
const withGrower = (s: Record<string, unknown>): { grower?: string } & LifecycleSearch => ({ grower: typeof s.grower === "string" ? s.grower : undefined, ...lifecycleSearch(s) });
const growerAdvances = createRoute({ getParentRoute: () => root, path: "/sugar/advances", component: lazyRouteComponent(() => import("../pages/sugar/Payments"), "AdvanceList") });
const growerAdvanceNew = createRoute({ getParentRoute: () => root, path: "/sugar/advances/new", component: lazyRouteComponent(() => import("../pages/sugar/Payments"), "AdvanceForm"), validateSearch: withGrower });
const growerAdvance = createRoute({ getParentRoute: () => root, path: "/sugar/advances/$id", component: lazyRouteComponent(() => import("../pages/sugar/Payments"), "AdvanceDetail") });
const paymentRuns = createRoute({ getParentRoute: () => root, path: "/sugar/payment-runs", component: lazyRouteComponent(() => import("../pages/sugar/Payments"), "RunList") });
const paymentRunNew = createRoute({ getParentRoute: () => root, path: "/sugar/payment-runs/new", component: lazyRouteComponent(() => import("../pages/sugar/Payments"), "RunForm"), validateSearch: lifecycleSearch });
const paymentRun = createRoute({ getParentRoute: () => root, path: "/sugar/payment-runs/$id", component: lazyRouteComponent(() => import("../pages/sugar/Payments"), "RunDetail") });
const printPaymentRun = createRoute({ getParentRoute: () => root, path: "/print/payment-run/$id", component: lazyRouteComponent(() => import("../pages/sugar/Payments"), "PrintRun") });
const millReports = createRoute({ getParentRoute: () => root, path: "/sugar/mill-reports", component: lazyRouteComponent(() => import("../pages/sugar/Mill"), "MillReportList") });
const millReportNew = createRoute({ getParentRoute: () => root, path: "/sugar/mill-reports/new", component: lazyRouteComponent(() => import("../pages/sugar/Mill"), "MillReportForm"), validateSearch: lifecycleSearch });
const millReport = createRoute({ getParentRoute: () => root, path: "/sugar/mill-reports/$id", component: lazyRouteComponent(() => import("../pages/sugar/Mill"), "MillReportDetail") });
const seasonReport = createRoute({ getParentRoute: () => root, path: "/sugar/season", component: lazyRouteComponent(() => import("../pages/sugar/Mill"), "SeasonReport"),
  validateSearch: (s: Record<string, unknown>): { season?: string } => ({ season: typeof s.season === "string" ? s.season : undefined }) });
const withAllocation = (s: Record<string, unknown>): { allocation?: string; line?: string } & LifecycleSearch => ({
  allocation: typeof s.allocation === "string" ? s.allocation : undefined, line: typeof s.line === "string" ? s.line : undefined, ...lifecycleSearch(s) });
const allocations = createRoute({ getParentRoute: () => root, path: "/sugar/allocations", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "AllocationList") });
const allocationNew = createRoute({ getParentRoute: () => root, path: "/sugar/allocations/new", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "AllocationForm"), validateSearch: lifecycleSearch });
const allocationOne = createRoute({ getParentRoute: () => root, path: "/sugar/allocations/$id", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "AllocationDetail") });
const loadingOrders = createRoute({ getParentRoute: () => root, path: "/sugar/loading-orders", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "LoadingOrderList"),
  validateSearch: (s: Record<string, unknown>): { allocation?: string } => ({ allocation: typeof s.allocation === "string" ? s.allocation : undefined }) });
const loadingOrderNew = createRoute({ getParentRoute: () => root, path: "/sugar/loading-orders/new", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "LoadingOrderForm"), validateSearch: withAllocation });
const loadingOrderOne = createRoute({ getParentRoute: () => root, path: "/sugar/loading-orders/$id", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "LoadingOrderDetail") });
const gatePasses = createRoute({ getParentRoute: () => root, path: "/sugar/gate-passes", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "GatePassList") });
const gatePassNew = createRoute({ getParentRoute: () => root, path: "/sugar/gate-passes/new", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "GatePassForm"),
  validateSearch: (s: Record<string, unknown>): { order?: string } & LifecycleSearch => ({ order: typeof s.order === "string" ? s.order : undefined, ...lifecycleSearch(s) }) });
const gatePassOne = createRoute({ getParentRoute: () => root, path: "/sugar/gate-passes/$id", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "GatePassDetail") });
const printGatePass = createRoute({ getParentRoute: () => root, path: "/print/gate-pass/$id", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "PrintGatePass") });
const sugarSales = createRoute({ getParentRoute: () => root, path: "/sugar/sales", component: lazyRouteComponent(() => import("../pages/sugar/Sales"), "SugarSalesReport") });
const estateSetup = createRoute({ getParentRoute: () => root, path: "/sugar/setup", component: lazyRouteComponent(() => import("../pages/sugar/Setup"), "EstateSetup") });
// The estate step: procedures and crop plans, machine rates and down time, irrigation, field observations.
const str = (v: unknown) => (typeof v === "string" ? v : undefined);
const estatePlanning = createRoute({ getParentRoute: () => root, path: "/sugar/estate-planning", component: lazyRouteComponent(() => import("../pages/sugar/Estate"), "EstatePlanningSetup") });
const machineDowntime = createRoute({ getParentRoute: () => root, path: "/sugar/downtime", component: lazyRouteComponent(() => import("../pages/sugar/Downtime"), "DowntimeList") });
const machineDowntimeNew = createRoute({ getParentRoute: () => root, path: "/sugar/downtime/new", component: lazyRouteComponent(() => import("../pages/sugar/Downtime"), "DowntimeForm"),
  validateSearch: (s: Record<string, unknown>): { machine?: string } & LifecycleSearch => ({ machine: str(s.machine), ...lifecycleSearch(s) }) });
const machineDowntimeOne = createRoute({ getParentRoute: () => root, path: "/sugar/downtime/$id", component: lazyRouteComponent(() => import("../pages/sugar/Downtime"), "DowntimeDetail") });
const irrigationList = createRoute({ getParentRoute: () => root, path: "/sugar/irrigation", component: lazyRouteComponent(() => import("../pages/sugar/Irrigation"), "IrrigationList") });
const irrigationNew = createRoute({ getParentRoute: () => root, path: "/sugar/irrigation/new", component: lazyRouteComponent(() => import("../pages/sugar/Irrigation"), "IrrigationForm"), validateSearch: withField });
const irrigationOne = createRoute({ getParentRoute: () => root, path: "/sugar/irrigation/$id", component: lazyRouteComponent(() => import("../pages/sugar/Irrigation"), "IrrigationDetail") });
const irrigationReport = createRoute({ getParentRoute: () => root, path: "/sugar/irrigation-report", component: lazyRouteComponent(() => import("../pages/sugar/Irrigation"), "IrrigationReport") });
const dryList = createRoute({ getParentRoute: () => root, path: "/sugar/dry-list", component: lazyRouteComponent(() => import("../pages/sugar/Irrigation"), "DryList") });
const observations = createRoute({ getParentRoute: () => root, path: "/sugar/observations", component: lazyRouteComponent(() => import("../pages/sugar/Observations"), "ObservationList") });
const observationNew = createRoute({ getParentRoute: () => root, path: "/sugar/observations/new", component: lazyRouteComponent(() => import("../pages/sugar/Observations"), "ObservationForm"),
  validateSearch: (s: Record<string, unknown>): { edit?: string; field?: string; kind?: string } => ({ edit: str(s.edit), field: str(s.field), kind: str(s.kind) }) });
const observationOne = createRoute({ getParentRoute: () => root, path: "/sugar/observations/$id", component: lazyRouteComponent(() => import("../pages/sugar/Observations"), "ObservationDetail") });
const observationReport = createRoute({ getParentRoute: () => root, path: "/sugar/observation-report", component: lazyRouteComponent(() => import("../pages/sugar/Observations"), "ObservationReport") });
const plantation = createRoute({ getParentRoute: () => root, path: "/sugar/plantation", component: lazyRouteComponent(() => import("../pages/sugar/EstateReports"), "PlantationReport") });
const machinery = createRoute({ getParentRoute: () => root, path: "/sugar/machinery", component: lazyRouteComponent(() => import("../pages/sugar/EstateReports"), "MachineryReport") });
const outlets = createRoute({ getParentRoute: () => root, path: "/restaurant/outlets", component: lazyRouteComponent(() => import("../pages/restaurant/Outlets"), "Outlets") });
const tableCards = createRoute({ getParentRoute: () => root, path: "/restaurant/outlets/$id/cards", component: lazyRouteComponent(() => import("../pages/restaurant/TableCards"), "TableCards") });
const outletOne = createRoute({ getParentRoute: () => root, path: "/restaurant/outlets/$id", component: lazyRouteComponent(() => import("../pages/restaurant/Outlets"), "OutletDetail") });
const pos = createRoute({ getParentRoute: () => root, path: "/pos", validateSearch: posView, component: lazyRouteComponent(() => import("../pages/pos/Pos"), "Pos") });
const kds = createRoute({ getParentRoute: () => root, path: "/kds", component: lazyRouteComponent(() => import("../pages/kds/Kds"), "Kds") });
// Where these two were before; bookmarks on the restaurants' tablets go on working.
const restaurantOrders = createRoute({ getParentRoute: () => root, path: "/restaurant/orders", beforeLoad: () => { throw redirect({ to: "/pos" }); } });
const restaurantKitchen = createRoute({ getParentRoute: () => root, path: "/restaurant/kitchen", beforeLoad: () => { throw redirect({ to: "/kds" }); } });
const restaurantShifts = createRoute({ getParentRoute: () => root, path: "/restaurant/shifts", component: lazyRouteComponent(() => import("../pages/restaurant/Shifts"), "Shifts") });
const restaurantBills = createRoute({ getParentRoute: () => root, path: "/restaurant/bills", component: lazyRouteComponent(() => import("../pages/restaurant/Bills"), "Bills") });
const restaurantReports = createRoute({ getParentRoute: () => root, path: "/restaurant/reports", component: lazyRouteComponent(() => import("../pages/restaurant/Reports"), "Reports") });
const restaurantFoodCost = createRoute({ getParentRoute: () => root, path: "/restaurant/food-cost", component: lazyRouteComponent(() => import("../pages/restaurant/FoodCost"), "FoodCost") });
const restaurantMenus = createRoute({ getParentRoute: () => root, path: "/restaurant/menus", component: lazyRouteComponent(() => import("../pages/restaurant/Menus"), "Menus") });
const ageing = createRoute({ getParentRoute: () => root, path: "/accounting/ageing", component: lazyRouteComponent(() => import("../pages/accounting/Ageing"), "Ageing") });

export const router = createRouter({
  defaultErrorComponent: ScreenFailed,
  defaultNotFoundComponent: ScreenMissing,
  routeTree: root.addChildren([printDesigns, printDesign, departments, mySignature, stamps, letters, letterOne, overdueLetters, printRegister, myLetters, outgoing, outgoingNew, outgoingOne, outgoingEdit, myWriting, printLetter, outlets, outletOne, restaurantMenus, tableCards, restaurantReports, restaurantFoodCost, pos, kds, restaurantOrders, restaurantKitchen, restaurantBills, restaurantShifts, quotationOpen, margins, salesGuarantees, salesAnalysis, purchaseAnalysis, advancesPage, printCustomerAdvance, priceLists, quotations, printQuotation, rfqs, printRfq, records, myRecord, training, myTraining, printCommitment, branchOffices, timeClock, leavePlans, vacancies, myVacancies, printVacancy, jobChanges, printJobChange, printStockEntry, printPurchaseOrder, printSalesOrder, printMaterialRequest, printTransportOrder, printClaim, printAdvance, printSeparation, printDiscipline, printGuarantee, printAssetLoan, tenders, transportOrders, lettersOfCredit, inbox, salesOrders, salesOrderNew, salesOrder, purchaseOrders, purchaseOrderNew, purchaseOrder, agreements, agreementNew, agreement, items, item, warehouses, stockEntries, stockEntryNew, stockEntry, serials, serial, transit, supplyPlans, materialRequests, materialRequestNew, materialRequest, stockBalance, stockLedger, stockReorder, dashboard, companies, companyPage, costCenters, alerts, employees, employeePage, myPayslips, myPayslip, myLeave, users, userPage, roles, roleNew, rolePage, slips, slip, run, structures, structureNew, structure, additionalSalaries, additionalSalaryNew, additionalSalary, loans, distributions, salaryScale, loanNew, loan, calculator, leave, attendance, claims, advances, perDiemGrades, separations, discipline, guarantees, appraisals, myAppraisals, cashiers, cashier, pettyCash, accounts, journals, journalNew, journal, recurringList, recurringOne, budgetList, budgetOne, workstations, boms, bomNew, bom, workOrders, workOrderNew, workOrder, jobCards, jobCard, maintenanceList, maintenanceOne, maintenancePlans, downtime, backPayments, backPayment, overtimeList, overtimeNew, overtimeOne, pieceRates, pieceworkList, pieceworkNew, pieceworkOne, taxTables, namingSeries, holidays, journalVoucher, paymentVoucher, purchaseVoucher, cashVoucher, trialBalance, parties, party, partyStatement, invoices, invoiceNew, invoice, taxReports, periods, financial, ageing, paymentProposal, vatClosing, assetList, assetNew, assetCategories, depreciation, assetLoans, assetOne, receipt, banking, vehicles, vehicleNew, vehicleOne, drivers, fuel, fuelNew, fuelOne, vehicleServices, vehicleServiceNew, vehicleServiceOne, trips, tripNew, tripOne, fleetDue, fleetCosts, liveMap, gpsEvents, fuelGps, outsideUse, driverScores, fuelQuota, incidents, caneFields, caneFieldNew, caneField, fieldJobCards, fieldJobCardNew, fieldJobCard, caneTickets, caneTicketNew, caneTicket, caneYield, caneSupply, fieldCosts, growersPage, growerNew, growerOne, growerAdvances, growerAdvanceNew, growerAdvance, paymentRuns, paymentRunNew, paymentRun, printPaymentRun, millReports, millReportNew, millReport, seasonReport, allocations, allocationNew, allocationOne, loadingOrders, loadingOrderNew, loadingOrderOne, gatePasses, gatePassNew, gatePassOne, printGatePass, sugarSales, estateSetup, estatePlanning, machineDowntime, machineDowntimeNew, machineDowntimeOne, irrigationList, irrigationNew, irrigationOne, irrigationReport, dryList, observations, observationNew, observationOne, observationReport, plantation, machinery, mfMembers, mfMember, mfAccounts, mfAccount, mfCounter, mfInterest, mfLoans, mfLoanNew, mfLoan, mfPortfolio, mfCollections, mfCollection, mfProducts, mfSettings, mfTakeOn, mfShares, mfDividends, mfReminders]),
});

declare module "@tanstack/react-router" {
  interface Register {
    router: typeof router;
  }
}
