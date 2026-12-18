/**
 * The menu and home page groups, in the order work flows: your own records, the Documentation Office, the restaurant, selling, buying and stock, the books (entries, cash, then
 * reports), people and payroll, and the settings an administrator uses.
 */
export const GROUPS = ["me", "documents", "restaurant", "selling", "buying", "stock", "manufacturing", "accounting", "cash", "reports", "hr", "payroll", "settings"] as const;
export type Group = (typeof GROUPS)[number];

/** Every screen as an "app": the navigation menu and the home page tiles are both built from this list, in this order within a group. */
export type AppEntry = {
  id: string;
  group: Group;
  path: string;
  title: string;      // i18n key
  subtitle?: string;  // i18n key
  permission: string;
  module?: string;    // shown only when this module is installed
  /** Shown only for a company with this setting (e.g. letters of credit only for importers). */
  companyNeeds?: "importer";
};

/** Whether the app applies to the company: an app tied to a company setting is hidden when the company does not have it. */
export const fitsCompany = (a: AppEntry, company: { isImporter?: boolean } | undefined) => a.companyNeeds !== "importer" || !!company?.isImporter;

export const APPS: AppEntry[] = [
  { id: "my-payslips", group: "me", path: "/me/payslips", title: "nav.myPayslips", subtitle: "tiles.myPayslips", permission: "payroll.self.read", module: "payroll" },
  { id: "my-appraisals", group: "me", path: "/me/appraisals", title: "nav.myAppraisals", subtitle: "tiles.myAppraisals", permission: "hr.self.read", module: "hr" },
  { id: "my-leave", group: "me", path: "/me/leave", title: "nav.myLeave", subtitle: "tiles.myLeave", permission: "hr.self.read", module: "hr" },
  { id: "my-vacancies", group: "me", path: "/me/vacancies", title: "nav.myVacancies", subtitle: "tiles.myVacancies", permission: "hr.self.read", module: "hr" },
  { id: "my-training", group: "me", path: "/me/training", title: "nav.myTraining", subtitle: "tiles.myTraining", permission: "hr.self.read", module: "hr" },
  { id: "my-record", group: "me", path: "/me/record", title: "nav.myRecord", subtitle: "tiles.myRecord", permission: "hr.self.read", module: "hr" },

  { id: "my-letters", group: "me", path: "/me/letters", title: "nav.myLetters", subtitle: "tiles.myLetters", permission: "documents.letters.work", module: "documents" },

  { id: "my-writing", group: "me", path: "/me/writing", title: "nav.myWriting", subtitle: "tiles.myWriting", permission: "documents.letters.work", module: "documents" },
  { id: "my-signature", group: "me", path: "/me/signature", title: "nav.mySignature", subtitle: "tiles.mySignature", permission: "documents.outgoing.sign", module: "documents" },
  { id: "incoming-letters", group: "documents", path: "/letters/incoming", title: "nav.incomingLetters", subtitle: "tiles.incomingLetters", permission: "documents.incoming.read", module: "documents" },
  { id: "overdue-letters", group: "documents", path: "/letters/overdue", title: "nav.overdueLetters", subtitle: "tiles.overdueLetters", permission: "documents.incoming.read", module: "documents" },
  { id: "outgoing-letters", group: "documents", path: "/letters/outgoing", title: "nav.outgoingLetters", subtitle: "tiles.outgoingLetters", permission: "documents.outgoing.read", module: "documents" },
  { id: "stamps", group: "documents", path: "/letters/stamps", title: "nav.stamps", subtitle: "tiles.stamps", permission: "documents.stamps.manage", module: "documents" },

  { id: "restaurant-orders", group: "restaurant", path: "/pos", title: "nav.restaurantOrders", subtitle: "tiles.restaurantOrders", permission: "restaurant.orders.read", module: "restaurant" },
  { id: "restaurant-kitchen", group: "restaurant", path: "/kds", title: "nav.kitchen", subtitle: "tiles.kitchen", permission: "restaurant.kitchen.work", module: "restaurant" },
  { id: "restaurant-bills", group: "restaurant", path: "/restaurant/bills", title: "nav.restaurantBills", subtitle: "tiles.restaurantBills", permission: "restaurant.bills.take", module: "restaurant" },
  { id: "restaurant-shifts", group: "restaurant", path: "/restaurant/shifts", title: "nav.restaurantShifts", subtitle: "tiles.restaurantShifts", permission: "restaurant.shifts.operate", module: "restaurant" },
  { id: "restaurant-reports", group: "restaurant", path: "/restaurant/reports", title: "nav.restaurantReports", subtitle: "tiles.restaurantReports", permission: "restaurant.reports.read", module: "restaurant" },
  { id: "restaurant-food-cost", group: "restaurant", path: "/restaurant/food-cost", title: "nav.foodCost", subtitle: "tiles.foodCost", permission: "restaurant.recipes.read", module: "restaurant" },
  { id: "outlets", group: "restaurant", path: "/restaurant/outlets", title: "nav.outlets", subtitle: "tiles.outlets", permission: "restaurant.setup.read", module: "restaurant" },
  { id: "menus", group: "restaurant", path: "/restaurant/menus", title: "nav.menus", subtitle: "tiles.menus", permission: "restaurant.setup.read", module: "restaurant" },

  { id: "quotations", group: "selling", path: "/selling/quotations", title: "nav.quotations", subtitle: "tiles.quotations", permission: "selling.quotations.read", module: "selling" },
  { id: "sales-orders", group: "selling", path: "/selling/orders", title: "nav.salesOrders", subtitle: "tiles.salesOrders", permission: "selling.orders.read", module: "selling" },
  { id: "price-lists", group: "selling", path: "/selling/price-lists", title: "nav.priceLists", subtitle: "tiles.priceLists", permission: "selling.prices.read", module: "selling" },
  { id: "margins", group: "selling", path: "/selling/margins", title: "nav.margins", subtitle: "tiles.margins", permission: "selling.quotations.read", module: "selling" },
  { id: "sales-guarantees", group: "selling", path: "/selling/guarantees", title: "nav.salesGuarantees", subtitle: "tiles.salesGuarantees", permission: "selling.guarantees.read", module: "selling" },
  { id: "sales-analysis", group: "selling", path: "/selling/analysis", title: "nav.salesAnalysis", subtitle: "tiles.salesAnalysis", permission: "selling.orders.read", module: "selling" },

  { id: "rfqs", group: "buying", path: "/buying/rfqs", title: "nav.rfqs", subtitle: "tiles.rfqs", permission: "buying.rfq.read", module: "buying" },
  { id: "tenders", group: "buying", path: "/buying/tenders", title: "nav.tenders", subtitle: "tiles.tenders", permission: "buying.tenders.read", module: "buying" },
  { id: "transport", group: "buying", path: "/buying/transport", title: "nav.transport", subtitle: "tiles.transport", permission: "buying.transport.read", module: "buying" },
  { id: "letters-of-credit", group: "buying", path: "/buying/letters-of-credit", title: "nav.lettersOfCredit", subtitle: "tiles.lettersOfCredit", permission: "buying.lc.read", module: "buying", companyNeeds: "importer" },
  { id: "purchase-orders", group: "buying", path: "/buying/orders", title: "nav.purchaseOrders", subtitle: "tiles.purchaseOrders", permission: "buying.orders.read", module: "buying" },
  { id: "purchase-analysis", group: "buying", path: "/buying/analysis", title: "nav.purchaseAnalysis", subtitle: "tiles.purchaseAnalysis", permission: "buying.orders.read", module: "buying" },
  { id: "agreements", group: "buying", path: "/buying/agreements", title: "nav.agreements", subtitle: "tiles.agreements", permission: "buying.agreements.read", module: "buying" },

  { id: "items", group: "stock", path: "/items", title: "nav.items", subtitle: "tiles.items", permission: "core.items.read" },
  { id: "supply-plans", group: "stock", path: "/stock/supply-plans", title: "nav.supplyPlans", subtitle: "tiles.supplyPlans", permission: "stock.requests.read", module: "stock" },
  { id: "material-requests", group: "stock", path: "/stock/material-requests", title: "nav.materialRequests", subtitle: "tiles.materialRequests", permission: "stock.requests.read", module: "stock" },
  { id: "stock-entries", group: "stock", path: "/stock/entries", title: "nav.stockEntries", subtitle: "tiles.stockEntries", permission: "stock.entries.read", module: "stock" },
  { id: "stock-transit", group: "stock", path: "/stock/transit", title: "nav.transit", subtitle: "tiles.transit", permission: "stock.entries.read", module: "stock" },
  { id: "stock-balance", group: "stock", path: "/stock/balance", title: "nav.stockBalance", subtitle: "tiles.stockBalance", permission: "stock.reports.read", module: "stock" },
  { id: "stock-ledger", group: "stock", path: "/stock/ledger", title: "nav.stockLedger", subtitle: "tiles.stockLedger", permission: "stock.reports.read", module: "stock" },
  { id: "stock-reorder", group: "stock", path: "/stock/reorder", title: "nav.stockReorder", subtitle: "tiles.stockReorder", permission: "stock.reports.read", module: "stock" },
  { id: "warehouses", group: "stock", path: "/stock/warehouses", title: "nav.warehouses", subtitle: "tiles.warehouses", permission: "stock.warehouses.read", module: "stock" },

  { id: "invoices", group: "accounting", path: "/accounting/invoices", title: "nav.invoices", subtitle: "tiles.invoices", permission: "accounting.invoices.read", module: "accounting" },
  { id: "customerAdvances", group: "accounting", path: "/accounting/advances", title: "nav.customerAdvances", subtitle: "tiles.customerAdvances", permission: "accounting.invoices.read", module: "accounting" },
  { id: "parties", group: "accounting", path: "/accounting/parties", title: "nav.parties", subtitle: "tiles.parties", permission: "core.parties.read", module: "accounting" },
  { id: "banking", group: "accounting", path: "/accounting/banking", title: "nav.banking", subtitle: "tiles.banking", permission: "accounting.banking.read", module: "accounting" },
  { id: "journals", group: "accounting", path: "/accounting/journals", title: "nav.journals", subtitle: "tiles.journals", permission: "accounting.journals.read", module: "accounting" },
  { id: "recurring", group: "accounting", path: "/accounting/recurring", title: "nav.recurring", subtitle: "tiles.recurring", permission: "accounting.recurring.read", module: "accounting" },
  { id: "accounts", group: "accounting", path: "/accounting/accounts", title: "nav.accounts", subtitle: "tiles.accounts", permission: "accounting.accounts.read", module: "accounting" },
  { id: "payment-proposal", group: "accounting", path: "/accounting/payment-proposal", title: "nav.paymentProposal", subtitle: "tiles.paymentProposal", permission: "accounting.payments.create", module: "accounting" },
  { id: "vat-closing", group: "accounting", path: "/accounting/vat-closing", title: "nav.vatClosing", subtitle: "tiles.vatClosing", permission: "accounting.reports.read", module: "accounting" },
  { id: "assets", group: "accounting", path: "/assets", title: "nav.assets", subtitle: "tiles.assets", permission: "assets.assets.read", module: "assets" },
  { id: "depreciation", group: "accounting", path: "/assets/depreciation", title: "nav.depreciation", subtitle: "tiles.depreciation", permission: "assets.assets.read", module: "assets" },
  { id: "asset-loans", group: "accounting", path: "/assets/loans", title: "nav.assetLoans", subtitle: "tiles.assetLoans", permission: "assets.assets.read", module: "assets" },
  { id: "asset-categories", group: "accounting", path: "/assets/categories", title: "nav.assetCategories", subtitle: "tiles.assetCategories", permission: "assets.assets.read", module: "assets" },
  { id: "periods", group: "accounting", path: "/accounting/periods", title: "nav.periods", subtitle: "tiles.periods", permission: "accounting.reports.read", module: "accounting" },

  { id: "cashiers", group: "cash", path: "/cash/cashiers", title: "nav.cashiers", subtitle: "tiles.cashiers", permission: "cash.cashiers.read", module: "cash" },
  { id: "petty-cash", group: "cash", path: "/cash/petty-cash", title: "nav.pettyCash", subtitle: "tiles.pettyCash", permission: "cash.cashiers.read", module: "cash" },

  { id: "reports", group: "reports", path: "/accounting/reports", title: "nav.financialReports", subtitle: "tiles.reports", permission: "accounting.reports.read", module: "accounting" },
  { id: "budgets", group: "reports", path: "/accounting/budgets", title: "nav.budgets", subtitle: "tiles.budgets", permission: "accounting.budgets.read", module: "accounting" },
  { id: "work-orders", group: "manufacturing", path: "/manufacturing/work-orders", title: "nav.workOrders", subtitle: "tiles.workOrders", permission: "manufacturing.work-orders.read", module: "manufacturing" },
  { id: "job-cards", group: "manufacturing", path: "/manufacturing/job-cards", title: "nav.jobCards", subtitle: "tiles.jobCards", permission: "manufacturing.job-cards.read", module: "manufacturing" },
  { id: "maintenance", group: "manufacturing", path: "/manufacturing/maintenance", title: "nav.maintenance", subtitle: "tiles.maintenance", permission: "manufacturing.maintenance.read", module: "manufacturing" },
  { id: "downtime", group: "manufacturing", path: "/manufacturing/downtime", title: "nav.downtime", subtitle: "tiles.downtime", permission: "manufacturing.maintenance.read", module: "manufacturing" },
  { id: "maintenance-plans", group: "manufacturing", path: "/manufacturing/maintenance-plans", title: "nav.maintenancePlans", subtitle: "tiles.maintenancePlans", permission: "manufacturing.maintenance.read", module: "manufacturing" },
  { id: "boms", group: "manufacturing", path: "/manufacturing/boms", title: "nav.boms", subtitle: "tiles.boms", permission: "manufacturing.boms.read", module: "manufacturing" },
  { id: "workstations", group: "manufacturing", path: "/manufacturing/workstations", title: "nav.workstations", subtitle: "tiles.workstations", permission: "manufacturing.workstations.read", module: "manufacturing" },
  { id: "trial-balance", group: "reports", path: "/accounting/trial-balance", title: "nav.trialBalance", subtitle: "tiles.trialBalance", permission: "accounting.reports.read", module: "accounting" },
  { id: "ageing", group: "reports", path: "/accounting/ageing", title: "nav.ageing", subtitle: "tiles.ageing", permission: "accounting.reports.read", module: "accounting" },
  { id: "tax", group: "reports", path: "/accounting/tax", title: "nav.taxReports", subtitle: "tiles.tax", permission: "accounting.reports.read", module: "accounting" },

  { id: "employees", group: "hr", path: "/employees", title: "nav.employees", subtitle: "tiles.employees", permission: "core.employees.read" },
  { id: "leave", group: "hr", path: "/hr/leave", title: "nav.leave", subtitle: "tiles.leave", permission: "hr.leave.read", module: "hr" },
  { id: "leave-plans", group: "hr", path: "/hr/leave-plans", title: "nav.leavePlans", subtitle: "tiles.leavePlans", permission: "hr.leave-plans.read", module: "hr" },
  { id: "claims", group: "hr", path: "/hr/claims", title: "nav.claims", subtitle: "tiles.claims", permission: "hr.claims.read", module: "hr" },
  { id: "advances", group: "hr", path: "/hr/advances", title: "nav.advances", subtitle: "tiles.advances", permission: "hr.claims.read", module: "hr" },
  { id: "branch-offices", group: "hr", path: "/hr/branch-offices", title: "nav.branchOffices", subtitle: "tiles.branchOffices", permission: "hr.jobs.read", module: "hr" },
  { id: "job-changes", group: "hr", path: "/hr/job-changes", title: "nav.jobChanges", subtitle: "tiles.jobChanges", permission: "hr.jobs.read", module: "hr" },
  { id: "vacancies", group: "hr", path: "/hr/vacancies", title: "nav.vacancies", subtitle: "tiles.vacancies", permission: "hr.vacancies.read", module: "hr" },
  { id: "separations", group: "hr", path: "/hr/separations", title: "nav.separations", subtitle: "tiles.separations", permission: "hr.separations.read", module: "hr" },
  { id: "discipline", group: "hr", path: "/hr/discipline", title: "nav.discipline", subtitle: "tiles.discipline", permission: "hr.discipline.read", module: "hr" },
  { id: "guarantees", group: "hr", path: "/hr/guarantees", title: "nav.guarantees", subtitle: "tiles.guarantees", permission: "hr.guarantees.read", module: "hr" },
  { id: "appraisals", group: "hr", path: "/hr/appraisals", title: "nav.appraisals", subtitle: "tiles.appraisals", permission: "hr.appraisals.read", module: "hr" },
  { id: "per-diem-grades", group: "hr", path: "/hr/per-diem-grades", title: "nav.perDiemGrades", subtitle: "tiles.perDiemGrades", permission: "hr.claims.read", module: "hr" },
  { id: "attendance", group: "hr", path: "/hr/attendance", title: "nav.attendance", subtitle: "tiles.attendance", permission: "hr.attendance.read", module: "hr" },
  { id: "time-clock", group: "hr", path: "/hr/time-clock", title: "nav.timeClock", subtitle: "tiles.timeClock", permission: "hr.attendance.read", module: "hr" },
  { id: "training", group: "hr", path: "/hr/training", title: "nav.training", subtitle: "tiles.training", permission: "hr.training.read", module: "hr" },
  { id: "records", group: "hr", path: "/hr/records", title: "nav.records", subtitle: "tiles.records", permission: "hr.records.read", module: "hr" },

  { id: "run", group: "payroll", path: "/payroll/run", title: "nav.payrollRun", subtitle: "tiles.run", permission: "payroll.runs.read", module: "payroll" },
  { id: "slips", group: "payroll", path: "/payroll/slips", title: "nav.salarySlips", subtitle: "tiles.slips", permission: "payroll.salary-slips.read", module: "payroll" },
  { id: "loans", group: "payroll", path: "/payroll/loans", title: "nav.loans", subtitle: "tiles.loans", permission: "payroll.loans.read", module: "payroll" },
  { id: "salary-scale", group: "payroll", path: "/payroll/salary-scale", title: "nav.salaryScale", subtitle: "tiles.salaryScale", permission: "payroll.structures.read", module: "payroll" },
  { id: "distributions", group: "payroll", path: "/payroll/distributions", title: "nav.distributions", subtitle: "tiles.distributions", permission: "payroll.distributions.read", module: "payroll" },
  { id: "additional-salary", group: "payroll", path: "/payroll/additional-salary", title: "nav.additionalSalary", subtitle: "tiles.additionalSalary", permission: "payroll.additional-salary.read", module: "payroll" },
  { id: "piecework", group: "payroll", path: "/payroll/piecework", title: "nav.piecework", subtitle: "tiles.piecework", permission: "payroll.piecework.read", module: "payroll" },
  { id: "piece-rates", group: "payroll", path: "/payroll/piece-rates", title: "nav.pieceRates", subtitle: "tiles.pieceRates", permission: "payroll.piecework.read", module: "payroll" },
  { id: "overtime", group: "payroll", path: "/payroll/overtime", title: "nav.overtime", subtitle: "tiles.overtime", permission: "payroll.overtime.read", module: "payroll" },
  { id: "back-payments", group: "payroll", path: "/payroll/back-payments", title: "nav.backPayments", subtitle: "tiles.backPayments", permission: "payroll.back-payments.read", module: "payroll" },
  { id: "structures", group: "payroll", path: "/payroll/structures", title: "nav.salaryStructures", subtitle: "tiles.structures", permission: "payroll.structures.read", module: "payroll" },
  { id: "tax-tables", group: "payroll", path: "/payroll/tax-tables", title: "nav.taxTables", subtitle: "tiles.taxTables", permission: "payroll.structures.read", module: "payroll" },
  { id: "calculator", group: "payroll", path: "/payroll/calculator", title: "nav.calculator", subtitle: "tiles.calculator", permission: "payroll.calculator.use", module: "payroll" },

  { id: "companies", group: "settings", path: "/companies", title: "nav.companies", subtitle: "tiles.companies", permission: "core.companies.read" },
  { id: "departments", group: "settings", path: "/departments", title: "nav.departments", subtitle: "tiles.departments", permission: "core.departments.read" },
  { id: "cost-centers", group: "settings", path: "/cost-centers", title: "nav.costCenters", subtitle: "tiles.costCenters", permission: "core.cost-centers.read" },
  { id: "naming-series", group: "settings", path: "/settings/naming-series", title: "nav.namingSeries", subtitle: "tiles.namingSeries", permission: "core.naming-series.read" },
  { id: "holidays", group: "settings", path: "/settings/holidays", title: "nav.holidays", subtitle: "tiles.holidays", permission: "core.holidays.read" },
  { id: "alerts", group: "settings", path: "/alerts", title: "nav.alerts", subtitle: "tiles.alerts", permission: "core.alerts.read" },
  { id: "users", group: "settings", path: "/users", title: "nav.users", subtitle: "tiles.users", permission: "core.users.read" },
  { id: "roles", group: "settings", path: "/roles", title: "nav.roles", subtitle: "tiles.roles", permission: "core.roles.read" },
];
