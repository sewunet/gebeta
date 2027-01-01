# Roadmap

ERPNext is replaced **module by module**, never in one big switch ([ADR 0005](adr/0005-incremental-replacement.md)).
Until a module moves, ERPNext stays the system of record for it.

Because every module runs on its own ([plugin-architecture.md](plugin-architecture.md)), each
phase ends with a module that can also be **released and sold on its own** (on Core), not only
used together with ERPNext. Each phase's "done" also requires the module's tests to pass alone,
with its partners, and with all modules.

What each module still lacks, and suggested next work, is collected in [open-work.md](open-work.md).

## Phase 0: foundation

- Repository, CI building Docker images, Docker Compose (PostgreSQL, RabbitMQ, Redis, Keycloak, Seq).
- SharedKernel: `Money`, `Quantity`, `DocumentBase`, results, outbox, handler interfaces.
- Plugin system: module manifest and loader, capability registry with fallbacks, integration
  events (outbox/inbox over RabbitMQ, dead-letter page), outbound journal list,
  React shell slots and `/api/modules`.
- Core (Platform): shared employee / party / item directory, companies, branches, departments, cost centres, users and roles, permissions,
  naming series, audit, attachments, workflow engine, branding.
- React shell: login, layout, `DataTable`, `DocumentForm`, `LinkField`, theming, i18n.
- ERPNext connector (read masters, post journals), see [erpnext-integration.md](erpnext-integration.md).

**Done when:** a sample document can be created, submitted, cancelled and amended with
permissions, audit and naming series, end to end in the React app.

## Phase 1: HR and Payroll (first live module)

- Employee master synced from ERPNext, then mastered in Gebeta.
- Salary components, structures, assignments, tax slabs, formula engine.
- Payroll entry and salary slips; payslip PDF; bank file.
- Salary back payment.
- Payroll journal posted **to ERPNext** through the connector (accounting stays in ERPNext).
- Employee self-service: payslips, leave balance. *(Built: "For me" — my payslips (printable), my leave and applying for it; a user is linked to their employee record and given the Employee role.)*

**Done when:** three payroll months run in parallel with ERPNext give the same net pay, tax and
pension for every employee to the cent, and the payroll journal matches.

## Phase 2: rest of HR

Attendance and devices, leave ledger, promotion/transfer/separation/clearance, training,
appraisal, per diem and expense requests, employee advances, employee guarantees (built, step 100).

## Phase 3: Cash Management

Cashiers, the cashier ledger, petty cash requests, automatic top-ups. Balances come from the
module's own cashier ledger from day one. Until Accounting moves, journals go to ERPNext through
the connector plugin; after Phase 4 the Accounting module takes over without changes to Cash
Management.

## Phase 4: Accounting

Chart of accounts, GL, payment ledger, journals, payments, invoices, tax, VAT closing (built, step 79), banking,
budgets, period closing, revaluation, financial reports.

**Cut-over per company** at a fiscal period boundary: opening balances migrated, previous
periods stay in ERPNext (read-only) or are migrated for history.

**Done when:** one company closes a month in Gebeta and the trial balance is signed off.

## Phase 5: Stock, Buying, Selling

Items, warehouses, stock ledger and valuation, reposting, material requests with approval (built, step 80) and annual supply plans per department (built, step 99), units of an item with their size, on orders, quotations, invoices and stock entries (built, step 135), batches with expiry dates, earliest expiry first and expired stock only written off, returned or moved (built, step 136), purchase orders and
receipts, landed costs (built, step 59), framework agreements with suppliers (built, step 61), notification inbox (built, step 62) and alerts from saved conditions (built, step 63), reorder levels with a "below reorder level" list and alert (built, step 64), customer credit limits on sales orders and invoices (built, step 65), copy document with one record per supplier tax invoice (built, step 66), recurring journals and invoices by Ethiopian month (built, step 67), three-way match of supplier invoices against order and goods received (built, step 68), budgets against actual by Ethiopian fiscal month (built, step 69), import LCs (built, step 93), tenders with supplier scoring (built, steps 94–95), sales orders and delivery, transport orders (built, step 97).

The document life cycle on every submittable document (step 137, in four parts): edit and delete drafts, cancel, and amend a cancelled one into a new number that shows what it replaces. Part 1, invoices and manual journals, is built; then Buying, Selling and Stock; HR and Payroll; Manufacturing, Assets and Cash. Expiry reports and batch tracing follow as step 138.

## Phase 6: Manufacturing, Assets, Projects

BOM and workstations with cost components (built, step 70), work orders and job cards with parallel workstations (built, step 71), production through Stock and the general ledger (built, step 72), maintenance requests (built, step 73);
assets: register, monthly depreciation by Ethiopian month and disposal with sub-assets (built, step 81), moves and loans to sister companies (built, step 85).
Project advances and property sales agreements are not rebuilt (decision, 2026-12-01).

## Fleet management (a module of its own)

Vehicles with their papers (annual inspection, third-party and comprehensive insurance, operating licences), drivers and their licences, fuel fills checked against the tank and the odometer with kilometres per litre, services and repairs with the next service, trips approved one vehicle at a time, what is due for renewal (with an alert), and cost per vehicle and per kilometre; fuel and repairs paid in cash posted to the general ledger, on account left to the supplier's invoice (built, step 139, `docs/modules/fleet.md`). GPS tracking through a Traccar server: trackers fitted to vehicles, a live map, kilometres from the tracker, and each trip's distance and route; fuel fills held against the distance the tracker counted; overspeed, tracker alarms and geofences listed with the trip and driver; and alerts for speeding, alarms and trackers gone quiet (built, step 140). Fuel fills with the time on the receipt, so fuel is held against GPS from fill to fill; use outside approved trips (nights, Sundays, holidays) with the company's working hours and an alert; a driver scorecard; accidents, traffic fines, thefts and damage with police reports, insurance claims and recovery from the driver; and a monthly fuel quota per vehicle by Ethiopian month (built, step 141).

## Sugar estate (a module of its own)

For a sugar estate and factory, designed from the ESIG agriculture app (`docs/modules/sugar.md`). Step 1, the cane estate and harvest: campaigns, farm sections, varieties, the field operations catalogue and machines; fields with their plant cane and ratoon crops; field job cards that cost machine hours, fuel, labour and materials (issued from Stock when installed) onto the crop; weighbridge tickets with stale burnt cane; and yield (TCH, TCHM, cost per tonne), daily cane supply and field cost reports (built). Step 2, outgrowers: growers and cooperatives on Core suppliers, plots owned by a grower, cane prices per campaign with a pol premium or deduction, cutting, haulage and job cards charged back, advances recovered oldest first with any shortfall carried forward, cane payment runs with the cooperative levy and withholding by the party's B2B/B2C setting, posted to the ledger and paid from the bank, and grower statements (built). Step 3, the crushing season and production: a season per campaign with its plan, the mill's products, daily mill reports with the cane received from the weighbridge, the yard carried from day to day, stoppages by cause and the laboratory figures, TCD, time efficiency, recovery and TC/TS, the sugar and by-products received into Stock at standard cost, and the season to date against the plan (built). Step 4, sugar sales: allocations to buyers by channel and region for a period, loading orders paid in full by CPO, transfer or cash before they are submitted, with VAT and the buyer's withholding, a paid sales invoice and on cancelling a credit note made in Accounting, and gate passes that let each truck out and issue the bags from Stock, with the sales by buyer, region and channel (built; closing a partly loaded order short and excise are still to come). The estate step: operation procedures that plan each crop's operations, dates and cost against its job cards, with the plantation card; machine rates per operation and implement, machine down time by mechanical, operational and non-operational cause, and the machinery report with utilization and availability; the canal register, irrigation rounds, the irrigation report with the canal network and the dry list; and field observations (yield samples made the crop's estimate, growth, weather, soil moisture, smut) with their report (built; machine and mechanical cultivation requests and the cane composition report are left out for now).

## Savings and loans (a module of its own)

The member savings and loan accounts of a SACCO or microfinance institution ([modules/savings-and-loans.md](modules/savings-and-loans.md)): members by branch; compulsory and voluntary savings with deposits and withdrawals at the counter, cancelled and amended under a new number; interest on the daily balance less 5% withholding tax; loan products (declining balance or flat, limits, service fee, savings and guarantors needed); loans applied for, approved, paid out with their schedule, repaid interest first with early payoff, cancelled and amended, and written off; arrears, the National Bank's loan classes, portfolio at risk by branch, the provision for loan losses and the collection sheet; every movement posted to the general ledger at the member's branch; the SACCO and MFI demo now runs on it (built, step 142). Weekly and fortnightly instalments, penalties on late instalments, rescheduling with the arrears capitalised, recoveries after write-off, fixed-term deposits paid out at maturity or early, members' shares and dividends by share-days less 10% withholding tax, taking on loans, savings and shares from an old system with their history (one by one or from a CSV file), and text-message reminders in Amharic or English before and after a due date (built, step 143).

## Restaurant (a module of its own)

The features of URY (a restaurant app for ERPNext), designed again for Ethiopian restaurants, cafés and bars; no URY code is used
([modules/restaurant.md](modules/restaurant.md)): outlets, tables, stations and menus with fasting dishes (built, step 122); cashier shifts and orders at tables, takeaway and delivery (built, step 123); kitchen tickets and screen (built, step 124), since then a full-screen till and kitchen display; bills and payment with Telebirr, CBE Birr, TIN, service charge and packaging (built, step 125);
shift close with the cash difference, posted to Accounting as paid sales invoices, and the credit limit (built, step 126);
recipes, ingredients taken from Stock when a bill is paid, waste and food cost (built, step 127); reports (built, step 128); ordering from a QR code (built, step 129).

## Documentation Office (መዝገብ ቤት)

Letters that arrive are registered, numbered and dispatched to a department's manager or a person; letters that leave are approved, signed,
numbered in sequence, stamped and dispatched. Attachments in a database of their own (built, step 130, [ADR 0010](adr/0010-files-database.md));
departments with managers and incoming letters (built, step 131, [modules/documents.md](modules/documents.md)); outgoing letters and memos with approval and numbering (built, step 132); signature, stamp, final PDF and QR check
(built, step 133); scanning from the browser with Gebeta Scan ([scanner.md](scanner.md), built, not yet tried with a physical scanner); search, overdue letters with reminders, registers to print and demo data (built, step 134).

## Phase 7: switch off ERPNext

Archive ERPNext read-only for history (or fully migrate history), then shut it down.

## Indicative timeline

For a team of about 4–6 developers plus a QA/business analyst. These are planning estimates,
not commitments.

| Phase | Duration |
|---|---|
| 0 Foundation | 3–4 months |
| 1 Payroll | 3–4 months |
| 2 HR | 3–4 months |
| 3 Cash Management | 1–2 months |
| 4 Accounting | 6–9 months |
| 5 Stock, Buying, Selling | 6–9 months |
| 6 Manufacturing, Assets, Projects | 4–6 months |
