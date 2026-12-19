# HR module

> **Built so far** (`src/Modules/Hr`): leave under Labour Proclamation 1156/2019 (annual leave entitlement
> by service years, sick leave pay tiers, maternity, paternity, marriage, bereavement, unpaid), working days
> without Sundays and public holidays, an append-only leave ledger with annual allocation per Ethiopian
> fiscal year, leave applications with approval, attendance exceptions (absent, half day), and the
> `IPaymentDaysProvider` capability: with Payroll installed, salary slips use HR's payment days.

> **Per diem and expense claims** (step 86, replaces `employee_per_diem_and_expense_request`, `per_diem_*` and the
> grade expense limits): per diem grades (`/api/hr/per-diem-grades`: daily rate, hotel limit per night, monthly expense
> limit) and each employee's grade (`PUT /api/hr/employees/{id}/per-diem-grade`). A claim (`POST /api/hr/claims`,
> `PDE-<FY>-#####`) is either per diem for a trip (days from the first to the last day at the daily rate; nights one
> fewer; hotel receipts refunded up to nights × the limit) or an expense (its amount against the grade's monthly limit
> for the Ethiopian month it was spent in, counting the employee's other expense claims not rejected or cancelled; a
> claim over it is refused when made, submitted and approved). The grade's figures are copied onto the claim. Draft →
> submit → approve or reject (with a reason) → pay from a cash or bank account: with Accounting installed the payment
> posts Dr 6700 Travel and Per Diem (per diem) or the claim's expense account (6900 by default) / Cr that account
> (`HrJournalRequested`); cancelling a paid claim reverses it. Permissions `hr.claims.read|create|approve|pay` and
> `hr.grades.create`, `.edit`; the Accountant role reads and pays.
>
> **Components, trip rules, salary percentage, categories, payment with salary** (step 119, replaces `per_diem_component`,
> `per_diem_breakdown`, `employee_grade_per_diem_component`, `per_diem_expense_category`, `per_diem_default_account` and
> `employee_grade_expense_limit`). A grade's daily per diem is a fixed amount or a **percentage of a day's salary** (the
> monthly base in Payroll ÷ 30 on the trip's first day, through `IPayScale`; refused without a salary); the claim keeps
> the salary and percentage it used. A grade may split the daily amount into **components** (breakfast, lunch, dinner,
> incidentals) whose shares add up to 100%: each is paid for the trip's days less the days it was **provided free**
> (meals by the host, entered on the claim) and less a day its **trip rule** takes off: leaving after the grade's
> "departure after" time, no Breakfast component on the first day; back before its "return before" time, no Dinner
> component on the last day. Without components the daily amount is paid whole, as before. **Expense categories**
> (`/api/hr/expense-categories`: fuel, taxi, stationery) each book to their own account (unless the claim names
> another), and a grade can limit each per Ethiopian month on top of its overall monthly limit. An approved claim can
> be **paid with salary** (`pay` with `withSalary`): HR publishes `SalaryEarningRequested` and Payroll adds a submitted,
> non-taxable additional salary for that payroll month (Per Diem `PD`, or Expense Refund `EXR`; tax **verify**,
> docs/ethiopia.md); no cash or bank journal is posted, the slip pays it. Such a claim cannot be cancelled in HR (a slip
> may already have paid it); it is corrected in Payroll. Not yet: employees claiming for themselves in self-service, an
> advance requested on the claim itself (advances are their own documents), and several receipts on one expense claim.
>
> **Employee advances** (step 87, replaces `employee_advance_clearance` and the advance auto-repayment dates):
> `/api/hr/advances` (`ADV-<FY>-#####`): requested with a purpose, amount and a date to account for it by; submitted,
> approved (refused while the employee has another advance overdue) and paid from cash or bank: Dr 1400 Employee
> Advances / Cr that account. It is accounted for by (1) a claim paid out of it (`advanceId` on `/claims/{id}/pay`: the
> claim's expense against 1400, the rest from cash or bank; cancelling the claim reopens that part), (2) cash returned
> (`/advances/{id}/return`: Dr cash or bank / Cr 1400), or (3) deduction from salary (`/advances/{id}/recover-from-salary`
> with a monthly instalment and first month): HR publishes `SalaryDeductionRequested`, Payroll records a submitted
> employee loan whose instalments credit 1400. Past its date with something outstanding it is overdue; the Employee
> advances page lists overdue ones first.
>
> **Supplier invoices paid out of an advance** (step 88, replaces `purchase_invoice_employee_advance` and the clearance
> against a purchase invoice): when the employee paid a supplier with the advance, the purchase invoice is paid in
> Accounting with `employeeAdvanceId` (the invoice's Pay dialog offers the open advances). The payment comes from 1400
> Employee Advances (Dr Accounts Payable / Cr 1400) instead of the bank, within what is outstanding on the advance
> (asked of HR through the `IEmployeeAdvanceLookup` capability; without HR there are none), its reference defaults to
> the advance number, and Accounting tells HR (`AdvanceSpentOnInvoice`), which records it on the advance once per
> payment. Cancelling the payment (`AdvanceInvoicePaymentCancelled`) puts the amount back on the advance.

> **Separations** (step 89, replaces `clearance`, `clearance_template`, `employee_separation_reason`, `separation_reason` and
> `employee_severance_amount`): `/api/hr/separations` (`SEP-<FY>-#####`), one at a time per employee, with the reason,
> notice date, last working day and the monthly wage. Severance under Labour Proclamation 1156/2019 (`EthiopianSeverance`):
> service in years from joining to the last day; 30 days' wages for the first year (in proportion under a year), 10 for
> each further year, at most 360 days, a day being a 30th of the month; 30 days more for redundancy and for leaving because
> of the employer; payable for redundancy, dismissal with notice, leaving because of the employer, death, incapacity, and
> resignation after 5 years. HR may decide otherwise with a written reason. Unused annual leave (the leave ledger's balance)
> is paid at the daily wage, and advances not accounted for are taken off. Clearance by department, from a template
> (`/clearance-templates`) or the standard list; submitting starts clearance (`/clear` per department, permission
> `hr.separations.clear`, given to store keepers and accountants too); completing needs every department cleared, works
> the settlement out again and asks Core to record the leaving date (`EmployeeLeavingRequested`). Rules marked VERIFY in
> the code. Not yet: a printed clearance form.
>
> **Final pay through payroll** (step 90): completing with `payThroughPayroll` (body of `/separations/{id}/complete`) asks
> Payroll (`FinalPayRequested`) to add severance (`SEVERANCE`) and unused leave pay (`LEAVE_PAY`) as submitted additional
> salaries of the last working day's month, so the final slip pays them; each advance not accounted for is settled from
> salary in one instalment that month (`SalaryDeductionRequested`, credited to 1400). Leave pay is taxed; whether severance
> is taxed is chosen on completing (`severanceTaxable`, default yes; VERIFY against the income tax proclamation and
> regulation). If the month's slip was already made, cancel and make it again so it picks the amounts up.

> **Disciplinary actions** (step 91, replaces `disciplinary_action` and `disciplinary_action_type`): the measures of the
> company's work rules (`/api/hr/disciplinary-types`: oral, written or final warning, suspension without pay, dismissal,
> other; months on record) and the measures taken (`/api/hr/disciplinary-actions`, `DIS-<FY>-#####`): the day it happened,
> the day the employer learned of it, the day decided, what happened. A measure stays in force for its months, then
> expires. A dismissal is refused once more than 30 working days (no Sundays, public holidays or the company's days off)
> have passed since the employer learned of the fault (Labour Proclamation 1156/2019, Art. 27(3); VERIFY); the separation
> is then started as dismissal for misconduct. A suspension without pay has its days; HR's payment days for Payroll leave
> them unpaid (days already on leave are not counted twice). Permissions `hr.discipline.read|manage`. Not yet: grievances
> (`employee_grievance`), and the measure as a letter to print.

> **Appraisals** (step 92, replaces `self_appraisal` and `area_of_improvement` with the appraisal they fed): templates
> of weighted criteria adding up to 100% (`/api/hr/appraisal-templates`) and the company's areas of improvement
> (`/improvement-areas`). HR opens an appraisal for an employee and period (`/appraisals`, `APR-<FY>-#####`, one per
> employee for overlapping periods), optionally naming the reviewer (the manager's username). The employee assesses
> themselves in self-service (`/me/appraisals/{id}/self`, permission `hr.self.apply`; only their own) or HR enters it;
> every criterion scored between 0 and its weight, with a reflection. The reviewer (`hr.appraisals.review`; the named
> reviewer if there is one, never the employee) scores each criterion, picks areas of improvement and comments, which
> completes it; the reviewer's total out of 100 is the result: Excellent from 90, Very good from 75, Good from 60,
> Satisfactory from 50, Unsatisfactory below. Not yet: appraisal cycles for many employees at once, goals (KPIs), and
> the result feeding promotion or a merit increase.

> **Employee guarantees** (step 100, replaces `warranty_request`, `warranty_wintess`, `witness_employee_detail` and
> `collateral_type`): a guarantee (ዋስትና) is one of two kinds (`/api/hr/guarantees`, `GUA-<FY>-#####`). **Has a
> guarantor** (`OfEmployee`): someone stands as guarantor (ዋስ) for an employee who handles cash or goods: full name, date
> of birth (at least 18 on the day; a minor cannot bind themselves, Civil Code), address by sub-city, woreda, kebele and
> house number, phone, place of work and monthly income; any collateral, by the company's collateral types
> (`/api/hr/collateral-types`: a house title deed, a vehicle libre), with its value and description; and the employees
> who witnessed it (never the employee, each once). **Stands as guarantor** (`ForOthers`): the employee guarantees
> someone to an outside organisation, such as a bank loan or another employer, and the company confirms it: the
> organisation, the person and any amount. At most two of these active at a time (the old app's rule). Draft → active
> (submit) → released (date and reason); a mistake is cancelled while active, a released one stays on record. Completing
> a separation is refused while the employee still stands as guarantor for others (HR tells the beneficiary and releases
> it first), and releases the employee's own guarantors, since the clearance is complete. Permissions
> `hr.guarantees.read|manage`. Not yet: the salary confirmation letter to print for the beneficiary, deducting from the
> guarantor-employee's salary when the borrower defaults, and checking a guarantor is in place before someone starts as
> a cashier or storekeeper.

> **Jobs, promotions and transfers** (step 105, replaces `bulk_employee_promotion`, `bulk_promotion_employee` and
> `bulk_employee_transfer`): each employee's **job** from a date (`/api/hr/employees/{id}/jobs`): designation, department
> and work location, with why it changed (hired, promotion, transfer, correction) and the document that did it; the job
> in force on a day is the latest record before it (`/api/hr/jobs?companyId&asOf`). A **promotion** (`PRM-<FY>-#####`) or
> **transfer** (`TRF-<FY>-#####`, `/api/hr/job-changes`) moves one or many employees to the same new job from a date; what
> is left out stays (a transfer keeps the designation). A promotion may put them on a higher grade of Payroll's salary
> scale (refused if it is not higher than their grade now): each goes to the step given or, by default, the lowest step
> paying at least what they earn now, so a promotion never lowers pay. A transfer may move their salary costs to another
> cost centre. Draft → approved (`hr.jobs.approve`), which records the new jobs and tells Payroll (`PromotionApproved`: a
> new salary assignment on the grade; `EmployeeCostCenterChanged`: the payroll profile's cost centre); an approved change
> stays on record (a mistake is put right by another change), a draft can be discarded. Payroll's scale is read through
> the `IPayScale` capability (without Payroll a promotion changes the job only). Prints one letter per employee
> (`/print/job-change/$id`). Permissions `hr.jobs.read|manage|approve`. Not yet: demotions (the reason exists),
> promotion competitions with tests and ranking (`promotion_test*`, `promotion_applicant`) and internal vacancies.

> **Personal records** (step 110, replaces the Employee custom fields for birthplace, address, mother, spouse, Fayda and
> pension numbers, `children_information`, `qualification`, `education_program` and `institution`; People → Personal
> records, and a section on the employee page). One record per employee in HR (`/api/hr/employees/{id}/record`), kept
> apart from Core's employee so other modules never see it. **Personal**: date of birth (no one younger than 15 on
> joining, Art. 89; the retirement date at 60 shown, VERIFY), place of birth, nationality, marital status (a spouse
> only for the married or widowed), mother's full name, Fayda number (12 or 16 digits, VERIFY), pension number.
> **Contact**: Ethiopian mobile numbers (09… or 07…, +251 accepted and stored as 0…), personal email, address by
> region, zone or sub-city, town, woreda, kebele and house number, an emergency contact; employees keep these up to
> date themselves under For me → My record (`/api/hr/me/record`). **Children**: name, sex, date of birth. **Education**:
> level (grade 10/12, TVET levels I–V, diploma to PhD), field, institution, year, CGPA; HR marks each authenticated
> (with the institution or the Education and Training Authority), and an unchanged qualification stays authenticated
> when the list is edited. **Earlier work**: employer, position, dates ending by joining; overlapping jobs counted once,
> and total years of work shown with service here. The list shows age, retirement, highest education, years of work,
> children and what is missing (date of birth, Fayda, pension, phone, emergency contact, education), with complete
> records, retirements within a year and qualifications to authenticate counted. Ethnicity and religion are not kept
> (sensitive personal data under Proclamation 1321/2024); health insurance is out of scope. Permissions
> `hr.records.read|manage`; every change shows in the employee's history. Not yet: scanned documents (certificates,
> ID) attached to the record.

> **Training** (step 109, replaces `training_plan` and its department and employee tables, `training_event_attendance`,
> `training_event_total_present_days`, `training_report`, `training_evaluation*`, `training_assessment_*`,
> `training_impact_assessment*`, `training_result_template`, `training_address` and `training_commitment`; People →
> Training). **Plan** (`/api/hr/training-plans`): lines for a fiscal year with subject, internal or external, provider,
> location, priority, the skill gap and expected outcome, planned cost, the Ethiopian months it runs in, departments,
> and trainees counted by sex (public reports ask for it); draft → approved or cancelled. The page totals lines,
> trainees by sex and cost, and shows per line the trainings delivered, people trained and actual cost.
> **Trainings** (`/api/hr/trainings`, `TRN-<FY>-#####`): against an approved line or unplanned, with dates (training
> days are the days without Sundays), cost and participants (whole departments by current job, or chosen people,
> active only, at most 500). For each participant: days present (no more than the training's days), passed, failed
> or absent, score out of 100 and certificate number. Complete once it is over and every result is in; then trainees
> rate it 1–5 (HR or themselves under For me → My training) and managers assess its effect on the work 1–5, with
> averages per training. Trainings show on the employee page. **Commitments**
> (`/api/hr/training-commitments`): the company pays for study (program, institution, level, dates, cost) and the
> employee serves the agreed months after study ends; leaving earlier, they repay the cost of the months not served
> in proportion (the whole cost before study ends). A guarantor (address by sub-city, woreda, kebele, house number;
> workplace and salary) and at least two witnesses; pending → approved or rejected; the agreement prints from
> `/print/training-commitment/$id` for everyone to sign. The page shows what each would repay leaving today, and the
> total. An agreement under the Civil Code; VERIFY the clauses with a lawyer. Permissions `hr.training.read|manage`.
> Not yet: the amount owed taken into the separation settlement (deductions from wages are limited by Art. 59; it is
> shown, not deducted) and reports of sponsored students' school results.

> **Time clock** (step 108, replaces `attendance_collection`, `attendance_collection_log`, `bulk_employe_checkin`,
> `bulk_employee_checkin_list` and `employee_checkin_list`; People → Time clock). **Working time** per company
> (`/api/hr/attendance-policy`): start time, grace before someone is late, normal hours Monday–Friday and on Saturday,
> and the lunch break taken off a day of more than five hours; normal hours are at most 8 a day and 48 a week
> (Art. 61), Sunday is the weekly rest day. **Import** (`/api/hr/checkins/import`): the ZKTeco `attlog.dat` export
> (user id, time, verify, state: 0/4 in, 1/5 out) or CSV (badge, time, IN/OUT optional), up to 50,000 lines. A badge
> matches the employee number or its digits (42 for EMP-00042). Punches already there are skipped, so the same log
> imported twice adds nothing; unknown badges, future times (a wrong device clock) and days outside employment are
> reported, not imported. Times are kept as the device shows them (Addis Ababa). **By hand**
> (`/api/hr/checkins`): one time for up to 500 employees with a reason (a forgotten card, a crew at a site); only these
> can be removed, a device punch stays. **Days** (`/api/hr/attendance-days`, up to 62 days): for each employee who
> punched in the period, every day from first in to last out (first to last punch when the device does not say):
> present, late (minutes after start plus grace), half day (under half the normal hours), missing punch (one punch),
> absent, on leave, rest day or holiday. Hours beyond the normal hours are extra (× 1.5), every hour on Sunday
> (× 2) or a holiday (× 2.5) too (Art. 68), shown for approving overtime in Payroll. **Record absences**
> (`/api/hr/attendance-days/process`, days up to yesterday): absent days and half days become attendance records,
> which reduce payment days in payroll; days on approved leave and days HR already recorded are left alone, and
> someone who never punches is never marked absent. **To overtime** (step 118): the **Overtime sheet** button opens a
> new Payroll overtime sheet filled with the period's extra hours (day and night split, rest day, holiday) for checking,
> leaving out hours already on a sheet (docs/modules/payroll.md). Permissions `hr.attendance.read|manage`. Not yet:
> pulling logs from the device over the network, and shifts other than the company's one working time (night shifts).

> **Branch offices** (step 120, replaces `branch_office` and the employee's custom branch field): HR → Branch
> offices (`/api/hr/branch-offices`): name, address, phone, active, with how many employees work there today (their
> job in force). Once a company lists any, the work location of a job, a promotion or transfer, and a vacancy must be
> one of its active branches (any spelling of the name is put right); before that it stays free text. A branch people
> work at is not renamed (jobs keep the location as its name): transfer them, or add the new branch and make this one
> inactive. Permissions `hr.jobs.read|manage`.

> **Leave plans and lapse** (step 107, replaces `leave_plan`, `leave_allocation_auto_increment` and
> `leave_auto_increment_employees`). The old "auto increment" (adding days to last year's allocation by hand) is not
> needed: the annual allocation already gives 16 working days plus one for every two further years of service
> (Art. 77), so each year's allocation grows by itself. A leave plan (`/api/hr/leave-plans`, People → Leave plans;
> employees plan their own under For me → My leave, `/api/hr/me/leave-plans`) says when the employee means to take the
> fiscal year's annual leave, in one or two parts that do not overlap (annual leave may be divided by agreement,
> Art. 79; VERIFY). Working days are counted without Sundays, public and company holidays, and the plan may not take
> more than the balance plus the year's days if they are not given yet. One live plan per employee and year; proposed →
> approved or rejected (with a reason; a rejected plan is changed and proposed again) or cancelled. The page totals the
> days planned in each Ethiopian month so a department sees when it will be short. "Apply for this leave" on an
> approved part makes the leave application (a draft, with every leave check), and the part shows it was applied for.
> **Lapse** (`/api/hr/leave-expiry`, needs `hr.leave.allocate`): annual leave may be postponed for at most two years
> (Art. 79; VERIFY), so in fiscal year N the unused days of N − 3 and earlier come off the balance as `Expiry` entries
> in the leave ledger, after a preview. Days taken count against the oldest days first; an opening balance brought over
> without a year counts as the year before cut-over. Running it twice takes nothing more. Permissions
> `hr.leave-plans.read|manage`. Not yet: paying out lapsed days (the law expects leave to be taken or paid on leaving,
> which separations already do) and reminders before days lapse.

> **Internal vacancies** (step 106, replaces `internal_vacancy_applicant`, `promotion_applicant`, `promotion_test`,
> `promotion_test_criteria`, `promotion_test_employees` and `promotion_test_rank`): a vacancy (`VAC-<FY>-#####`,
> `/api/hr/vacancies`) for a designation, department and location, optionally a grade of the salary scale, with its
> positions, closing date, pass mark, requirements and the competition's criteria (weights adding up to exactly 100).
> Draft → open (it goes on the notice board, printed from `/print/vacancy/$id`) → closed (scoring) → awarded, or cancelled.
> While open, until the closing date, HR registers applicants or employees apply themselves (`/api/hr/me/vacancies`,
> For me → Open vacancies; they see only their own application); someone already on the vacancy's grade or higher is
> refused (it is a promotion). After closing, each applicant is scored on every criterion up to its weight, or set aside
> with a reason. The ranking is by total, then longer service, then name. Award picks the best of those at or above the
> pass mark, as many as there are positions, and prepares their promotion (a draft of step 105: the vacancy's job and
> grade, pay never lower) for HR to approve; the ranking sheet prints for the committee to sign. Permissions
> `hr.vacancies.read|manage`; applying needs `hr.self.apply`. Not yet: external candidates (recruitment), an applicant
> withdrawing, and the last appraisal's result filled in as a criterion.

People data and everything except salary calculation (see [payroll.md](payroll.md)).

## Scope

| Area | Contents (current custom doctypes in brackets) |
|---|---|
| Employee | Personal data, children, ethnicity, education, qualification, grade, level, step (`employee_step`, `level`), branch, department, reporting line |
| Organisation | Designations, grades, internal vacancies (`internal_vacancy_applicant`), succession planning, talent management and planning |
| Lifecycle | Onboarding, promotion (`bulk_employee_promotion`, `promotion_test*`, `promotion_applicant`), transfer (`bulk_employee_transfer`), separation (`employee_separation_reason`, `separation_reason`), clearance (`clearance`, `clearance_template`), severance (`employee_severance_amount`) |
| Attendance | Shifts, check-ins (`bulk_employee_checkin`), attendance collection from devices (`attendance_collection`, `attendance_collection_log`) |
| Leave | Leave types, policies, allocation, auto increment by service years (`leave_allocation_auto_increment`, custom leave increment period), leave plan, encashment |
| Performance | Appraisal, self appraisal, areas of improvement, disciplinary actions and types |
| Training | Training plan, events, attendance, evaluation, assessment templates and responses, impact assessment, commitment, reports |
| Expenses | Employee advance and auto repayment, advance clearance, per diem and expense requests (`employee_per_diem_and_expense_request`, `per_diem_*`, grade expense limits) |
| Health | Healthcare payment requests and deductions |
| Knowledge | Knowledge management and distribution |
| Housing | Company houses (`house`) |

## Leave ledger

Like accounting, leave uses an append-only **leave ledger**:
`allocation (+)`, `application (−)`, `expiry (−)`, `encashment (−)`, `carry forward (+)`.
Balance = sum of the ledger up to a date. Auto increment and accrual are scheduled jobs that add
allocation rows, so the history is always explainable.

## Attendance

- Check-ins come from biometric devices (pull job or push API), mobile app, or bulk import.
- A daily job turns check-ins into attendance using the shift (late entry, early exit, half day).
- Attendance gives **payment days** to payroll for each period.

## Employee self-service (React)

Payslips, leave balance and applications, attendance, advances, per diem and expense requests,
training, and personal data change requests (approved by HR).

## Standalone and plugged in

**Alone** (on Core): everything in the scope table. HR extends the Core employee record with its
own tables. Advances, per diem and expense claims are approved and tracked, and their journals
stay in the outbound journal list for export.

**When plugged in with:**

| Module | Adds |
|---|---|
| Payroll | HR provides payment days (attendance, unpaid leave) and deductions (advances, healthcare); grade/step changes and separations are sent as events; payslips appear in self-service |
| Accounting | Advance, per diem and expense journals posted automatically; budget check on per diem and training costs |
| Cash Management | Advances and per diem can be paid out by a cashier |
| Stock | Items issued to employees (uniforms, tools) show on the employee and on clearance |
| Manufacturing | Employees as operators on job cards |

Events HR publishes: `EmployeeHired`, `EmployeeChanged` (grade, step, branch, department),
`EmployeeSeparated`, `AttendanceFinalized` (period), `LeaveApproved`.
