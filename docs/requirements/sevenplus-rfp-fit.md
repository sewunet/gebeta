# SevenPlus RFP (20 Nov 2026): how Gebeta fits, line by line

Draft for the compliance matrix (proposal section 2). Checked against the code and module docs on 17 Dec 2026
(build step 120). Classes are the RFP's own: **Standard** (built), **Configured** (built; set up per customer),
**Customized** (needs a build step), **Not Available**. "Partial" notes say which part is a build step.

## Summary

- **Strong**: Ethiopian payroll (tax and pension tables as data, loans, advances, claims recovered in the run,
  comparison with last month), leave, time clock with ZKTeco import into overtime, training, stock ledger with
  moving average and FIFO, landed costs, reorder levels, stock held for sales orders, quotations, price lists, an
  audit trail, OIDC login, English and Amharic. Manufacturing (Phase 2) is already built; Import (LCs, landed
  costs, transport) mostly is.
- **Finance**: the RFP keeps the ledger outside. Gebeta has its own Accounting module, and without it every module
  sends its journals to an outbound journal list (Excel/CSV export, or the ERPNext connector). We can offer both:
  post to their ledger, or Gebeta Accounting as an option.
- **All three proof-of-concept scripts hit gaps today**: (1) tender pricing needs margin % and the
  low-margin block; (2) payroll needs sales commissions and the Draft → Sent for Approval → Approved → Posted
  run; (3) goods receipt needs the PO quantity variance approval. These come first.
- **Biggest Mandatory gaps**: sell-side tenders with bid bonds (our tenders today are for *buying*),
  commissions, contracts with milestone invoices, a general approval workflow engine, the sales pipeline, batches
  and serials, units of measure, bin locations, a no-code report builder, webhooks, and the AI features.

## HR (section 3)

| ID | Pri | Class | Notes |
|---|---|---|---|
| HR-01 | M | Standard | Employees in Core, personal records, jobs, salary scale with grades and steps (step 104). |
| HR-02 | M | Customized | Payroll runs per company and month (generate → submit). The four statuses with a separate approver are a build step. |
| HR-03 | M | Standard | Payroll register with every component and totals. Commission column comes with HR-04. |
| HR-04 | M | Customized | No commissions yet. Fits the existing pattern: Selling publishes an event, Payroll adds a submitted additional salary (as HR's per diem does in step 119). |
| HR-05 | M | Standard | Employee loans, advances recovered from salary, claims paid with salary (steps 87, 119). |
| HR-06 | M | Standard | Tax slabs and pension rates are dated data; the formula engine takes ERPNext syntax. |
| HR-07 | M | Standard / partial | Leave, attendance exceptions and absences reduce payment days; time clock extra hours fill an overtime sheet. Device logs are imported from file; pulling them over the network is Customized. |
| HR-08 | S | Partial | Comparison with last month flags changes over a threshold, new and missing employees, with reasons. Missing-attendance and tax/pension mismatch checks and an AI layer are Customized. |
| HR-09 | M | Customized | The run makes one payroll journal. A preview screen and "post only after approval" come with HR-02. |
| HR-10 | M | Configured | Bank transfer export (CSV) and income tax and pension reports. SevenPlus's bank format: a preset per bank. |
| HR-11 | M | Customized | No timesheets against a contract or tender. |
| HR-12 | S | Customized | No staffing of tenders or roster exchange with Sales. |
| HR-13 | S | Partial | Internal vacancies with scoring and ranking (step 106). External candidates, interview stages and offer letters are Customized. |
| HR-14 | C | Standard / partial | Training plans, trainings, results and certificate numbers. Certificate expiry dates and alerts are Customized (alert rules exist in Core). |
| HR-15 | S | Standard / verify | Self-service: payslips, leave, leave plans, my record, appraisals, vacancies, training. Check the screens on a phone. |
| HR-16 | M | Partial | Payslips in self-service, payroll permissions by role, salary fields restricted. Emailing payslips is Customized. |

## Sales (section 4)

| ID | Pri | Class | Notes |
|---|---|---|---|
| SA-01 | M | Standard | Customers (Core parties) and items, with permissions per role. |
| SA-02 | M | Standard / partial | Step 121: tender reference, closing date, product line, sales owner from the logged-in user. Currency waits on SA-04. |
| SA-03 | M | Standard | Step 121: unit cost from Stock valuation (read-only) and margin % per line and in total. |
| SA-04 | M | Customized | Price lists are in birr only; no central exchange rate table (rates are per document today). |
| SA-05 | M | Standard | Step 121: minimum margin per item group and a default; under it (or with an unknown cost) the bid is blocked until a manager other than the preparer approves. |
| SA-06 | M | Standard | Step 121: bid bonds and performance guarantees with expiry, extension, return and forfeit; expiry alert; a tender asking for a bond is submitted only with one. Posting the CPO to the ledger is Customized. |
| SA-07 | M | Standard / partial | Step 121: drafts, revisions, margin approval with history. Approval of every bid regardless of margin, and levels by amount, need the workflow engine (PL-03). |
| SA-08 | S | Not Available | No AI. |
| SA-09 | M | Standard / partial | Step 121: on hand, held and available per store shown live while pricing. Delivery status is a small step. |
| SA-10 | M | Customized | No contracts or milestone invoice schedules. |
| SA-11 | M | Standard | Submitted orders hold stock in their store; deliveries are stock issues against the order. |
| SA-12 | M | Customized | See HR-04. |
| SA-13 | S | Standard | HR per diem and expense claims with approval (steps 86, 119). |
| SA-14 | M | Partial | Sales analysis (quotations won/lost, value). Leads and a weighted pipeline by stage are Customized. |
| SA-15 | C | Not Available | No Marketing module. |
| SA-16 | S | Configured | Printed quotation (pro-forma), letters; templates set up with their letterhead. |

## Inventory (section 5)

| ID | Pri | Class | Notes |
|---|---|---|---|
| IN-01 | M | Partial | Warehouses (and transit warehouses). Bin locations inside a warehouse are Customized. |
| IN-02 | M | Partial | UoM conversion (step 135), batches and expiry (step 136) built. Serial numbers are designed, not built. |
| IN-03 | M | Standard | Receive goods from the PO: supplier, order, date, warehouse, their delivery note; who received it in the history. |
| IN-04 | M | Standard / partial | Quantities and rates fill from the order; put-away bin waits on IN-01. |
| IN-05 | M | Customized | Receiving more or less than ordered is allowed; the Stores Manager approval is new. |
| IN-06 | S | Not Available | No AI document reading. |
| IN-07 | M | Standard | Balances update in the same transaction; held and available per item and store. |
| IN-08 | M | Standard / partial | Issues, transfers, transfers through transit, material requests. Bin-to-bin waits on IN-01; issue to production is in Manufacturing. |
| IN-09 | M | Partial | Orders hold stock (step 117). Signed delivery notes back to Sales: attachments exist; a delivery status on the order is a small step. |
| IN-10 | M | Partial | Counts (reconciliation) with the difference booked. A count sheet with a variance report and approval before posting is Customized. |
| IN-11 | M | Standard / partial | Reorder level and quantity per item and store, the list, alert and a prefilled purchase request. Making requests automatically is a small step. |
| IN-12 | S | Standard | Landed costs by value, quantity, weight or volume; LC costs flow in (steps 59, 93). |
| IN-13 | M | Standard | Moving average or FIFO per item. |
| IN-14 | M | Partial | Balance, ledger, reorder list. Ageing and slow-moving reports are Customized. |
| IN-15 | S | Customized | No barcode or QR scanning. |

## Platform, integration, data (section 6)

| ID | Pri | Class | Notes |
|---|---|---|---|
| PL-01 | M | Standard | Keycloak: OIDC built in; SAML 2.0 through Keycloak's identity brokering (Configured). |
| PL-02 | M | Standard / partial | Permissions per module and action, field groups, record restrictions by company, branch, warehouse. "Preparer cannot approve" is enforced per document (e.g. purchase orders), not yet as one general rule. |
| PL-03 | M | Customized | Approvals are built per document (POs by threshold, requests, claims). A configurable engine with delegation and escalation is on the roadmap, not built. In-app inbox exists; email notification is new. |
| PL-04 | M | Standard | Change history per record (field, old, new, user, time); submitted documents and ledgers append-only. |
| PL-05 | M | Not Available | No AI. If built: Claude models, suggestions only, a named user confirms; disclose data handling. |
| PL-06 | M | Partial | Excel and CSV exports, PDF prints. No no-code report or dashboard builder. |
| PL-07 | M | Partial | REST API for every module. Versioned published docs (OpenAPI) and webhooks are Customized. |
| PL-08 | M | Verify | React web app; check phones and tablets screen by screen. |
| PL-09 | S | Standard / partial | English and Amharic; multi-currency in Accounting, not in Selling prices (SA-04). |
| DM-01 | M | Configured | Migration tool (from ERPNext today); a loader for their legacy files is per customer. |
| DM-02 | M | Partial | Validation and reconciliation per module (docs/data-migration.md). A dry-run report to sign is to be packaged. |

## Non-functional (section 7)

| ID | Answer |
|---|---|
| NF-01, NF-02 | Commitments for the hosting proposal; balances are updated in the transaction (well inside 5 s). |
| NF-03 | TLS; encryption at rest from PostgreSQL storage; MFA by Keycloak OTP (Configured). Annual pen test: to commit. |
| NF-04 | Hosted where they choose (Ethiopia-hosted or on-premises); no personal data leaves it. Personal data per Proclamation 1321/2024. |
| NF-05 | Daily PostgreSQL backups (docs/deployment.md); restore tests to schedule. |
| NF-06 | Docker: SaaS, private hosted or on-premises; price each. |
| NF-07 | Modules plug into Core; companies and warehouses are data. |
| NF-08 | Tax and pension tables are data, so a rate change is a data change. |
| NF-09 | PostgreSQL: full SQL dump, CSV exports. |
| NF-10 | Release notes; sandbox (test environment); configuration is data, not code. |

## Phase 2 (Appendix B)

- **Manufacturing**: built (BOM, work orders, job cards, shop-floor time to overtime). MRP and the shortage-to-reorder link to check.
- **Import & Export**: import LCs, landed costs, transport orders built. Shipment tracking with HS codes, customs declarations and export orders are new.
- **Marketing**: not built.

## Suggested build order before the demonstration

1. ~~**Sales tender bid** (SA-02, 03, 05, 06, 09)~~: done in step 121, except currency (with SA-04). *Demo script 1.*
2. **Commissions** (SA-12, HR-04): rules per salesperson and product line, earned on invoiced (or paid) sales, sent to Payroll as an earning. *Demo script 2.*
3. **Payroll run approval and posting** (HR-02, HR-09): Draft → Sent for Approval → Approved → Posted, a different person approves, journal preview, post locked until approved. *Demo script 2.*
4. **Receipt variance approval** (IN-05): a receipt differing from the PO waits for the Stores Manager. *Demo script 3.*
5. Then: contracts and milestone invoices (SA-10), the approval workflow engine (PL-03), batches/serials/UoM/bins (IN-01, 02), pipeline (SA-14), count approval (IN-10), report builder (PL-06), webhooks and OpenAPI (PL-07), AI assist (HR-08, SA-08, IN-06).

## Questions for SevenPlus

- Which external ledger (ERPNext, Peachtree, QuickBooks, other), and would they take Gebeta Accounting instead?
- Is commission earned on the order, the invoice or the payment, and is it taxable as salary (VERIFY with the income tax proclamation)?
- Which bank(s) for the payment file, and which format?
- Which biometric devices (we import ZKTeco logs today)?
- Is the AI a must for Phase 1, or can it follow? Is cloud AI acceptable for their data?
