# Open work

What is not built yet in each module, and what we suggest building next. Collected on 25 December 2026 from every
module document, the roadmap, [ethiopia.md](ethiopia.md), the requirement studies in [requirements/](requirements/)
and the code itself. Where a document and the code disagreed, the code was taken as the truth; those documents are
listed at the end to be corrected.

- **Not built** items are written in the module's own document as missing. They are repeated here so that one list
  shows everything.
- **Suggested** items appear in no document. They are proposals for an Ethiopian SACCO, factory, restaurant or
  public enterprise, to be weighed against the customer's needs before they go on the roadmap.

When something on this list is built, take it off here and describe it in the module's document, as for every step.

## Across all modules

These touch several modules at once, and many smaller items wait for them.

| Item | What waits for it | Notes |
|---|---|---|
| **Document life cycle, parts 2 to 4** (step 137) | Every submittable document outside Accounting, Fleet and Savings and loans | Part 1 (invoices and manual journals) is built, and Fleet and Savings and loans follow the rule. Still to do: Buying, Selling and Stock; HR and Payroll; Manufacturing, Assets and Cash. Each document needs editing and deleting a draft, cancelling, and amending a cancelled one into a new number that says what it replaces (as built for invoices: [modules/accounting.md, Correcting invoices and journals](modules/accounting.md#correcting-invoices-and-journals)). |
| **Approval workflow engine** | Approval by amount or by a chain of approvers on purchase orders, material requests and sales quotations; notifying approvers | Planned in Phase 0 and never built. Today a document has one approval step that holds a right. |
| **Foreign currency** | LC invoices and payments, quoting in foreign currency, price lists in foreign currency, month-end revaluation | Needs one exchange-rate table, ideally with the National Bank of Ethiopia's daily rates. Today an LC converts at its opening rate. |
| **Bank transfer files per bank** | Supplier payment runs, payroll bank list | Waits for the CBE, Awash, Dashen and Abyssinia formats. The payroll bank list exists as one generic file. |
| **Outgoing email** | Emailed statements, dunning letters, notifications outside the inbox | No mail is sent today. SMS exists only in Savings and loans. |
| **Background jobs** (`jobs` role) | Reposting large stock histories, payroll runs, revaluation | Listed as planned in [deployment.md](deployment.md). Everything runs inline or on hosted timers now ([architecture.md §8](architecture.md)). |
| **Delayed retries of messages** | All event consumers | Planned in [messaging.md](messaging.md): 10 s, 1 min, 10 min, 1 h before a message goes to the dead letters. |
| **MoR e-invoicing and fiscal printers** | Tax invoices, restaurant bills | Waits for the Ministry of Revenues' specifications. |
| **Excise tax** | Stock and Selling (sugar products, beverages) | Not in the code. |
| **More languages** | The whole web app | Afaan Oromo and Tigrinya after English and Amharic. |
| **Ethiopian time of day** | Display only (hour 1 = 7:00) | Not built. |
| **ERPNext data migration, the rest** | Cut-over | HR grades and steps, BOMs, work orders and assets ([data-migration.md](data-migration.md)). |
| **Phase 7: switch off ERPNext** | | Archive ERPNext read-only, or migrate the history, then shut it down. |
| **Several institutions** | One Gebeta serving many SACCOs or MFIs | An administration screen, limits per institution, backup and restore of one institution, and branches with access rules ([institutions.md](institutions.md)). |

## Accounting

Not built ([modules/accounting.md](modules/accounting.md)):

- Refunds to customers, of an invoice or of an advance. Advances from customers who withhold tax. Supplier advances.
- VAT refunds: a negative VAT closing is carried forward, never refunded.
- Paying part of an invoice in a payment run, payment terms, and discounts for early payment.
- Open invoices per customer and supplier taken on at cut-over. Today only the trial balance is taken on.
- Bank-specific statement import presets.
- The account-mapping screen, needed before a customer with its own chart goes live (account codes are a convention
  today).
- Three-way match: lines without an item (freight, charges) and tolerances on rates or quantities.
- Budgets: stopping or warning on orders and journals over budget.
- Copy document: the "copied from" link on the new document.

Suggested:

- A withholding-tax certificate for each supplier, printed from the 2% withheld, as the Ministry of Revenues asks.
- Cheque printing on the major Ethiopian banks' cheque layouts.

## Buying

Not built ([modules/buying.md](modules/buying.md)):

- Import LCs: settling the supplier's invoice from the margin, and one LC covering several orders.
- Tenders: awarding items to several suppliers, a printed bid evaluation report, and bid security.
- Transport: making the bill from the order in one step, the landed cost added to the receipt by itself, several trucks
  for one dispatch, and freight rates per transporter and route.
- Framework agreements: scheduled releases, price breaks by quantity, renewal or amendment, an expiry warning, and the
  same agreements on the selling side.
- Over-receipt tolerance and price lists.

## Selling

Not built ([modules/selling.md](modules/selling.md)):

- Discounts on the whole order, and price lists per customer group.
- Sales tenders: the bid bond's CPO posted to the ledger, the cost of out-of-stock items taken from the last purchase
  price, the cover letter and price schedule printed from templates, summaries of the tender notice, and a won tender
  turned into a contract with milestone invoices.
- Holding stock for a quotation, a date when a hold runs out, and sharing scarce stock among orders by priority.
- Delivery returns against an order, and point of sale outside the restaurant till.
- Credit secured by a bank guarantee or CPO ([requirements/competitive-features.md #7](requirements/competitive-features.md)).

## Stock

Not built ([modules/stock.md](modules/stock.md)):

- Material requests: one request per cost centre or work order, and requests raised by themselves from reorder levels.
- Supply plans: a quarterly split, stopping or flagging a request beyond the plan, a company-wide plan rolled up from
  the departments, and measuring orders and receipts against the plan rather than requests.
- Transfers: a dispatch received in parts over several days, and following up the claim for what was written off to 1290.
- Batches (step 138): the expiry report and alert, tracing a batch from supplier to customers, and batches on delivery
  papers. Serial numbers.
- Returns: a returned-goods column on the orders, the credit or debit note made in the same step, and refunds of paid
  invoices.
- Reposting as a background job with its own page, once an item's history reaches tens of thousands of rows.
- Purchase orders that are still open are not taken off the reorder list.

## Manufacturing

Not built ([modules/manufacturing.md](modules/manufacturing.md)):

- A work-in-progress warehouse. Stock in process is not counted.
- Reserving materials for an order, and issuing them with batch or serial numbers.
- Extra costs on a manufacture, such as freight into the factory.
- Cancelling a receipt from the work order. Today it is cancelled in Stock, after which the order no longer agrees.
- Maintenance plans that raise requests by themselves on a schedule.
- **Verify** with the factory's accountant: accounts 1350, 5200 and 5300, and valuing molasses at a fixed rate.

## Assets

Not built ([modules/assets.md](modules/assets.md)):

- The income tax depreciation report by pool. The tax class is kept on each asset, but no report uses it yet.
- Revaluation and impairment, capital work in progress, and part-month depreciation.
- Creating the asset from the purchase invoice line, and cancelling a disposal.
- Marking an asset pledged as collateral for a loan.

## HR

Not built ([modules/hr.md](modules/hr.md)):

- Expense claims made by the employee in self-service, an advance asked for on the claim, and several receipts on
  one claim.
- A printed clearance form, and the amount a separating employee owes taken into the settlement (shown, not deducted).
- Grievances, and a disciplinary measure printed as a letter.
- Appraisal cycles for many employees at once, goals (KPIs), and the result feeding promotion or a merit increase.
- Guarantees: the salary confirmation letter for the beneficiary, deducting from the guarantor's salary when the
  borrower defaults, and checking a guarantor is in place before someone starts as a cashier or storekeeper.
- Job changes: demotions, and promotion competitions with tests and ranking.
- Scanned certificates and IDs attached to the employee record.
- Training: reports of sponsored students' school results.
- Attendance: pulling logs from the device over the network, and night shifts or more than one working time.
- Leave plans: paying out lapsed days, and a reminder before days lapse.
- Vacancies: external candidates (recruitment), an applicant withdrawing, and the last appraisal used as a criterion.
- Old custom features not rebuilt yet ([custom-features-inventory.md](custom-features-inventory.md)): succession and
  talent planning, knowledge management, staff housing (`house`) and organisational issues.
- Documents keeps its own department list. HR still holds the employee's department as typed text, not linked to it.

## Payroll

Not built ([modules/payroll.md](modules/payroll.md)):

- A night-shift allowance, and shifts other than the company's single working time (a night shift read from the
  time clock counts as extra hours).
- Piece work: a guaranteed minimum per day or month, rates per item or grade of work, and rejected or reworked units
  taken off.
- Part of net pay in cash: a percentage instead of an amount, and paying the cash list through a cashier in Cash
  Management.
- Salary scale: promotion to a higher grade, and the step increase tied to the appraisal result.

## Cash Management

None of the module's own items is still open. Suggested:

- Paying the payroll cash list through a cashier (the Payroll item above).
- A cash count by note and coin at the end of a cashier's day, with the difference journalled.

## Fleet

Steps 139 to 141 are fully built ([modules/fleet.md](modules/fleet.md)). Suggested:

- Tyres and batteries per vehicle, with fitting dates and kilometres, so early wear shows.
- Spare parts for repairs taken from a Stock warehouse rather than bought for each job.
- Fuel-card statements imported and matched against the fills.

## Savings and loans

Steps 142 and 143 are fully built ([modules/savings-and-loans.md](modules/savings-and-loans.md)). Still open:

- The SMS reminders have not been tried with a real gateway. Without one, messages stay *not sent*.
- The new demo data (shares, weekly loans, fixed deposits, a rescheduled loan) appears in a SACCO or MFI database only
  when the demo is loaded again.

Suggested:

- Repayments and deposits by Telebirr or CBE Birr, matched to the member by the reference.
- When a loan is written off, collecting first from the guarantors' savings, with the guarantor's consent recorded.
- Group lending meetings: attendance, collection per group, and the group's joint guarantee.
- A member's passbook printed and updated at the counter.
- The returns the National Bank of Ethiopia asks of microfinance institutions, from the portfolio and loan classes
  already kept.

## Restaurant

Known limits ([modules/restaurant.md](modules/restaurant.md)) that could be lifted:

- Ramadan hours. Fasting days follow the Orthodox calendar only.
- Opening a closed shift again.
- Card and wallet fees and the bank's settlement, now booked by hand in Accounting.
- More than one store per outlet, for example a bar with its own store.
- One stock entry and journal for many bills, rather than one per bill.
- Two people editing the same floor plan or menu at once: today the last save wins.

## Documentation Office

- Gebeta Scan has not been tried with a physical scanner ([scanner.md](scanner.md)).
- Suggested: retention periods per kind of letter, with a list of files due for archiving or destruction.

## Documents that are out of date

Some statements no longer match the code. Correct them when the documents are next edited:

- [ethiopia.md](ethiopia.md) still marks as *planned* things that are built: pension at 7% and 11%, the leave rules
  (annual, maternity, paternity, sick leave), the monthly income tax and pension schedules, and English and Amharic
  in the web app.
- [requirements/sap-features.md](requirements/sap-features.md) says there are no cost centres, attachments or change
  history, and no alert rules. All four are built (alert rules in step 63, change history in step 55).
- [requirements/competitive-features.md](requirements/competitive-features.md) says the workflow engine is planned and
  material requests are not built. Material requests are built (step 80), and the workflow engine is still not built.
- [modules/accounting.md](modules/accounting.md) lists comparative columns as not yet built; they were built in step 50.
- [modules/stock.md](modules/stock.md) names step 137 for the expiry report and batch tracing. The roadmap gives that
  work step 138, and step 137 is the document life cycle.
