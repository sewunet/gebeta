import { createRootRoute, createRoute, createRouter, lazyRouteComponent } from "@tanstack/react-router";
import { validateKind } from "../pages/accounting/invoices/shared";
import { validateItem, validatePurpose, validateRequestType } from "../pages/stock/search";
import { Layout } from "./Layout";

const root = createRootRoute({ component: Layout });

const inbox = createRoute({ getParentRoute: () => root, path: "/inbox", component: lazyRouteComponent(() => import("../pages/Inbox"), "Inbox") });
const salesOrders = createRoute({ getParentRoute: () => root, path: "/selling/orders", component: lazyRouteComponent(() => import("../pages/selling/SalesOrders"), "SalesOrders") });
const salesOrderNew = createRoute({ getParentRoute: () => root, path: "/selling/orders/new", component: lazyRouteComponent(() => import("../pages/selling/SalesOrders"), "SalesOrderCreate"),
  validateSearch: (s: Record<string, unknown>): { copy?: string } => ({ copy: typeof s.copy === "string" ? s.copy : undefined }) });
const salesOrder = createRoute({ getParentRoute: () => root, path: "/selling/orders/$id", component: lazyRouteComponent(() => import("../pages/selling/SalesOrders"), "SalesOrderDetail") });
const purchaseOrders = createRoute({ getParentRoute: () => root, path: "/buying/orders", component: lazyRouteComponent(() => import("../pages/buying/PurchaseOrders"), "PurchaseOrders") });
const purchaseOrderNew = createRoute({ getParentRoute: () => root, path: "/buying/orders/new", component: lazyRouteComponent(() => import("../pages/buying/PurchaseOrders"), "PurchaseOrderCreate"),
  validateSearch: (s: Record<string, unknown>): { agreement?: string; reorder?: string; copy?: string; mr?: string } =>
    ({ agreement: typeof s.agreement === "string" ? s.agreement : undefined, reorder: typeof s.reorder === "string" ? s.reorder : undefined,
      copy: typeof s.copy === "string" ? s.copy : undefined, mr: typeof s.mr === "string" ? s.mr : undefined }) });
const purchaseOrder = createRoute({ getParentRoute: () => root, path: "/buying/orders/$id", component: lazyRouteComponent(() => import("../pages/buying/PurchaseOrders"), "PurchaseOrderDetail") });
const agreements = createRoute({ getParentRoute: () => root, path: "/buying/agreements", component: lazyRouteComponent(() => import("../pages/buying/Agreements"), "Agreements") });
const agreementNew = createRoute({ getParentRoute: () => root, path: "/buying/agreements/new", component: lazyRouteComponent(() => import("../pages/buying/Agreements"), "AgreementCreate") });
const agreement = createRoute({ getParentRoute: () => root, path: "/buying/agreements/$id", component: lazyRouteComponent(() => import("../pages/buying/Agreements"), "AgreementDetail") });
const items = createRoute({ getParentRoute: () => root, path: "/items", component: lazyRouteComponent(() => import("../pages/stock/Items"), "Items") });
const item = createRoute({ getParentRoute: () => root, path: "/items/$id", component: lazyRouteComponent(() => import("../pages/stock/Items"), "ItemDetail") });
const warehouses = createRoute({ getParentRoute: () => root, path: "/stock/warehouses", component: lazyRouteComponent(() => import("../pages/stock/Warehouses"), "Warehouses") });
const stockEntries = createRoute({ getParentRoute: () => root, path: "/stock/entries", component: lazyRouteComponent(() => import("../pages/stock/StockEntries"), "StockEntries") });
const stockEntryNew = createRoute({ getParentRoute: () => root, path: "/stock/entries/new", component: lazyRouteComponent(() => import("../pages/stock/StockEntries"), "StockEntryCreate"),
  validateSearch: validatePurpose });
const stockEntry = createRoute({ getParentRoute: () => root, path: "/stock/entries/$id", component: lazyRouteComponent(() => import("../pages/stock/StockEntries"), "StockEntryDetail") });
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
const alerts = createRoute({ getParentRoute: () => root, path: "/alerts", component: lazyRouteComponent(() => import("../pages/Alerts"), "Alerts") });
const costCenters = createRoute({ getParentRoute: () => root, path: "/cost-centers", component: lazyRouteComponent(() => import("../pages/CostCenters"), "CostCenters") });
const companyPage = createRoute({ getParentRoute: () => root, path: "/companies/$id", component: lazyRouteComponent(() => import("../pages/Companies"), "CompanyDetail") });
const users = createRoute({ getParentRoute: () => root, path: "/users", component: lazyRouteComponent(() => import("../pages/Users"), "Users") });
const userPage = createRoute({ getParentRoute: () => root, path: "/users/$id", component: lazyRouteComponent(() => import("../pages/Users"), "UserDetail") });
const roles = createRoute({ getParentRoute: () => root, path: "/roles", component: lazyRouteComponent(() => import("../pages/Roles"), "Roles") });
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
const additionalSalaryNew = createRoute({ getParentRoute: () => root, path: "/payroll/additional-salary/new", component: lazyRouteComponent(() => import("../pages/payroll/AdditionalSalaries"), "AdditionalSalaryCreate") });
const loans = createRoute({ getParentRoute: () => root, path: "/payroll/loans", component: lazyRouteComponent(() => import("../pages/payroll/Loans"), "Loans") });
const loanNew = createRoute({ getParentRoute: () => root, path: "/payroll/loans/new", component: lazyRouteComponent(() => import("../pages/payroll/Loans"), "LoanCreate") });
const loan = createRoute({ getParentRoute: () => root, path: "/payroll/loans/$id", component: lazyRouteComponent(() => import("../pages/payroll/Loans"), "LoanDetail") });
const additionalSalary = createRoute({ getParentRoute: () => root, path: "/payroll/additional-salary/$id", component: lazyRouteComponent(() => import("../pages/payroll/AdditionalSalaries"), "AdditionalSalaryDetail") });
const calculator = createRoute({ getParentRoute: () => root, path: "/payroll/calculator", component: lazyRouteComponent(() => import("../pages/payroll/Calculator"), "Calculator") });
const leave = createRoute({ getParentRoute: () => root, path: "/hr/leave", component: lazyRouteComponent(() => import("../pages/hr/Leave"), "Leave") });
const attendance = createRoute({ getParentRoute: () => root, path: "/hr/attendance", component: lazyRouteComponent(() => import("../pages/hr/Attendance"), "Attendance") });
const cashiers = createRoute({ getParentRoute: () => root, path: "/cash/cashiers", component: lazyRouteComponent(() => import("../pages/cash/Cashiers"), "Cashiers") });
const cashier = createRoute({ getParentRoute: () => root, path: "/cash/cashiers/$id", component: lazyRouteComponent(() => import("../pages/cash/CashierDetail"), "CashierDetail") });
const pettyCash = createRoute({ getParentRoute: () => root, path: "/cash/petty-cash", component: lazyRouteComponent(() => import("../pages/cash/PettyCash"), "PettyCash") });
const accounts = createRoute({ getParentRoute: () => root, path: "/accounting/accounts", component: lazyRouteComponent(() => import("../pages/accounting/Accounts"), "Accounts") });
const journals = createRoute({ getParentRoute: () => root, path: "/accounting/journals", component: lazyRouteComponent(() => import("../pages/accounting/journals/JournalList"), "JournalList") });
const journalNew = createRoute({ getParentRoute: () => root, path: "/accounting/journals/new", component: lazyRouteComponent(() => import("../pages/accounting/journals/JournalCreate"), "JournalCreate"),
  validateSearch: (s: Record<string, unknown>): { copy?: string } => ({ copy: typeof s.copy === "string" ? s.copy : undefined }) });
const journalVoucher = createRoute({ getParentRoute: () => root, path: "/accounting/journals/$id/voucher", component: lazyRouteComponent(() => import("../pages/vouchers/Vouchers"), "JournalVoucher") });
const paymentVoucher = createRoute({ getParentRoute: () => root, path: "/accounting/payments/$id/voucher", component: lazyRouteComponent(() => import("../pages/vouchers/Vouchers"), "PaymentVoucher") });
const cashVoucher = createRoute({ getParentRoute: () => root, path: "/cash/cashiers/$id/voucher/$number", component: lazyRouteComponent(() => import("../pages/vouchers/Vouchers"), "CashVoucher") });
const journal = createRoute({ getParentRoute: () => root, path: "/accounting/journals/$id", component: lazyRouteComponent(() => import("../pages/accounting/journals/JournalDetail"), "JournalDetail") });
const trialBalance = createRoute({ getParentRoute: () => root, path: "/accounting/trial-balance", component: lazyRouteComponent(() => import("../pages/accounting/TrialBalance"), "TrialBalance") });
const parties = createRoute({ getParentRoute: () => root, path: "/accounting/parties", component: lazyRouteComponent(() => import("../pages/accounting/Parties"), "Parties") });
const partyStatement = createRoute({ getParentRoute: () => root, path: "/accounting/parties/$id/statement", component: lazyRouteComponent(() => import("../pages/accounting/PartyStatement"), "PartyStatement") });
const party = createRoute({ getParentRoute: () => root, path: "/accounting/parties/$id", component: lazyRouteComponent(() => import("../pages/accounting/PartyDetail"), "PartyDetail") });
const invoices = createRoute({ getParentRoute: () => root, path: "/accounting/invoices", component: lazyRouteComponent(() => import("../pages/accounting/invoices/InvoiceList"), "InvoiceList"), validateSearch: validateKind });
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
const workOrderNew = createRoute({ getParentRoute: () => root, path: "/manufacturing/work-orders/new", component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "WorkOrderCreate") });
const workOrder = createRoute({ getParentRoute: () => root, path: "/manufacturing/work-orders/$id", component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "WorkOrderDetail") });
const jobCards = createRoute({ getParentRoute: () => root, path: "/manufacturing/job-cards", component: lazyRouteComponent(() => import("../pages/manufacturing/WorkOrders"), "JobCards") });
const maintenanceList = createRoute({ getParentRoute: () => root, path: "/manufacturing/maintenance", component: lazyRouteComponent(() => import("../pages/manufacturing/Maintenance"), "MaintenanceList") });
const maintenanceOne = createRoute({ getParentRoute: () => root, path: "/manufacturing/maintenance/$id", component: lazyRouteComponent(() => import("../pages/manufacturing/Maintenance"), "MaintenanceDetail") });
const backPayments = createRoute({ getParentRoute: () => root, path: "/payroll/back-payments", component: lazyRouteComponent(() => import("../pages/payroll/BackPayments"), "BackPaymentList") });
const backPayment = createRoute({ getParentRoute: () => root, path: "/payroll/back-payments/$id", component: lazyRouteComponent(() => import("../pages/payroll/BackPayments"), "BackPaymentDetail") });
const taxTables = createRoute({ getParentRoute: () => root, path: "/payroll/tax-tables", component: lazyRouteComponent(() => import("../pages/payroll/TaxTables"), "TaxTables") });
const namingSeries = createRoute({ getParentRoute: () => root, path: "/settings/naming-series", component: lazyRouteComponent(() => import("../pages/Settings"), "NamingSeries") });
const holidays = createRoute({ getParentRoute: () => root, path: "/settings/holidays", component: lazyRouteComponent(() => import("../pages/Settings"), "Holidays") });
const pieceRates = createRoute({ getParentRoute: () => root, path: "/payroll/piece-rates", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceRates") });
const pieceworkList = createRoute({ getParentRoute: () => root, path: "/payroll/piecework", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceworkList") });
const pieceworkNew = createRoute({ getParentRoute: () => root, path: "/payroll/piecework/new", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceworkCreate") });
const pieceworkOne = createRoute({ getParentRoute: () => root, path: "/payroll/piecework/$id", component: lazyRouteComponent(() => import("../pages/payroll/Piecework"), "PieceworkDetail") });
const overtimeList = createRoute({ getParentRoute: () => root, path: "/payroll/overtime", component: lazyRouteComponent(() => import("../pages/payroll/Overtime"), "OvertimeList") });
const overtimeNew = createRoute({ getParentRoute: () => root, path: "/payroll/overtime/new", component: lazyRouteComponent(() => import("../pages/payroll/Overtime"), "OvertimeCreate") });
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
const assetNew = createRoute({ getParentRoute: () => root, path: "/assets/new", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "AssetCreate") });
const assetCategories = createRoute({ getParentRoute: () => root, path: "/assets/categories", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "AssetCategories") });
const depreciation = createRoute({ getParentRoute: () => root, path: "/assets/depreciation", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "Depreciation") });
const assetOne = createRoute({ getParentRoute: () => root, path: "/assets/$id", component: lazyRouteComponent(() => import("../pages/assets/Assets"), "AssetDetail") });
const ageing = createRoute({ getParentRoute: () => root, path: "/accounting/ageing", component: lazyRouteComponent(() => import("../pages/accounting/Ageing"), "Ageing") });

export const router = createRouter({
  routeTree: root.addChildren([inbox, salesOrders, salesOrderNew, salesOrder, purchaseOrders, purchaseOrderNew, purchaseOrder, agreements, agreementNew, agreement, items, item, warehouses, stockEntries, stockEntryNew, stockEntry, materialRequests, materialRequestNew, materialRequest, stockBalance, stockLedger, stockReorder, dashboard, companies, companyPage, costCenters, alerts, employees, employeePage, myPayslips, myPayslip, myLeave, users, userPage, roles, rolePage, slips, slip, run, structures, structureNew, structure, additionalSalaries, additionalSalaryNew, additionalSalary, loans, loanNew, loan, calculator, leave, attendance, cashiers, cashier, pettyCash, accounts, journals, journalNew, journal, recurringList, recurringOne, budgetList, budgetOne, workstations, boms, bomNew, bom, workOrders, workOrderNew, workOrder, jobCards, jobCard, maintenanceList, maintenanceOne, maintenancePlans, downtime, backPayments, backPayment, overtimeList, overtimeNew, overtimeOne, pieceRates, pieceworkList, pieceworkNew, pieceworkOne, taxTables, namingSeries, holidays, journalVoucher, paymentVoucher, cashVoucher, trialBalance, parties, party, partyStatement, invoices, invoiceNew, invoice, taxReports, periods, financial, ageing, paymentProposal, vatClosing, assetList, assetNew, assetCategories, depreciation, assetOne, receipt, banking]),
});

declare module "@tanstack/react-router" {
  interface Register {
    router: typeof router;
  }
}
