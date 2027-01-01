# Accounting module

> **Built so far** (`src/Modules/Accounting`): Ethiopian chart of accounts template (set up on the
> `CompanyCreated` event or by `POST /api/accounting/companies/{id}/chart`), manual journal entries
> (`JV-<FY>-#####`) with submit/cancel, append-only general ledger with reversal rows, trial balance, and the
> payroll journal: `SalarySlipSubmitted` from Payroll arrives over RabbitMQ and is posted (earnings → 6110,
> employer pension → 6120 and 2230, income tax → 2220, pension → 2230, other deductions → 2240, net → 2210);
> `SalarySlipCancelled` reverses it. Account mapping is fixed to the template codes for now; a mapping
> screen per company is planned.
>
> **Invoicing** (step 17): customers and suppliers are Core parties (`/api/core/parties`). Sales and purchase
> invoices (`SINV-` / `PINV-<FY>-#####`, `/api/accounting/invoices`) compute VAT 15% (sales: when the company
> is VAT-registered; purchases: when the supplier is; lines can be VAT-exempt) and withholding 3% on goods above
> ETB 20,000 and services above ETB 10,000, or 2% above ETB 10,000 and ETB 3,000 on an invoice dated before
> Proclamation 1395/2025 took effect (`Accounting:WithholdingFrom`) (purchases: when the company is a withholding agent, the default;
> sales: when the customer withholds). Submitting posts Dr 1200 (payable amount) + Dr 1260 (withheld) / Cr income
> + Cr 2300 for sales, and Dr expense + Dr 1250 / Cr 2100 + Cr 2400 for purchases; cancelling reverses it.
> Payments (`PAY-<FY>-#####`, `/api/accounting/payments`) settle one invoice up to its outstanding amount
> (bank 1120 by default); an invoice with payments cannot be cancelled. Reports: `/reports/vat` (output, input,
> net payable) and `/reports/withholding` (withheld from suppliers, withheld by customers). Rates and thresholds
> are configuration (`Accounting:*`). Not yet: refunds. (Customer advances: step 114 below.)
> Invoice lines may name a Core item (step 31); purchases of goods already received into stock use 2150 Stock
> Received But Not Billed, which Stock's goods-received entries credit, so the invoice clears it.
> A supplier's invoice number is recorded once per supplier (step 66): a second draft or submitted purchase invoice
> with the same number is refused, so its input VAT is not claimed twice.
>
> **Recurring journals and invoices** (step 67): templates repeated monthly, quarterly, half-yearly or yearly by
> Ethiopian (default) or Gregorian month, made as drafts from a due list. Details and limits:
> docs/requirements/competitive-features.md #9.
>
> **Budgets** (step 69): annual budgets per account and cost centre by Ethiopian fiscal month, approved and
> revised, with a budget against actual report. Details: docs/requirements/competitive-features.md #11.
>
> **Corrections and cut-over** (step 21): `POST /invoices/{id}/return` makes a credit note (`CN-`, sales) or debit
> note (`DN-`, purchases) for some or all of a submitted invoice's lines: VAT as on the original, withholding at
> the same rate when the original had any (no threshold), journal with sides swapped, and it reduces what is
> still owed, so it cannot exceed the outstanding amount. VAT and withholding reports count returns negative.
> `POST /payments/{id}/cancel` reverses a payment's journal and puts the amount back on the invoice.
> `POST /invoices/opening` brings in an invoice still open at cut-over for its outstanding amount (it may already
> be overdue); it posts nothing, since the total is in the opening balances journal, but can be paid as usual.
> `/reports/ageing?kind=Sales|Purchase&asOf=` buckets open amounts per customer or supplier (not due, 1–30,
> 31–60, 61–90, over 90 days past due), counting only payments and returns dated by then.
>
> **Withholding receipts and declarations** (step 22): a purchase invoice with withholding gets a numbered
> receipt (`WHT-<FY>-#####`) when submitted; `GET /invoices/{id}/withholding-receipt` returns it (agent and
> supplier TIN, supply type, base, rate, tax withheld) and the web app prints it. The invoice keeps the base
> (only goods or services above their thresholds) and rate used. `?format=csv` on `/reports/vat` and
> `/reports/withholding` downloads the monthly declaration files (UTF-8 with BOM, shared `CsvFile` helper with
> Payroll). Column sets are a best reading of the MoR forms: **verify** before filing.
>
> **Withholding by transaction type** (step 83): VAT is worked out line by line (VAT-able lines only), while
> withholding is on the invoice as a whole: the whole net total is withheld on once it is above the threshold,
> the services threshold when any line is a service, the goods threshold when all are goods. Withholding is taken
> only in B2B and B2G dealings: each party has a `transactionType` (B2B, B2G, B2C, G2C; when not given, B2B with
> a TIN and B2C without, and existing parties were set the same way). A B2C or G2C party is never withheld on,
> even when a sale is marked "customer withholds". Editing a party without a type keeps the one it has.
> A B2B or B2G supplier who gives no TIN is withheld on at 30% instead of 3% (`WithholdingNoTinRatePercent`), and
> a debit note against such a purchase takes the original invoice's rate. Sales are never at the no-TIN rate.
>
> **Turnover tax** (step 84): a company not registered for VAT sets `turnoverTax` on the company (`NotCharged`, the
> default; `Charged`; `ChargedServicesAtLowerRate` for contractors, grain mills, tractor and combine-harvester work).
> When charged, each sale carries TOT line by line like VAT (exempt lines carry none): goods 2%, services 10% or 2%
> (`Accounting:TotGoodsRatePercent`, `TotServicesRatePercent`, `TotLowerServicesRatePercent`). It is credited to
> 2310 Turnover Tax Payable (added to existing charts automatically), is never charged together with VAT or on a
> purchase, and is not part of the withholding base; a credit note takes the original's rates. The invoice keeps
> the rates used. `/reports/turnover-tax?companyId=&from=&to=` (and `&format=csv`) lists the month's sales with
> goods, services, rates and TOT for the declaration; the Tax reports page shows it for a company charging TOT.
>
> **Purchase vouchers** (step 82): a purchase from a supplier without a TIN who gives no invoice (no supplier
> invoice number; a farmer, a casual seller, a small trader) is backed by the company's own purchase voucher,
> signed by the seller. Such a purchase is submitted only once the seller is identified by ID card number or
> address (`seller` on create, or `PUT /invoices/{id}/seller` on a draft; the name defaults to the party, so a
> general party such as "Local sellers" can carry each seller's name). On submit it gets `PV-<FY>-#####`; the web
> app prints it bilingually with the seller's confirmation and signature box. Returns and opening invoices never
> need one; entering the supplier's invoice number removes the need.
>
> **Banking** (step 23): bank accounts (`/bank-accounts`), each tied to its own ledger account (an existing asset
> leaf, or a new one made under 1100 as 1121, 1122, …); payments can choose which bank they go through. The
> bank's CSV is read in the browser (column mapping, day-first dates, amounts like `(8,000.00)`) and imported as
> statement lines; the same line imported twice is skipped. Reconciliation (`/bank-accounts/{id}/reconciliation`)
> shows statement lines and the ledger rows of the bank's account side by side; a line is matched to one or more
> ledger rows that add up to it (one cheque, several invoices), by hand or by auto-match (same amount, within
> three days, one candidate on each side). A voucher reversed on the same account (a cancelled payment) drops out.
> Summary: book balance + statement lines not in the books − book rows not on the statement = statement balance,
> compared with the balance printed on the last statement line. Unmatching removes the match only; the ledger is
> never touched. Not yet: bank-specific import presets.
>
> **Unmatch log** (step 103, replaces `bank_reconciliation_reversal_log`): undoing a match needs a reason
> (`POST /bank-accounts/{id}/unmatch/{lineId}` with `{ reason }`) and is kept in the bank account's log
> (`GET /bank-accounts/{id}/unmatch-log`): the statement line (date, description, amount), the vouchers it was matched
> to, who matched it and when, and who undid it, when and why. A match is not undone when the statement line or any of
> its ledger rows falls on or before the lock date (the end of the latest closed month), as the old app refused before
> the frozen date: the reconciliation of a closed month stays as signed off; reopen the month to change it. Cancelling a
> journal booked from a statement line unmatches the line too, and logs it with the journal number as the reason.
>
> **Customer advances** (step 114): `/api/accounting/advances` (`ADV-<FY>-#####`; reading needs
> `accounting.invoices.read`, receiving, applying and cancelling `accounting.payments.create`). Money received from a
> customer before the invoice, optionally for a sales order (by number; the order page lists its advances and opens
> the receipt form). The amount is VAT-inclusive: for a VAT-registered company the VAT share (rate / (100 + rate),
> 15/115) is due when the money is received (VAT Proclamation 1341/2024, time of supply; VERIFY), so the receipt posts
> Dr bank or cash / Cr 2120 Customer Advances (net) / Cr 2300 VAT Payable (VAT). **Applying** it to a submitted sales
> invoice of the same customer (up to what is left of the advance and what is owed on the invoice) reduces the
> invoice's outstanding amount and posts Dr 2120 (net part) + Dr 2300 (its VAT share, the last part taking exactly
> what is left) / Cr 1200, so the sale's VAT is charged once, by the invoice. The VAT closing reads 2300, so the
> advance's VAT falls in the month received; the VAT report lists advances and their reversal as rows. An advance
> nothing has been set against can be cancelled (its receipt reversed). A receipt prints with the VAT shown
> (`/print/customer-advance/$id`). Not yet: refunding an advance, advances from customers who withhold tax, supplier
> advances (prepayments), and undoing an application.

> **Allocations and bank postings** (step 24): a payment can settle several invoices of one customer or supplier
> (`allocations: [{invoiceId, amount}]`, stored in `payment_allocation`); cancelling it puts each share back. The
> bank account is checked to be a cash or bank account. An unmatched statement line the books do not have yet
> (charges, interest) is booked with `POST /bank-accounts/{id}/lines/{lineId}/post` (default 6400 Bank Charges
> for money out, 4300 Interest Income for money in; both added to the chart template): a journal with source
> `Bank` on the line's date, matched to the line at once. Cancelling that journal unmatches the line; a line is
> booked from the statement only once (afterwards, post a journal by hand and match it).
>
> **Suggested supplier payments** (step 78): `GET /payment-proposal?companyId&dueBy` lists every submitted purchase
> invoice still owed (not a debit note) due on or before the date, grouped by supplier, most overdue first, with the
> amount still to pay after withholding (the withheld tax goes to the Ministry of Revenue). `POST
> /payment-proposal/pay` (`companyId, postingDate, bankAccountCode?, reference?, invoiceIds`, at most 500) pays the
> ticked invoices in full: one payment per supplier through the allocations above, all or none. Payments, single
> or by run, now load their invoices with `SELECT … FOR UPDATE` in id order, so two payments of one invoice at the
> same moment wait for each other and the second is refused ("already paid") instead of paying twice. Not yet: a
> bank transfer file per bank (waits for the bank formats, `docs/ethiopia.md` §5); paying part of an invoice in a
> run (use the invoice list's "Pay in one payment"); payment terms or discounts for early payment.
>
> **VAT closing** (step 79, the custom `vat_closing`): `GET /vat-closings/preview?companyId&date`, `POST /vat-closings`
> (`companyId, date`), `POST /vat-closings/{id}/pay` (`postingDate, bankAccountCode?, reference?`), `POST
> /vat-closings/{id}/cancel` (`reason`), `GET /vat-closings?companyId`. One per month (the Ethiopian month for companies
> on the Ethiopian fiscal year), in order, once the month has ended and has no draft invoices. Figures come from the
> ledger: output VAT is what was credited to 2300 in the month, input VAT what was debited to 1250 (so VAT paid at
> customs on imports and posted to 1250 counts), leaving out earlier VAT closings and payments; the credit brought
> forward is 1250's balance the day before the month. Payable = output − input − credit brought forward, due by the end
> of the next month; a negative result is the credit carried forward (refunds are not handled). The closing journal
> (source `VatClosing`, dated the month's last day) debits 2300 and credits 1250 by what is set off, so afterwards 2300
> holds what is owed and 1250 the credit. The invoice figures (the VAT report) are kept beside the ledger figures.
> **VAT lock:** after closing, no ledger row on 1250 or 2300 may be dated in or before the month (checked where ledger
> rows are saved, like the period lock), except the closing's own journals. Paying posts 2300 to the bank, dated after the
> month, with the MoR receipt as reference. Only the latest closing can be cancelled (later months start from its
> credit); cancelling reverses its journals, and the generic journal cancel refuses them. Permissions: preview and list
> `accounting.reports.read`, close and cancel `accounting.periods.close`, pay `accounting.payments.create`.
>
> **Month close and reports** (step 18): `POST /api/accounting/periods/close` closes the month containing a date:
> one of the 12 Ethiopian fiscal periods for companies on the Ethiopian fiscal year (Nehase takes Pagume), else the
> calendar month. Months close in order, only with no draft journals or invoices left in them, and the closing
> keeps the trial balance totals and the month's profit (the sign-off record). The end of the latest closed
> month is the **lock date**: `AccountingDbContext` refuses any ledger row dated on or before it, whatever
> wrote it (journals, invoices, payments, payroll and cash journals; a message from another module into a
> closed month is retried and dead-lettered). `POST /periods/reopen` reopens the latest closed month with a
> reason. Reports: `/reports/profit-and-loss`, `/reports/balance-sheet` (profit not yet closed to retained
> earnings shown in equity) and `/reports/general-ledger` (one account, opening and running balance).
>
> **Cut-over and year end** (step 19): `POST /opening-balances` posts the old system's trial balance as one
> balanced journal (source `Opening`), usually dated the day before the company starts in Gebeta.
> `POST /years/close` closes the fiscal year containing a date (Hamle–Sene, or January–December): one journal
> (source `YearEnd`) dated the year's last day brings every income and expense account to zero and puts the
> profit or loss in retained earnings (3200). The year's last month must still be open; close it afterwards.
> Cancelling the year-end journal reopens the year. Profit and loss leaves year-end journals out, so it still
> shows the year's result. Not yet: open invoices per customer and supplier at cut-over, comparative columns.

The core of the system. Every other money-moving module posts here.

## Scope

| Area | Contents |
|---|---|
| Masters | Chart of accounts (tree), account types, cost centres, accounting dimensions (branch, project, cashier), fiscal years, currencies |
| Ledger | General ledger, payment ledger (open receivable/payable per invoice) |
| Documents | Journal Entry, Payment Entry, Sales Invoice, Purchase Invoice, Debit/Credit Notes, Exchange Rate Revaluation, Period Closing Voucher |
| Tax | Tax templates (VAT 15%, withholding 3% (formerly 2%), TOT), inclusive/exclusive, per item or per document; VAT closing (current custom `vat_closing`) |
| Budget | Per account / cost centre / project, monthly distribution, stop or warn |
| Banking | Bank accounts, bank statement import, reconciliation, reversal log (current custom `bank_reconciliation_reversal_log`) |
| LC | Letters of credit linked to purchase orders, receipts, invoices, payments (current `lc_master` and related tables) |
| Reports | Trial balance, balance sheet, P&L, cash flow, general ledger, AR/AP ageing, VAT reports |

## The ledger

```
accounting.gl_entry   (append-only)
  id, company_id, posting_date, account_id, party_type, party_id,
  debit, credit,                         -- company currency
  debit_in_account_currency, credit_in_account_currency, account_currency,
  cost_center_id, branch_id, project_id, cashier_id,   -- dimensions
  voucher_type, voucher_id, voucher_no, voucher_line_id,
  is_reversal, reverses_entry_id, created_at, created_by
```

Rules:
1. Posting goes through one service: `ILedgerPostingService.Post(IReadOnlyList<GlLine>)`.
   It checks: debits = credits per voucher (company currency), accounts are leaf and active,
   the period is open, required dimensions are present, party is given for receivable/payable.
2. **Lines are not merged when they differ in any dimension.** (ERPNext merges lines with the same
   account and cost centre; `cash_management` had to work around that so a transfer between two
   cashiers on one cash account did not become one zero line.)
3. Cancel writes mirror rows with `is_reversal = true` dated on the original posting date (or the
   cancel date if the period is closed and the user chooses so).
4. Other modules never post to the GL directly. They publish `JournalRequested`; Accounting
   validates and posts it (see below). Rules that need an immediate answer stay in the other
   module, e.g. the cashier overdraw check runs on Cash Management's own cashier ledger.

## Correcting invoices and journals

- A **draft** sales or purchase invoice, or manual journal, is edited (it keeps its number) or
  deleted. Saving an edit checks it again as a new one: accounts, the supplier's invoice number
  (not a duplicate of itself), units and credit.
- A **submitted** invoice is cancelled while nothing is paid on it; a journal while it is manual.
- A **cancelled** one is amended: the corrected copy is a new draft with the next number, the same
  supplier invoice number and date, and shows "replaces SINV-…"; the cancelled one shows
  "replaced by …". Credit and debit notes and opening invoices are deleted and made again
  rather than edited; journals made by other documents are corrected on those documents.

## Journals from other modules

```
Payroll / Cash / Stock / Manufacturing / HR
   └─ JournalRequested { sourceModule, sourceDocument, company, postingDate, lines[ accountRef,
                         debit, credit, party, dimensions ], idempotencyKey }
Accounting
   ├─ maps accountRef → account (account mapping table per module, see below)
   ├─ validates (balanced, open period, leaf accounts, dimensions)
   ├─ posts a Journal Entry of type "Module Posting", linked to the source document
   └─ publishes JournalPosted { idempotencyKey, journalNo }  or  JournalRejected { reason }
```

- The same `idempotencyKey` never posts twice. A cancel in the source module sends a
  `JournalReversalRequested`, which posts the reversal.
- Rejected journals show in the source module with the reason (for example "period closed"),
  and can be resent after fixing.
- **Account mapping**: modules refer to accounts by a code (`accountRef`). When Accounting is
  installed, the mapping screen links each code to a real account, and the UI turns code fields
  into account pickers. Unmapped codes are rejected with a clear message.
- Month-end close is blocked while any journal for that period is Pending.

**Restaurant** does not send a journal but its closed shift (`RestaurantShiftClosed`): `RestaurantShiftClosedConsumer` makes submitted sales invoices with the tax as charged and the money
taken per account (`TillReceipts`, `PaidAtTill`), so only the part on credit is owed (`Owed`), and credit notes for money given back later. Ids come from Restaurant, so a message arriving
twice changes nothing. The cash difference is a journal with source Restaurant. See [restaurant.md](restaurant.md).

**Sugar** sends `SugarJournalRequested` / `SugarJournalCancelled`, posted and reversed with source Sugar, one journal
per source document:

- grower advances;
- cane payment runs;
- the payment of a run, under its own id.

A submitted sugar loading order sends `SugarSaleMade`: `SugarSaleMadeConsumer` makes a submitted sales invoice for the
buyer, paid in full like a till sale (`Invoice.CreateFromTill`): one line on the sales account Sugar names, output VAT,
the amount the buyer withheld on the withholding receivable (1260, `WithholdingAmount`), and the rest received to the
deposit account. Cancelling the order sends `SugarSaleCancelled`: `SugarSaleCancelledConsumer` makes a credit note for
the whole invoice with no refund, so the buyer is in credit until paid back. The invoice id is the order's and the
credit note id comes with the message, so a message arriving twice changes nothing.

Accounting also serves `ISugarLedger`: it checks the account codes Sugar is set up with, gives the withholding
rates from its settings (none when the company is not a withholding agent), the VAT rate (0 when the company is not
VAT-registered) and the numbers of the invoices it made for Sugar. See [sugar.md](sugar.md).

## Standalone and plugged in

**Alone** (on Core): full accounting. Invoices use Core parties and items; everything else works
as described above.

**When plugged in with:**

| Module | Adds |
|---|---|
| Payroll | Payroll journals arrive automatically; payroll cost by cost centre |
| HR | Employees as parties for advances, per diem and expense claims; budget checks on per diem |
| Cash Management | Cashier dimension on cash accounts; cash movements arrive as journals; daily cashier-vs-GL reconciliation |
| Stock | Perpetual inventory: stock value journals and reposting adjustments; stock accounts per warehouse |
| Manufacturing | WIP, operating cost absorption and variance journals |

Accounting also **provides** the capabilities `IJournalSink`, `IAccountDirectory` and `IBudgetCheck`
to the other modules.

## Payment ledger

`accounting.payment_ledger_entry` tracks each invoice's outstanding amount, so allocation,
partial payments, advances and ageing are fast and do not need to scan the GL.

## Multi-currency

- Each document has `currency` and `exchange_rate`; lines store both currencies.
- Payments at a different rate than the invoice post the difference to Exchange Gain/Loss.
- **Exchange Rate Revaluation** (month end): for open foreign-currency receivable, payable and bank
  balances, compute the new company-currency value and post the unrealised gain/loss; reverse on
  the first day of the next period.

## Period closing

- Accounting periods can be closed per company and per module (e.g. close stock but not payroll).
- Period Closing Voucher moves income and expense balances into retained earnings per fiscal year.
- Posting into a closed period is refused for everyone except a role "Accounts Manager (closed
  period)", and is logged.

## Budgets

- Checked at Material Request, Purchase Order and on GL posting.
- Actions per budget: Stop, Warn, Ignore. Monthly distribution optional.

## Tests that must exist before go-live

- Every document type: post, cancel, amend, and the GL nets to zero after cancel.
- Rounding: invoices with many lines and tax round to the cent and still balance.
- Revaluation and its reversal.
- Trial balance equals the sum of GL per account for random data (property-based test).
- Migration check: trial balance per company per month equals ERPNext's.
