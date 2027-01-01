# ERPNext parity

Gebeta follows ERPNext in features and form layout. It doesn't follow the Frappe framework: custom
fields, the workflow builder and the report builder are framework features and are not listed here.
Ethiopian rules (VAT, withholding, birr, Ethiopian calendar, labour and commercial law) stay on top
where ERPNext differs (`docs/ethiopia.md`). Medical features, brand themes, project advances and
property sales agreements stay out.

Scope, decided 2027-01-01:
- the ERPNext features missing from Gebeta's existing modules;
- four new areas: Support, Quality (inspections), Subcontracting and retail point of sale.

ERPNext's CRM (leads, opportunities, campaigns) and Projects (projects, tasks, timesheets) are not
wanted.

Marks: ☑ Gebeta has it, ◐ partly (what is missing is named), ☐ missing. The marks come from a scan
of the code on 2027-01-01. Confirm each row against ERPNext when its module is worked on, and
update the mark when it is built.

## Forms: one layout in every module

Every record form takes ERPNext's layout, the same in all modules:

| ERPNext form part | Gebeta today |
|---|---|
| Title with a status indicator beside it (Draft, To Bill, Paid, Cancelled…) | ◐ status top right on the sheet |
| Buttons top right: the main action (Save, Submit), an "Actions" menu and a "Create" menu for follow-on documents | ◐ one action bar with "More" |
| Sections with headings, fields in one to three columns, collapsible sections | ◐ one sheet, two columns |
| Child tables: rows with add, delete, move and edit-in-row, plus a full row editor | ◐ line tables differ by module |
| Connections (the documents made from this one, with counts) | ☐ |
| Comments, activity and the version history at the foot of the form | ◐ side panel with notes, attachments and activity |
| Links open the linked record; a link field searches as you type | ◐ |

Rollout: build one shared form component, try it on the Sales Invoice for approval, then change
every module to it.

## Existing modules

### Accounting

| ERPNext | Mark |
|---|---|
| Journal Entry, Payment Entry, Sales and Purchase Invoice, credit and debit notes | ☑ |
| Chart of accounts, cost centres, budgets, period closing, bank reconciliation | ☑ |
| Tax withholding (Ethiopian rules) | ☑ |
| Auto Repeat (recurring documents) | ☑ |
| Payment Terms and the payment schedule on invoices and orders | ◐ payment terms are free text on quotations and RFQs; no schedule, no due amounts per instalment |
| Payment Request | ☐ |
| Dunning (reminders of overdue invoices, with a fee) | ☐ |
| Multi-currency invoices and Exchange Rate Revaluation | ◐ an exchange rate only on letters of credit |
| Accounting dimensions beyond cost centre | ☐ |
| Deferred revenue and expense | ☐ |
| Finance books | ☐ |
| Subscriptions | ☐ |
| Invoice discounting | ☐ |
| Process Statement of Accounts (statements sent by schedule) | ◐ party statement exists; not scheduled or e-mailed |
| Shareholders and share transfers | ☐ (Microfinance shares are member shares, not company shareholders) |

### Selling

| ERPNext | Mark |
|---|---|
| Quotation, Sales Order, price lists, credit limit | ☑ |
| Pricing Rule and Promotional Scheme | ◐ margin policy; no rule by quantity, customer group or period |
| Coupon Code, Loyalty Program | ☐ |
| Delivery Note (delivery as its own document, partial deliveries, returns) | ☐ deliveries go as stock entries |
| Sales Person, sales team and targets | ☐ |
| Sales Partner and commission | ☐ |
| Product Bundle | ☐ |
| Blanket Order (selling side) | ☐ buying side only |
| Installation Note | ☐ |

### Buying

| ERPNext | Mark |
|---|---|
| Request for Quotation, Supplier Quotation, Purchase Order, Blanket Order | ☑ |
| Purchase Receipt (receipt as its own document, against the order, with rejected quantity) | ◐ received through stock entries |
| Supplier Scorecard | ☐ |

### Stock

| ERPNext | Mark |
|---|---|
| Stock Entry, Stock Reconciliation, Material Request, reorder levels, landed cost, batches | ☑ |
| Serial numbers (serial and batch bundle) | ☑ each unit named on receipts and deliveries, warranty from the delivery, history per serial number; an item is in batches or by serial number, not both |
| Pick List | ☐ |
| Packing Slip | ☐ |
| Shipment and Delivery Trip | ◐ transport orders in Buying only |
| Putaway Rule | ☐ |
| Item variants and attributes | ☐ |
| Stock reservation and projected quantity (ordered, reserved, planned) | ☐ |
| Quality inspection on receipt and delivery | see Quality |

### Manufacturing

| ERPNext | Mark |
|---|---|
| BOM, Work Order, Job Card, Workstation, downtime | ☑ |
| Routing | ☐ operations live only on the BOM |
| Production Plan (from sales orders and material requests, with material needs) | ☐ |
| BOM Update Tool (replace a part in every BOM) | ☐ |
| Subcontracted work | see Subcontracting |

### Assets

| ERPNext | Mark |
|---|---|
| Asset, category, depreciation, movement | ☑ |
| Asset Maintenance and Asset Repair | ◐ maintenance requests in Manufacturing; not tied to the asset's cost |
| Asset Value Adjustment | ☐ |
| Asset Capitalization | ☐ |
| Depreciation by finance book | ☐ |

### HR and Payroll

| ERPNext (HRMS) | Mark |
|---|---|
| Attendance, check-ins, leave, appraisal, training, separation, advances, discipline | ☑ |
| Salary structure, slips, payroll run, additional salary, loans, income tax (Ethiopian scale) | ☑ |
| Shift Type and Shift Assignment | ◐ attendance policy; no shift roster |
| Recruitment: Job Requisition, Job Opening, Job Applicant, Interview, Job Offer | ◐ internal vacancies only |
| Employee Onboarding | ☐ |
| Expense Claim | ◐ per-diem claims; no general expense claim |
| Compensatory leave request | ☐ |
| Employee Grievance | ☐ |
| Staffing Plan | ☐ |
| Travel Request | ☐ |
| Gratuity | ◐ severance under Ethiopian labour law; check it covers gratuity |
| Retention bonus, employee incentive | ☐ |
| Tax exemption declarations | — not used in Ethiopian payroll |

### Core

| ERPNext | Mark |
|---|---|
| Naming series, print formats, notes, attachments, notifications, roles | ☑ |
| Assignment (assign a record to a user) and ToDo | ☐ |

## New areas

### Support

| ERPNext | Mark |
|---|---|
| Issue, issue type, priority; e-mail to issue | ☐ |
| Service Level Agreement (response and resolution times, working hours, holidays) | ☐ |
| Warranty Claim (against a serial number or an item) | ☐ needs serial numbers for the serial case |
| Maintenance Schedule and Maintenance Visit for customers | ☐ |

### Quality

| ERPNext | Mark |
|---|---|
| Quality Inspection (incoming, in process, outgoing), with inspection templates and parameters, and its link to receipts, deliveries and job cards | ☐ |

Quality goals, procedures, reviews, actions, feedback and meetings are in ERPNext's Quality
module but weren't asked for; left out until decided.

### Subcontracting

| ERPNext | Mark |
|---|---|
| Subcontracting BOM and service item | ☐ |
| Subcontracting Order (from a purchase order), raw materials sent to the supplier's warehouse | ☐ |
| Subcontracting Receipt: finished goods in, materials consumed, returns of leftover material | ☐ |

### Retail point of sale

| ERPNext | Mark |
|---|---|
| POS Profile (warehouse, price list, payment methods, users) | ☐ |
| POS Opening and Closing Entry (the cashier's shift) | ◐ restaurant shifts exist; reuse them |
| POS Invoice: a screen for barcode scanning and item search, with several payment methods, and the stock taken at once | ☐ |
| Consolidation of POS invoices into sales invoices at closing | ☐ |
| Returns at the till | ☐ |
| Working offline | ☐ |

## Suggested order

1. The shared ERPNext form and its pilot on the Sales Invoice; every other item then uses it.
2. Serial numbers, Delivery Note, Purchase Receipt and stock reservation, which Support, Quality,
   Subcontracting and POS build on.
3. Quality inspection, then Subcontracting.
4. Retail POS, on the restaurant's shifts and payments.
5. Support.
6. The remaining gaps, module by module.
