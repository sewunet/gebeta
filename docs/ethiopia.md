# Ethiopian business and law

Gebeta is built **for Ethiopian businesses first** ([ADR 0009](adr/0009-ethiopia-first.md)).
Ethiopian rules are the defaults, not add-ons; other countries can be added later through the same
configuration.

> **Legal values change.** Rates, thresholds and slabs below are the values known when this was
> written (November 2026). Every one of them is stored as **configuration with an effective date**,
> never hard-coded, and must be confirmed with the Ministry of Revenue (MoR), the Ministry of Labor
> and Skills, the Accounting and Auditing Board of Ethiopia (AABE) or a licensed Ethiopian
> accountant or lawyer before a release. Rows marked **verify** are ones we are not certain of.

## 1. Calendar, dates and fiscal year

| Topic | Rule in Gebeta | Status |
|---|---|---|
| Ethiopian calendar | 12 months × 30 days + Pagume (5 days, 6 when `year % 4 == 3`). Implemented in `Gebeta.SharedKernel.Ethiopia.EthiopianDate`, tested against known dates. | Built |
| Storage | All dates are stored Gregorian (`DateOnly`); the Ethiopian date is shown next to it or instead of it, per user setting. | Built |
| Fiscal year | Default **Hamle 1 – Sene 30** (≈ 8 July – 7 July), named after the Ethiopian year it ends in (FY 2018 = 8 Jul 2025 – 7 Jul 2026). Companies may choose the Gregorian year. `EthiopianFiscalYear`. | Built |
| Monthly periods | 12 periods Hamle … Sene; Pagume is added to Nehase. | Built |
| Time zone | `Africa/Addis_Ababa` (UTC+3, no daylight saving). | Built (company default) |
| Ethiopian time of day | Optional display of local time (hour 1 = 7:00). Display only. | Planned |
| Public holidays | Enkutatash, Meskel, Genna, Timket, Adwa Victory Day, Labour Day, Patriots' Victory Day, Downfall of the Derg (Ginbot 20), Siklet (Good Friday), Fasika, Eid al-Fitr, Eid al-Adha, Mawlid. Fixed ones computed from the Ethiopian calendar (`EthiopianHolidays`); Siklet and Fasika from Orthodox Easter; Islamic holidays and company holidays entered each year when announced (`/api/core/holidays`); leave and overtime count all of them (Core `IHolidayCalendar`, step 75). | Built |

## 2. Company and tax registration

| Topic | Rule | Status |
|---|---|---|
| TIN | 10 digits; required for every company, supplier and customer that receives a tax invoice; on payroll and withholding declarations. `TaxpayerIdentificationNumber`. | Built (format check) |
| Legal forms | Commercial Code (Proclamation 1243/2021): sole proprietorship, general / limited partnership, joint venture, PLC, one-person PLC, share company; plus public enterprise, cooperative, CSO, government body, foreign branch. | Built |
| VAT registration | Company is VAT-registered when it has a VAT registration number; otherwise turnover tax may apply. Registration threshold: annual taxable turnover above ETB 2,000,000 (VAT Proclamation 1341/2024). | Built (flag); threshold **verify** |
| Trade licence | Number and expiry stored; reminder before expiry. | Partly built |
| Currency | Ethiopian birr, `ETB`, 2 decimals (santim). Foreign currency with daily rates from the National Bank of Ethiopia (market-based since July 2024). | Built (default); NBE import planned |

## 3. Tax

| Tax | Rule in Gebeta | Status |
|---|---|---|
| **Employment income tax** | Monthly slab table with effective dates. Current table (matches the formula used in the existing system): 0–2,000: 0%; 2,001–4,000: 15% − 300; 4,001–7,000: 20% − 500; 7,001–10,000: 25% − 850; 10,001–14,000: 30% − 1,350; above 14,000: 35% − 2,050. The previous table (Proclamation 979/2016: exempt up to 600) is kept for back pay of earlier periods. | Planned (Payroll); **verify** proclamation number and effective date |
| Per diem and expense refunds | Per diem for travel on duty and refunds of expenses actually incurred for the employer (against receipts) are treated as not taxable employment income (Income Tax Proclamation 979/2016 and Regulation 410/2017). Whether a per diem above a ceiling (for example above the government scale, or a share of salary) becomes taxable: **verify**. | Built (step 119): claims paid with salary go on the slip as the non-taxable earnings Per Diem (PD) and Expense Refund (EXR); claims paid in cash are not on the slip |
| Back pay (arrears) tax | Tax allocated to the month the arrears belong to (new tax of the month − tax already withheld), as the current Salary Back Payment does. | Planned (Payroll) |
| **VAT** | 15% standard rate; zero-rated and exempt supplies per the VAT Proclamation; input/output VAT, VAT return per month, VAT closing. | Built: 15% on invoices, exempt lines, input/output VAT, monthly VAT report with credit and debit notes netted, CSV for the VAT return (columns **verify**), monthly VAT closing with the credit carried forward and payment to the MoR (step 79). Zero-rating and VAT refunds planned |
| Turnover tax (TOT) | For businesses not registered for VAT; rates per the TOT law. | Built (step 84): set per company (not charged / charged / charged with services at the lower rate); goods 2%, services 10%, contractors, grain mills, tractors and combine harvesters 2% (`Accounting:Tot*RatePercent`), line by line on sales, posted to 2310 Turnover Tax Payable, monthly declaration with CSV. Rates and declaration columns **verify**; TOT charged by suppliers is recorded inside the purchase amount |
| **Withholding tax** | Withheld on payments to suppliers above thresholds (goods / services), with a numbered withholding receipt to the supplier and a monthly declaration. Rate and thresholds as configuration. | Built: 3% on the invoice's whole net total (VAT excluded) once it is above ETB 20,000 for goods, or ETB 10,000 when any line is a service (Income Tax (Amendment) Proclamation 1395/2025). An invoice dated before the amendment took effect (`Accounting:WithholdingFrom`, 7 August 2025: **verify** against the gazette, some sources give 1 August) is withheld on under the earlier rules, 2% above ETB 10,000 and ETB 3,000 (`Accounting:EarlierWithholding*`). All of it is configuration (`Accounting:*`), both directions, only in B2B and B2G dealings (each party carries a transaction type B2B / B2G / B2C / G2C; by default B2B with a TIN, B2C without), withholding report; numbered receipts (`WHT-<FY>-#####`) to suppliers, printable; monthly declaration as CSV. Rate, thresholds and declaration columns **verify** |
| **Purchase voucher** | A purchase from a seller without a TIN who issues no receipt (farmers, casual sellers) is evidenced by the buyer's own voucher naming the seller (ID or address) and signed by them, so the expense is supported in an audit. | Built (step 82): required seller ID or address before submit, numbered `PV-<FY>-#####`, printable in Amharic and English. A B2B or B2G supplier without a TIN is withheld on at 30% (`Accounting:WithholdingNoTinRatePercent`, Proclamation 979/2016 Art. 92(4)): **verify** |
| **Depreciation** (income tax) | Income Tax Proclamation 979/2016 and regulation: buildings and structures 5% and intangibles 10% straight line; computers, information systems and software 25%, other business assets 20%, on the pooled written-down value. Book depreciation (IFRS) is separate. | Built: book depreciation by month (step 81), tax class per asset category. Tax depreciation report planned; rates **verify** |
| Restaurant bills | A VAT-registered restaurant adds 15% VAT; one on turnover tax adds TOT as a service (10%, `Restaurant:TotRatePercent`). The service charge (a rate per outlet) is part of what is taxed. Menu prices either include service charge and tax or have them added, as the outlet chooses. TOT rate on meals and tax on the service charge: **verify** | Built (step 122): prices on the menu; bills planned (step 125) |
| Excise tax | Per item excise rate where applicable (e.g. sugar products, beverages). | Planned (Stock/Selling) |
| Document numbers | Naming series per company and document type (`PCR-.ABBR.-.FY.-.#####`), with Ethiopian year (`EYYYY`) and fiscal year (`FY`) tokens; numbers are gap-free and never repeat (taken in the saving transaction). | Built |
| Tax invoices | Required fields: seller and buyer TIN, VAT number, invoice number in sequence, date, VAT shown separately. Machine numbering per MoR rules; integration with the MoR **e-invoicing** system and sales register machines (fiscal printers) through a capability. | Planned |
| Records retention | Accounting and tax records kept for at least **10 years** (Tax Administration Proclamation 983/2016); ledgers are append-only and never deleted. | Design; period **verify** |

## 4. Payroll and labour law

| Topic | Rule in Gebeta | Status |
|---|---|---|
| Pension (private) | Employee **7%**, employer **11%** of basic salary (Private Organization Employees' Pension Proclamation 1268/2022). | Planned (Payroll) |
| Pension (public servants) | Employee 7%, employer 11% (Proclamation 1267/2022); different rates for military and police. | Planned; military/police **verify** |
| Working hours | 8 hours a day, 48 a week (Labour Proclamation 1156/2019). | Planned (HR) |
| Overtime | ×1.5 normal day work (6:00–22:00), ×1.75 night (22:00–6:00), ×2 weekly rest day, ×2.5 public holiday (Proclamation 1156/2019 Art. 68). Normal hours 8 a day (Art. 61). Limits flagged at 4 h a day and 12 h a week (Art. 67: **verify**). Hourly rate = monthly base ÷ 208 (`Payroll:OvertimeHoursPerMonth`; **verify** the divisor the company uses). | Built (step 74, Payroll overtime sheets) |
| Piece-rate wages | Wages fixed by output (Proclamation 1156/2019): birr per unit of an operation, from job-card units, paid as a taxable earning; whether it counts for pension: **verify**. | Built (step 76, Payroll piece work) |
| Annual leave | 16 working days for the first year of service, plus 1 day for every additional 2 years. Leave ledger with accrual and expiry rules. | Planned (HR) |
| Maternity leave | 30 days before and 90 days after confinement, paid (120 days). | Planned (HR); **verify** |
| Paternity leave | 3 working days, paid. | Planned (HR) |
| Sick leave | Up to 6 months in 12: first month full pay, next two months 50%, last three months unpaid (on medical certificate). | Planned (HR) |
| Probation | Up to 60 working days. | Planned (HR) |
| Severance pay | 30 days' wages for the first year of service plus 1/3 of that for each additional year, capped at 12 months' wages. | Built (step 89, HR separations): in proportion under a year, 30 more days for redundancy and leaving because of the employer, payable by reason (resignation after 5 years), unused annual leave paid out; on the final salary slip through payroll (step 90), severance taxed or not as chosen. Reasons, the additional days and the tax on severance **verify** |
| Employee guarantee (ዋስትና) | Employers ask a guarantor for staff who handle cash or goods, often with a house or vehicle as collateral; a guarantor must be of full age (18) under the Civil Code. Employees in turn stand as guarantors for loans, the employer confirming their salary. | Built (step 100, HR): both kinds, guarantor at least 18, collateral and witnesses, at most two guarantees an employee gives at once, released before or on leaving. Suretyship articles of the Civil Code **verify** |
| Payment days | Monthly salary on 30 days per month, as is usual in Ethiopia; configurable per company. | Planned (Payroll) |
| Deductions | Cost-sharing repayment (higher education graduates), court orders, credit associations (Idir/Equb), loans; each with a rule and ceiling. | Planned (Payroll) |
| Declarations | Monthly employment income tax declaration and pension contribution schedule in the formats required by MoR and the pension agency (Excel/CSV, later online). | Planned (Payroll) |

## 5. Accounting and reporting

| Topic | Rule | Status |
|---|---|---|
| Framework | IFRS for public interest entities, IFRS for SMEs for others (Financial Reporting Proclamation 847/2014, AABE). Chart of accounts templates for both. | Planned (Accounting) |
| Public enterprises | Templates for public enterprise reporting (e.g. sugar factories). | Planned |
| Amount in words | Amharic and English amount in words on payment vouchers and cheques ("አንድ ሺህ ሁለት መቶ ብር ከ… ሳንቲም"). | Built: `AmountInWords` (SharedKernel), `GET /api/core/amount-in-words`; printed on vouchers. Style (with "one", "only"/"ብቻ", spellings) to VERIFY per customer |
| Banking | Bank transfer files for major Ethiopian banks (CBE, Awash, Dashen, Abyssinia, …); Telebirr and other mobile money as payment methods. | Planned |

## 6. Language and data

| Topic | Rule | Status |
|---|---|---|
| Language | English and Amharic UI from day one (i18next); Afaan Oromo and Tigrinya later. Ge'ez script fonts in PDFs. | Planned (frontend) |
| Fasting days (ጾም) | Computed from the Orthodox Easter: Great Lent, Nineveh, Apostles, Assumption, Advent (from Hidar 15), the eve of Epiphany, and Wednesdays and Fridays outside Easter to Pentecost. Christmas and Epiphany are never fasts. Dates: **verify** with the church calendar | Built (step 122, restaurant menus) |
| Personal data | Personal Data Protection Proclamation 1321/2024: consent, purpose limitation, access logging for salary and personal data, export and deletion on request where the law allows. | Design; **verify** obligations |
| Hosting | On-premises or Ethiopian data centres supported (Docker); no dependency on foreign cloud services. | Built (Docker) |

## How legal rules are implemented

1. **Data, not code**: rates, slabs, thresholds and holiday dates live in tables with
   `valid_from` / `valid_to`, so a new proclamation is a data change with an effective date.
2. **Calculations use the rule valid on the transaction date**, so back pay and corrections for
   old periods use the old rules automatically.
3. **Every legal rule has tests** with worked examples, including the boundaries (2,000.00 and
   2,000.01 for income tax).
4. **A rule change is reviewed** by someone qualified in Ethiopian tax or labour law before release;
   the reviewer and the source (proclamation, directive, article) are recorded with the rule.
