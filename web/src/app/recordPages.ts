/**
 * Where each kind of record opens, by the kind names the API uses for related documents and for notification links. A kind without a page is shown
 * without a link. A page of a module that is not installed simply never gets a record of that kind.
 */
export const RECORD_PAGE: Record<string, string> = {
  Invoice: "/accounting/invoices/$id",
  Payment: "/accounting/payments/$id/voucher",
  JournalEntry: "/accounting/journals/$id",
  RecurringDocument: "/accounting/recurring/$id",
  Budget: "/accounting/budgets/$id",
  Asset: "/assets/$id",
  Vehicle: "/fleet/vehicles/$id",
  FuelEntry: "/fleet/fuel/$id",
  ServiceRecord: "/fleet/services/$id",
  Trip: "/fleet/trips/$id",
  CaneField: "/sugar/fields/$id",
  FieldJobCard: "/sugar/job-cards/$id",
  WeighbridgeTicket: "/sugar/tickets/$id",
  Grower: "/sugar/growers/$id",
  GrowerAdvance: "/sugar/advances/$id",
  CanePaymentRun: "/sugar/payment-runs/$id",
  DailyMillReport: "/sugar/mill-reports/$id",
  SugarAllocation: "/sugar/allocations/$id",
  LoadingOrder: "/sugar/loading-orders/$id",
  GatePass: "/sugar/gate-passes/$id",
  MachineDowntime: "/sugar/downtime/$id",
  IrrigationRecord: "/sugar/irrigation/$id",
  FieldObservation: "/sugar/observations/$id",
  Member: "/savings-loans/members/$id",
  SavingsAccount: "/savings-loans/accounts/$id",
  Loan: "/savings-loans/loans/$id",
  MaterialRequest: "/stock/material-requests/$id",
  Bom: "/manufacturing/boms/$id",
  WorkOrder: "/manufacturing/work-orders/$id",
  JobCard: "/manufacturing/job-cards/$id",
  MaintenanceRequest: "/manufacturing/maintenance/$id",
  SalaryBackPayment: "/payroll/back-payments/$id",
  OvertimeSheet: "/payroll/overtime/$id",
  PieceworkSheet: "/payroll/piecework/$id",
  SalarySlip: "/payroll/slips/$id",
  EmployeeLoan: "/payroll/loans/$id",
  AdditionalSalary: "/payroll/additional-salary/$id",
  PurchaseOrder: "/buying/orders/$id",
  BlanketAgreement: "/buying/agreements/$id",
  SalesOrder: "/selling/orders/$id",
  SalesQuotation: "/selling/quotations/$id",
  SalesGuarantee: "/selling/guarantees",
  StockEntry: "/stock/entries/$id",
  Item: "/items/$id",
  OutgoingLetter: "/letters/outgoing/$id",
  IncomingLetter: "/letters/incoming/$id",
};

/** The path of a record's page, or null when this kind has none. */
export function recordPath(kind: string | null | undefined, id: string | null | undefined): string | null {
  const page = kind ? RECORD_PAGE[kind] : undefined;
  return page && id ? page.replace("$id", encodeURIComponent(id)) : null;
}
