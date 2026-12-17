# Custom features inventory

Every custom doctype in the current Frappe apps and the Gebeta module it moves to.
Use this as the checklist that nothing is forgotten. Mark each row when it is rebuilt.
☑ rebuilt, ◐ partly rebuilt (what is left is named), ☐ not yet, — not rebuilt by decision.

Source: `customized_forcommon` (and `cash_management`) on the Sugar bench, November 2026.

## cash_management → Cash Management

| Doctype | Status |
|---|---|
| cashier | ☑ Cash Management: cashiers and the cashier ledger |
| petty_cash_request | ☑ Cash Management: petty cash requests |
| cash_accounting_settings | ☑ Cash Management: company cash settings (automatic requests, minimum and target balance, default cash and source accounts) |

## customized_forcommon

### → Payroll
| Doctype | Status |
|---|---|
| salary_back_payment, back_payment_detail, back_payment_component, back_payment_payroll_line, salary_back_payment_settings | ☑ Payroll: salary back payment |
| bulk_additional_salary, employees_for_additional_salary | ☑ Payroll: additional salary (step 47) |
| salary_payment_distribution_request | ☑ Payroll: part of net pay in cash for an approved period, the rest on the bank transfer list (step 102) |
| component_expense_account | ☑ Manufacturing (it belonged to the workstation cost components, not Payroll): each cost component credits its share of absorbed machine time to its own account and cost centre (step 101) |
| healthcare_payment_deduction | — not rebuilt: medical items are out of scope (decided November 2026) |

### → HR
| Doctype | Status |
|---|---|
| children_information, ethnicity, qualification, education_program, institution | ☑ HR: personal records with children, education (authenticated) and earlier work, Fayda and pension numbers, Ethiopian addresses (step 110); `ethnicity` — not kept by decision (sensitive personal data, Proclamation 1321/2024) |
| level, employee_step | ☑ Payroll: salary scale of grades and steps, assignments placed on it, revisions and step increases, with its screen (step 104) |
| bulk_employee_promotion, bulk_promotion_employee, promotion_applicant, promotion_test, promotion_test_criteria, promotion_test_employees, promotion_test_rank | ☑ HR: promotions of one or many employees onto a higher grade, pay never lower, with letters (step 105); internal vacancies with applications, weighted tests, ranking and award (step 106) |
| bulk_employee_transfer | ☑ HR: transfers of one or many employees to another department or location, salary costs to another cost centre, with letters (step 105) |
| internal_vacancy_applicant, applicant_test_result, interview_criteria_score | ◐ HR: internal vacancy applicants scored on criteria (step 106); test results of external job applicants come with recruitment |
| succession_planning_details, talent_management, talent_planning | ☐ |
| employee_separation_reason, separation_reason, employee_severance_amount | ☑ HR: separations with the reason and severance under Labour Proclamation 1156/2019, leave pay and advances (step 89) |
| clearance, clearance_table, clearance_template, clearance_template_table | ☑ HR: clearance by department from templates, needed to complete a separation (step 89) |
| attendance_collection, attendance_collection_log, bulk_employe_checkin, bulk_employee_checkin_list, employee_checkin_list | ☑ HR: device logs imported, punches by hand for many employees, days read (late, half day, missing punch, absent, extra hours by Art. 68 kind), absences recorded for payroll (step 108); extra hours into a Payroll overtime sheet in one click, split into day and night (step 118) |
| leave_allocation_auto_increment, leave_auto_increment_employees, leave_plan | ☑ HR: the yearly increase by service is built into the annual allocation (16 days + 1 per 2 years, Art. 77); leave plans in one or two parts, approved and applied for, and leave postponed over two years lapsing (step 107) |
| self_appraisal, area_of_improvement, disciplinary_action, disciplinary_action_type | ☑ HR: disciplinary actions with the 30-working-day limit on dismissal and unpaid suspensions in payment days (step 91); appraisals with self assessment, review and areas of improvement (step 92) |
| training_plan, department_for_training_plan, employee_for_training_plan, training_address, training_assessment_template, training_assessment_template_criteria, training_assessment_response, training_assessment_response_criteria, training_commitment, training_evaluation, training_evaluation_template, training_event_attendance, training_event_total_present_days, training_impact_assessment, training_impact_assessment_employee, training_impact_assessment_report, training_impact_assessment_report_result, training_report, training_result_template, student_report | ☑ HR: annual training plan by Ethiopian month with trainees by sex, trainings with attendance, results, certificates, trainee rating and impact assessment, education commitments repaid in proportion with guarantor, witnesses and printed agreement (step 109); `student_report` (school reports of sponsored students) not carried over |
| employee_per_diem_and_expense_request, per_diem_breakdown, per_diem_component, per_diem_default_account, per_diem_expense_category, per_diem_expense_line, employee_grade_per_diem_component, employee_grade_expense_limit | ☑ HR: per diem grades, per diem and expense claims with approval and payment to the ledger (step 86); components with days provided free and trip rules, percentage of salary, expense categories with their account and monthly limit per grade, payment with salary through Payroll (step 119) |
| employee_advance_auto_repayment_dates, employee_advance_clearance, advance_recovery_detail | ☑ HR: employee advances accounted for by claims, cash returned, deduction from salary through a payroll loan (step 87), or supplier invoices paid out of them (step 88) |
| healthcare_payment_request | — not rebuilt: medical items are out of scope (decided November 2026) |
| knowledge_management, knowledge_details, knowledge_distribution_methods | ☐ |
| house | ☐ |
| organizational_issue | ☐ |

### → Accounting
| Doctype | Status |
|---|---|
| vat_closing | ☑ Accounting: monthly VAT closing with credit carried forward, payment to the MoR and the VAT lock (step 79) |
| bank_reconciliation_reversal_log | ☑ Accounting: unmatching a bank reconciliation needs a reason and is logged (statement line, vouchers, matched by, undone by), refused in a closed month (step 103) |
| cif_value_accounts | ☑ Buying: CIF value (FOB, freight, insurance) on the LC, the customs base (step 93) |
| lc_master, lc_journal_entry_table, lc_payment_entry_table, lc_purchase_invoice_table, lc_purchase_order_table, lc_purchase_receipt_table | ☑ Buying: import LCs with costs posted to Goods in Transit, taxes and margin, closed into the goods' value by a landed cost (step 93) |
| purchase_invoice_employee_advance | ☑ Accounting: a purchase invoice paid out of an employee's advance, from 1400, recorded on the advance in HR (step 88) |

### → Stock / Buying
| Doctype | Status |
|---|---|
| material_request_type | ☑ Stock: material requests of type issue, transfer or purchase, with approval (step 80) |
| material_receipt_for_transfer, material_receipt_for_transfer_items | ☑ Stock: transfers through a transit warehouse, received by a transfer receipt with received and rejected quantities and reasons, damaged goods to a rejects store and missing goods written off or claimed (step 96) |
| transport_order, transport_order_item, transport_order_warehouse_change, warehouse_distance | ☑ Buying: transport orders priced per quintal per km over kept route distances, weight on arrival, destination changes with the reason logged, delivered and linked to the transporter's bill (step 97) |
| item_specification_template, item_specification_template_criteria, item_status | ☑ Buying: one standard specification per item (components, recommended spec, merit points) that fills a tender's criteria (step 98); item_status: the rejection reasons on transfer receipts (step 96) |
| item_supply, supply_items | ☑ Stock: annual supply plans per department and fiscal year, with estimated value, measured against the department's approved material requests, over-plan and unplanned items shown (step 99) |
| tender_bidding_settings, tender_specification, tender_specification_committee_member, tender_specification_criteria | ☑ Buying: tenders with criteria, committee, weights, minimum score and one or two envelopes (step 94); bid types (technical, technical and commercial, commercial) and the bid document bought before bidding (step 95) |
| supplier_specification_score, supplier_specification_score_detail, supplier_specification_score_item | ☑ Buying: bids scored by the committee, ranked on combined score, awarded as a purchase order (step 94); per-item qualification and awards still to come |
| warranty_request, warranty_wintess, witness_employee_detail | ☑ HR: employee guarantees, a guarantor of full age with collateral and witnesses for an employee, or a guarantee an employee gives others (at most two), settled when the employee leaves (step 100) |

### → Manufacturing
| Doctype | Status |
|---|---|
| workstation_detail, workstation_operating_component, cost_components | ☑ Manufacturing: workstations with cost components (step 70) |
| maintenance_request, maintenance_department, maintenance_employee, maintenance_material_table | ☑ Manufacturing: maintenance requests, departments, technicians' hours, spare parts (step 73) |
| Override: job-card time for parallel workstations (`overrides/workorder.py`) | ☑ Manufacturing: job cards per machine with the full time per unit (step 71, regression tested) |

### → Assets
| Doctype | Status |
|---|---|
| asset_disposal, disposal_method, sub_asset | ☑ Assets: register with parent assets, disposal by sale, scrap, donation or write-off with the gain or loss (step 81) |
| asset_borrowing | ☑ Assets: loans to sister companies or outside parties, the asset staying on the owner's books; plus moves between locations and custodians with history (step 85) |
| collateral_type | ☑ HR: collateral types of employee guarantees (step 100) |

### → Projects
| Doctype | Status |
|---|---|
| project_advance_payment, project_advance_payment_history, project_advance_payment_term, project_advance_payment_terms, project_advance_progress_payment, project_advance_rebate, project_advance_accounts, project_advance_contract_additions, project_advance_settings | — not rebuilt by decision |

### → Selling (property sales, FHC)
| Doctype | Status |
|---|---|
| agreement, agreement_item, agreement_witness | — not rebuilt by decision |
| FHC property sales custom fields (branch `sw-fhc`) | — not rebuilt by decision |

### → Platform
| Doctype | Status |
|---|---|
| branch_office | ☑ HR: branch offices per company with address and phone; work locations of jobs, transfers and vacancies chosen from them; staff counted per branch (step 120) |
| user_company_assignment, max_user_restriction | ☑ Core: each user's companies (built with users); limit of active users per company set in the deployment's configuration, checked on invite, grant, link to an employee and reactivation, shown on Users (step 120) |
| brand_theme app (Branding Settings, workspace order, login, spinner) | — not rebuilt by decision |

Also review the custom fields, client scripts, server scripts and overrides in each app (not
only doctypes) before the module's phase starts.
