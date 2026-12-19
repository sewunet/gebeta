# Payroll module

The **first module to go live** (see [roadmap](../roadmap.md)).

## Scope

| Area | Contents (current custom doctypes in brackets) |
|---|---|
| Setup | Salary components, salary structures, salary structure assignment, income tax slabs, pension rules, component expense accounts (`component_expense_account`) |
| Run | Payroll entry (bulk), salary slip, additional salary (`bulk_additional_salary`, `employees_for_additional_salary`) |
| Arrears | Salary back payment (`salary_back_payment`, `back_payment_detail`, `back_payment_component`, `back_payment_payroll_line`, settings) |
| Payment | Salary payment distribution requests, bank file export, payroll journal |
| Reports | Payroll register, tax report (for the revenue authority), pension report, bank advice, payslips (PDF) |

## Salary components and formulas

A component has: name, abbreviation (e.g. `BS`, `IT`, `P7%`), type (earning/deduction),
taxable or not, depends on payment days, formula or fixed amount, condition, account, and the
**back payment treatment** (current custom field `custom_back_payment_treatment`).

### Formula engine

Built in Gebeta (`Gebeta.Payroll.Domain.Formulas.Formula`), no external library:
- the **same syntax as ERPNext salary formulas** (a Python subset), so existing formulas such as
  `0 if BS <= 2000 else BS*0.15 - 300 if BS <= 4000 else ...` run unchanged and need no conversion;
- every number is a `decimal`; rounding is half away from zero;
- only these names exist: component abbreviations, `base`, `payment_days`, `total_working_days`,
  declared employee variables, and for deductions `gross_pay` and `taxable_earnings`;
- only these functions: `if`, `min`, `max`, `round`, `flt`, `floor`, `ceil`, `abs`, `int`, and
  `income_tax(x)` (the table valid on the payroll date);
- no attribute access, imports or statements; length (2,000 characters) and nesting are limited;
- components are evaluated in dependency order; a circle, an unknown name or an earning that reads a
  deduction is a validation error when the structure is saved.

A parity test runs the current ERPNext income tax formula through the engine for every amount from
0 to 20,000 birr in steps of 0.50 and compares it with Gebeta's tax table.

## Income tax and pension (Ethiopia)

- Tax slabs are **data**, not code: a slab table with from, to, rate, deduction, valid from.
  The current system uses: 0 – 2,000: 0%; 2,001 – 4,000: 15% − 300; 4,001 – 7,000: 20% − 500;
  7,001 – 10,000: 25% − 850; 10,001 – 14,000: 30% − 1,350; above 14,000: 35% − 2,050.
  (Check against the current proclamation before go-live.)
- Pension: employee 7%, employer 11% of basic salary (configurable).
- Tax is monthly on taxable earnings of the month. Arrears are taxed per the back-payment rule below.

## Salary slip calculation

```
inputs:  assignment (structure + base) valid in the period, payment days (from HR attendance and
         unpaid leave), additional salaries in the period, loan/advance repayments
steps:   earnings → taxable gross → deductions (tax, pension, others) → net pay
output:  slip lines with amount, formula used, and the values of variables (for "why this number")
```

Submitting slips (usually through a Payroll Entry) creates one payroll journal:
expense accounts per component and cost centre → payroll payable, tax payable, pension payable.
It is sent as `JournalRequested`; with Accounting installed it is posted to the GL, otherwise it
stays in the outbound journal list for export.

## Standalone and plugged in

**Alone** (on Core): employees come from the Core directory, extended by Payroll's own
`employee_profile` (salary structure, bank account, tax ID, pension ID). Payment days are entered
or imported per period. Everything else works: structures, formulas, tax, slips, back payment,
payslips, bank file, and the payroll journal as an export.

**When plugged in with:**

| Module | Adds |
|---|---|
| HR | Payment days from attendance and unpaid leave (`IPaymentDaysProvider`); grade and step drive the salary; deductions for advances and healthcare (`IEmployeeDeductions`); final settlement when `EmployeeSeparated` arrives; payslips in employee self-service; Salary tab on the HR employee form |
| Accounting | Payroll journal posted automatically, with status on the payroll entry; account pickers on salary components |
| Cash Management | Employees paid in cash become cashier payments |
| Manufacturing | Piece-rate or overtime earnings from job-card time logs |

## Salary back payment (arrears)

**Built** (`Gebeta.Payroll.Domain.BackPay`, `/api/payroll/back-payments`). The current custom logic, kept:

1. Input: employee (or many, bulk), the revised salary structure assignment, effective from/to,
   payroll date, reason, reference.
2. For each **submitted** slip in the period, recalculate the slip with the revised assignment
   (in memory, never saving it), and compare per component.
3. Difference per component per month → back payment detail rows. Each component follows its
   back-payment treatment: **Arrears**, **Income Tax**, **Employee Pension**, **Employer Pension**,
   **Other Deduction**, or **Exclude**.
4. Tax is allocated to the month it belongs to: additional tax = new tax of the month − tax
   already withheld for it, so arrears are not over-taxed by landing in one month. Employee and
   employer pension and other salary-based deductions are differences the same way.
5. A decrease (downgrade) follows the negative policy in settings; with "Recover in Payroll" it
   creates a **recovery** line instead of a payment.
6. Earlier back payments for the same months are taken into account, so running it twice does
   not pay twice.
7. On submit, create **additional pay entries** for the payroll month (arrears or recovery,
   back-payment income tax, pension and employer contributions, with refunds when they are
   negative). The first slip whose period contains the payroll date takes them as extra lines that
   are not taxed again. Cancelling that slip releases them; the back payment can only be cancelled
   while none of its entries is in a slip. Negative arrears follow `Payroll:NegativeArrearsPolicy`
   (`RecoverInPayroll` by default, or `Refuse`).
8. Closed periods and submitted slips are never changed.

## Tests that must exist

- Golden tests from real anonymised slips of the current system: same inputs → same net pay to the cent.
- Tax slab boundaries (2000, 2000.01, 4000, ...).
- Back payment: increase, decrease, partial month, run twice, cancel after payroll.
- Formula engine: cycles, unknown variables, division by zero, injection attempts.

## Pay values

A salary structure can declare **pay values** besides the base, for example `ctc` (a contract
amount) or `fuel_payment` (an allowance agreed per employee). Its formulas use them like `base`.

- Each salary structure assignment gives the amounts, and must give all of them and nothing
  else.
- A change to a pay value is a new assignment, like a raise. Back pay therefore recalculates past
  months with the new values.
- API: `variables` on `POST /api/payroll/structures`, `values` on `POST /api/payroll/assignments`.
- Screens: Payroll → Salary structures (list, create with a "try it" calculation, details), and the
  Salary section of each employee (assignment history, new assignment asking for the structure's pay
  values).
- Debt: a structure cannot be edited once saved (create a new one and reassign). That is on purpose
  for now, because slips keep the structure's name, but a versioned edit will be wanted.

## Additional pay and back payments

A slip keeps what was paid on top of the formulas that month (overtime, a one-off allowance or
deduction). A back payment recalculating the month pays it again: it does not change with the base,
but it changes the tax.

Before step 40 the recalculation left it out, so a raise over a month with overtime gave arrears
that were too low, or even negative. Slips made before step 40 have no record of their additional
pay; their back payments still have that problem. That only matters for test data, because no
company is live yet.

## Salary slip history

Slips paid in the previous system come over at cut-over as history (`IsHistory`, see
docs/data-migration.md step 5). They are submitted, keep their old number and lines, post nothing,
and cannot be cancelled. Back payments and reports read them like any other slip.

## Additional salary

Overtime, an allowance or a one-off deduction (a cooperative or loan repayment) for many employees
in one payroll month: one document per component and month (`ADS-` numbers). Amounts are typed
per employee or pasted from a spreadsheet (employee number and amount).

- Submitting gives each employee an entry. Their slip for that month takes it **into the
  calculation**, so income tax sees a taxable earning, and the slip shows it as its own line. Use
  a structure component's abbreviation to add to that component; any other abbreviation joins the
  month's calculation at zero with the document's type and taxable flag (the same rule back
  payments use).
- Back payment entries are different: they are lines of their own, already taxed by the back
  payment.
- Cancelling releases the entries, and is refused once a slip includes one: cancel that slip, or
  correct the amount in a later month.
- `additional_pay.source_id` is a plain reference shared by every document that gives entries.
  Back payments link their entries through `back_payment_id`.
- Other modules add submitted additional salaries by event: HR's final pay (`FinalPayRequested`),
  and per diem and expense claims paid with salary (`SalaryEarningRequested`, step 119: non-taxable
  Per Diem `PD` or Expense Refund `EXR`, the claim number on the line). Correct these here; HR
  cannot cancel a claim once Payroll has it.

## Comparison with last month

After **Generate**, the payroll run shows each employee's gross, income tax, pension and net against
last month: the submitted slips of the period ending the day before this one, history slips
included. Each row is *Changed*, *New*, *Missing* or *Same*.

- **Flags:** a row is flagged when net pay moves by more than `Payroll:ComparisonThresholdPercent`
  (default 10%), and *New* and *Missing* rows are always flagged.
- **Reasons:** each row lists what the data shows: additional salary (`ADS-` number and amount),
  back pay entries, different payment days, a new salary assignment, and the leaving date.
- **Totals:** both months' totals use the same rules as the income tax and pension reports, through
  `SlipFigures`.
- **No block:** it is a warning, and submitting is never blocked.
- **Reads:** everything is read in batches, never one query per employee.


## Overtime (step 74)

An **overtime sheet** (`OT-<FY>-#####`, `/api/payroll/overtime`) holds hours per employee, day and kind: **day**
(× 1.5, 6:00–22:00), **night** (× 1.75, 22:00–6:00), **rest day** (× 2, Sunday) and **public holiday** (× 2.5), the
rates of Labour Proclamation 1156/2019 Art. 68. Each line is priced at the employee's hourly rate on that day: the base
salary of the assignment in force ÷ `Payroll:OvertimeHoursPerMonth` (208 by default; **verify**). Submitting it creates
and submits a taxable **Overtime** (`OT`) additional salary for the payroll month, so the slip taxes it and pensions see
it; cancelling the sheet cancels that (refused once a slip pays it). Days over 4 hours and weeks over 12 (Art. 67;
**verify**) are flagged, not refused.

**From the shop floor**: `GET /overtime/suggest?companyId&from&to` takes the job-card time logs that name an employee
(Manufacturing provides `IShopFloorTimeLookup`; without it, hours are entered by hand) in Addis Ababa time and works out
overtime: on a working day the hours after the first 8 (a night shift is normal work; only its hours beyond 8 count),
the part between 22:00 and 6:00 at the night rate; every hour on Sunday or a public holiday (Core's `IHolidayCalendar`:
fixed, Orthodox Easter, announced and company days). The suggestion is not saved; it fills a sheet to check and edit.

**From the time clock** (step 118): `&source=Attendance` takes the extra hours HR reads from the punches (HR provides
`IAttendanceExtraHoursLookup`; without HR the source is refused): on a working day the hours beyond the company's
normal hours that day (its attendance policy, less the lunch break), split into day and night overtime (the extra hours
are the last ones worked, so the part of them after 22:00 is at the night rate); every hour on Sunday or a public
holiday. Lines are marked "Time clock". The time clock's **Overtime sheet** button opens a new sheet already filled for
the period on screen. For both sources, hours already on another sheet that is not cancelled (same employee, day and
kind) are left out, so a day is not paid twice; `exceptSheetId` is the sheet being edited.

**Not built:** a night-shift allowance (not overtime, and not in the Proclamation); shifts other than the company's one
working time, so a night shift read from the time clock counts as extra hours.

## Piece work (step 76)

Wages may be fixed by time or by output (Labour Proclamation 1156/2019); garment, leather, weaving and packing plants
often pay per unit. **Piece rates** (`/api/payroll/piece-rates`) give birr per unit of an operation, matched by the
operation's name on job cards ("Sewing", "Stitching uppers"); one active rate per operation. A **piece-work sheet**
(`PW-<FY>-#####`, `/api/payroll/piecework`) holds units per employee, day and operation at the active rate; submitting
it creates and submits a taxable **Piece Work** (`PW`) additional salary for the payroll month (cancelling it cancels
that, refused once a slip pays it). A rate change reprices drafts only. Work is never dated after the payroll month.

**From job cards**: `GET /piecework/suggest?companyId&from&to` sums the units each employee completed on job-card time
logs that name them, per day (the day the log ends, Addis Ababa time) and operation. Operations with no rate are listed,
not suggested. **Never paid twice**: the same employee, day and operation cannot be on two sheets that are not cancelled
(409), and the suggestion leaves out what another sheet already pays.

**Verify** with the company's pension adviser whether piece earnings of workers paid only by output count towards the
pension base (Proclamation 1268/2022); the `PW` earning is taxable, and pension follows the structure's formulas.

**Not built:** a guaranteed minimum per day or month for piece workers (a company policy, or a collective agreement);
rates per item or grade of work rather than per operation; reject or rework quantities deducted from completed units.

## Part of net pay in cash (step 102)

Replaces `salary_payment_distribution_request`. An employee paid by bank transfer to an account may take a fixed amount
of each month's net pay in cash (wages handed to family in the countryside, or an account that cannot take the whole
amount). A **salary payment distribution** (`SPD-<FY>-#####`, `/api/payroll/distributions`) names the employee, the
cash amount and the period (`effectiveFrom`, `effectiveTo` or open-ended); it is made by `payroll.distributions.create`, `.cancel`
and approved or rejected (with a reason) by `payroll.distributions.approve`; cancelling stops it. One request at a time
for any day of an employee's pay (drafts hold their period too). It is refused for an employee already paid in cash.

The **bank transfer list** (`/api/payroll/reports/bank-transfer`, and its CSV for the bank) applies an approved request to
every submitted slip whose period it touches: the cash amount goes on the cash list and the rest of the net pay to the
bank, both rows naming the request (`distribution`). When net pay is smaller than the cash amount, all of it is paid in
cash and the list's issues say so. The slip and the payroll journal are unchanged (net pay is still credited to 2210
Salaries Payable); the old app's draft journal moving the cash part to a cash account is not needed, since the payment
of salaries from bank and cash is recorded when they are paid. Not yet: a percentage instead of an amount, and paying
the cash list through a cashier in Cash Management.

## Salary scale (step 104)

Replaces `level`, `employee_step` and the grade's default salary. The company's **salary scale**
(`/api/payroll/salary-grades`) is a list of job grades, each with a code, a name, a rank (seniority) and its steps
(እርከን): the monthly salary of each step, step 1 the starting salary, never less than the step before. A salary
assignment can place the employee on a grade and step (`gradeId`, `step` on `POST /assignments`); its base salary then
comes from the scale (a base that disagrees is refused). A **revision** of the scale changes the grade's salaries and
reaches pay through `POST /salary-grades/apply` (`companyId`, `fromDate`, optional `gradeId`): everyone placed on the
scale whose salary differs gets a new assignment from that date, with the same structure and pay values; a date
already paid is then settled by a salary back payment. The **step increase** (`POST /salary-grades/step-increase` with
the employees) moves each up one step of their grade from a date; those on the top step are listed as skipped.
`GET /salary-grades/placements?companyId&asOf` lists everyone still employed who is placed on the scale on a date, with
their grade, step, base and what the next step would pay. Permission `payroll.scale.create`, `.edit`; reading needs
`payroll.structures.read`. **Web** (Payroll → Salary scale): the grades against their steps as one table, a grade's
steps filled from step 1 by 3, 4 or 5%, the revision applied from a date, and the step increase: the employees on the
scale on that date (by grade), ticked and moved up together, with what it adds to monthly pay; those on the top step
cannot be ticked. An employee's salary assignment can pick the grade and step, and the base comes from the scale. Not
yet: promotion to a higher grade, and tying the step increase to the appraisal result.
