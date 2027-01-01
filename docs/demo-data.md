# Demo data

`src/Tools/Gebeta.Demo` loads one demonstration company into a Gebeta database, **through the API itself** (in-process), so
every rule, number series, VAT and withholding calculation and check applies exactly as when a person enters the data.

```bash
dotnet run --project src/Tools/Gebeta.Demo -- "Host=localhost;Database=gebeta;Username=gebeta;Password=…"
# or: GEBETA_DEMO_DB="Host=…" dotnet run --project src/Tools/Gebeta.Demo
```

Add `--volume` for at least 100 records of every list a person browses (`src/Tools/Gebeta.Demo/DemoVolume.cs`): 250 more
employees on a 12-grade salary scale, 100 items, customers and suppliers, and then orders, receipts, invoices, payments,
work orders, tenders, letters of credit, transit loads, assets, maintenance, every HR and Payroll document, cash, journals
and a bank statement, about 13,000 API calls in six minutes. It prints a count for each feature and any call refused.
Setup lists (cost centres, warehouses, workstations, structures, grades) and period records (payroll runs, VAT
closings, depreciation runs) stay at their realistic sizes.

Add `--restaurant` to add only the restaurant (below) to a demo company loaded before there was one. It refuses when Mill Lounge is already there. Restaurant dates
follow the day of loading, so the reports have recent sales; a guest's request ends after three hours, like any other.

Add `--batches` to add only the batches (below) in the same way; it refuses when an item is already kept in batches.

Add `--fleet` to add only the fleet (below); it refuses when the demo fleet is already there.

Add `--letters` to add only the Documentation Office in the same way. It refuses when the company already has letters. Its dates follow the day of loading too. Set
`GEBETA_PUBLIC_URL` if the web app of the demo is not at `http://localhost:5173`: the final PDF's QR code carries that address.

It runs the migrations if the database is new, loads in about a minute (≈300 API calls), and refuses to load twice
(it looks for the company abbreviation `AFC`). Then **start the API with RabbitMQ**: stock, production and payroll
postings wait in each module's outbox (as after the ERPNext migration) and reach the general ledger when the server's
dispatchers deliver them. Sales and purchase invoices, payments, journals and opening balances are in the ledger at once.

The records are created by `gebeta.demo`, a bootstrap System Manager with no Keycloak account (it cannot sign in). Your
own System Manager sees the company straight away.

## Abay Food Complex PLC (`AFC`)

A flour and pasta factory in Adama, from the start of **fiscal year 2019 E.C.** (Hamle 1, 2018 = 8 July 2026) to
Hidar 12, 2019 (21 November 2026). All names, TINs (`0040…`) and account numbers are made up.

| Area | What is there |
| --- | --- |
| Core | Company with TIN, VAT and trade licence numbers; cost centres (mill, pasta plant, head office, sales); 9 items (wheat, flour, pasta, bran, packaging, spares, a transport service), some with other units (wheat in tonnes, flour by the quintal, pasta by the pallet); 8 suppliers and 5 customers with TINs and credit limits; Eid al-Adha and Mawlid 2027 as announced holidays (demo dates: correct them when announced) |
| Accounting | Chart of accounts; opening balances on 7 July 2026; CBE and Awash bank accounts; 13 supplier invoices (wheat, packaging, spares, electricity, rent) and 5 sales invoices with 15% VAT and 3% withholding where the customer withholds; payments, some partial and one invoice unpaid and overdue; rent as a recurring invoice by Ethiopian month (Hidar's left as a draft); monthly bank charges; the FY 2019 budget with the mill's electricity by month |
| Buying | A blanket agreement for wheat with a farmers' cooperative union; 4 purchase orders: completed, part received and not billed; two tenders: woven PP bags and pasta cartons (technical and commercial, two envelopes, 70/30, a 500-birr bid document bought by all three bidders at the cashier; the cheapest failed technically and was never price-weighed; awarded to Adama Packaging, its purchase order left as a draft) and bearings for the roller mill (one envelope, 60/40, a free bid document collected by both bidders, closed for bids, one of two bids still to score); standard specifications for the PP bag (strength, fabric weight, print) and the pasta carton (board, print) |
| Stock | Raw material, finished goods and spare parts stores; receipts against orders; a landed cost (freight) on spare parts; deliveries against sales orders; reorder levels; mechanical maintenance's approved supply plan for FY 2019 E.C. (12 bearings, 3 V-belts), the 4 belts requested already over plan |
| Stock: transit | Warehouses ADDIS (Addis Ababa sales depot), REJECTS and TRANSIT (a transit warehouse). A load of 200 flour bags and 120 pasta cartons trucked to Addis on Hidar 9, counted on Hidar 10: 4 bags torn and kept in REJECTS, 2 cartons missing and written off to 1290 Claims Receivable; a second load (150 bags, 60 cartons) dispatched Hidar 12 is still on the road. Both trucks hired from Selam Transport at 2.50 birr per quintal per km over the 99 km Adama–Addis route: the first delivered and billed (112 qt, 27,720 birr to 6450, 3% withheld), the second on the road |
| Selling | 6 sales orders: completed, part delivered, and one not yet delivered |
| Assets | Categories (buildings, plant, vehicles, computers) with their income tax class; a register of 7 assets behind the opening 22,000,000 on 1500 and 6,621,666.67 depreciation on 1590 (the mill's main motor as a sub-asset of the line); depreciation posted Hamle–Tikimt 2019 (Hidar still to post); the fully depreciated 2018 pickup sold in Tikimt at a gain |
| Restaurant | Mill Lounge at the factory gate: a hall and a terrace with 12 tables, kitchen and coffee stations, a menu of 9 dishes and drinks in English and Amharic, fasting dishes marked, a recipe for every dish and a store filled each week; three waiters hired with a salary; the 14 days before the day of loading, each with a closed cashier shift (about 170 bills in cash, Telebirr, CBE Birr and by card, discounts, a refund, a bill on credit, one with the buyer's TIN, cancelled and burnt dishes, a drawer 20 birr short); today an open shift with an order at a table the kitchen has begun, one to take away with packaging, a bill paid with Telebirr, and a guest's order from the QR code on table 5 waiting for a waiter |
| Documentation Office | 5 departments with managers; 12 letters that came in over the last weeks, in every stage: 3 overdue (one already reminded), one confidential, one returned and sent elsewhere, one cancelled; 6 letters and an internal memo written by the departments: one signed and stamped in Gebeta with its final PDF, others sent on paper, numbered, waiting for a number, in approval and a draft. The stamp is a drawing that says SAMPLE and the signature is a scribble. The six people (`demo.hana` and others) have no Keycloak account, so nobody can sign in as them |
| Batches | Turned on last, as a company would once its stock is there: pasta in the finished goods store in two production lots (P-2018-312 expires in 18 days, P-2019-041 in 320), the rest still "no batch"; the lounge's milk with batch HD-1209 two days past its date, 4 l of it written off and the rest still to go, and a fresh delivery HD-1221 with a 7-day shelf life. Dates follow the day of loading |
| Fleet | The Isuzu FSR truck of the asset register (AFC-V-002), a 2024 Hilux bought after the old pickup was sold, the general manager's Land Cruiser and the staff minibus, each with a default driver; four drivers, Yared Girma's licence renewing in 12 days; bolo and third-party insurance on every vehicle (the pickup's insurance renews in 9 days, the minibus's bolo ran out 3 days ago), comprehensive cover on the truck and the Land Cruiser, the truck's operating licence; four weeks of fuel in cash and on TotalEnergies coupons, and a draft fill without its receipt; the truck's 60,000 km service at Moenco on account, a puncture and the minibus's brakes; trips to the Addis depot and Bishoftu back, the truck out to Hawassa now, and a trip to Dire Dawa waiting for approval; fills with the times on their receipts; a 200-litre monthly quota on the Land Cruiser and 150 on the Hilux; the truck rear-ended at Mojo with its Nyala claim lodged, a 1,000-birr fine Yared pays back, and a windscreen claim settled by Awash and closed. No trackers, as the demo has no GPS server. Dates follow the day of loading |
| Material requests | V-belts for maintenance, approved and half issued; bearings at reorder level, approved and waiting for the buyer; cartons for the pasta plant awaiting approval |
| VAT | Hamle–Tikimt 2019 closed in order; months with VAT to pay paid to the Ministry of Revenue with receipt numbers, Tikimt's due by the end of Hidar |
| Manufacturing | Roller mill, pasta press and two-machine packing line with hourly costs (electricity at 1.80 birr/kWh, operators, depreciation; the electricity absorbed is credited back to Utilities and the mill's depreciation to Depreciation, on the line's cost centre); BOMs for flour (bran as by-product) and pasta; 6 completed work orders, one in process and one draft; job-card time by named operators in 10-hour shifts (so there is overtime); 2 breakdowns with labour, spare parts and downtime, a preventive plan serviced, an annual overhaul plan, and a packing machine still down |
| Cash | Factory-gate sales counter and petty cash with automatic top-up requests |
| HR | 12 employees with TINs; FY 2019 annual leave allocated; sick and annual leave approved, one application waiting; an absence and a half day; a guarantor with a house as collateral for the sales cashier, and a bank loan guarantee Samuel gives for his brother |
| Payroll | Standard structure (income tax, 7% and 11% pension); bank and pension details; a Meskel allowance; payroll runs for **Meskerem** and **Tikimt 2019** submitted; Tikimt's overtime (Proclamation 1156/2019 rates) and packers' piece work from job cards; a salary advance from Hidar; Dawit takes 3,000 of his net pay in cash from Tikimt, the rest to his bank account |

`tests/Gebeta.Api.Tests/DemoDataTests.cs` loads it in every API test run, so a change to the API that breaks the loader
fails the build.

## Next to a running installation

To keep the demo apart from real data, load it into its own database in the same PostgreSQL, and deliver its postings
through its own RabbitMQ virtual host, so no demo event can reach the real installation's consumers:

```bash
docker compose -f deploy/docker-compose.yml exec postgres psql -U gebeta -d postgres -c "create database gebeta_demo"
docker compose -f deploy/docker-compose.yml exec rabbitmq rabbitmqctl add_vhost gebeta_demo
docker compose -f deploy/docker-compose.yml exec rabbitmq rabbitmqctl set_permissions -p gebeta_demo gebeta ".*" ".*" ".*"
GEBETA_DEMO_DB="Host=localhost;Port=5434;Database=gebeta_demo;Username=gebeta;Password=…" dotnet run --project src/Tools/Gebeta.Demo
ConnectionStrings__Main="Host=localhost;Port=5434;Database=gebeta_demo;Username=gebeta;Password=…" \
  RabbitMq__VirtualHost=gebeta_demo RabbitMq__Password=… dotnet run --project src/Gebeta.Api   # delivers the postings; serves the demo
```

Before the fix that came with this note, a brand-new virtual host lost the first events: the outbox published before
Accounting had declared its queue, and RabbitMQ dropped them as unroutable. The dispatchers now declare every module's
queue before publishing (`RabbitMqConnection.EnsureTopologyAsync`; `FreshBrokerTests`).

## The SACCO and MFI demo

One Gebeta serving two institutions (docs/institutions.md), each with its own databases and Keycloak realm. Both names are made up:

| Institution | Key and realm | Sign in as | What is in it |
|---|---|---|---|
| Selam Teachers' Savings and Credit Cooperative Society Ltd. (STS, a cooperative) | `sacco` | `sacco.admin` | Head office in Arada and the Yeka service centre; 36 members (teachers at three schools); a general-purpose loan (12%, declining balance, 25% of the loan in compulsory savings and one guarantor) and an emergency loan (10% flat); 6 staff (manager, accountant, two loan officers, two tellers); 3 assets; 3 letters (the city cooperative agency's audit, the sub-city education office on salary deductions, the bank on signatories) |
| Kidan Microfinance Institution S.C. (KMF, a share company) | `mfi` | `mfi.admin` | Head office and four branches (Adama, Hawassa, Shashemene, Batu); 60 clients, most of them women traders in groups; a group loan (20% flat) and a small-business loan (18%, declining balance); 10 staff; a 10-million wholesale borrowing; 5 assets; 4 letters (the National Bank's quarterly report, 7 days late); four loan officers' motorcycles with insurance (one renewing in five days) and fuel |

The members are kept in Savings and Loans ([modules/savings-and-loans.md](modules/savings-and-loans.md)). Their accounts
were taken on at Hamle 1, 2018 E.C. (8 July 2026), with what each had saved as a first deposit. Since then:

- the monthly compulsory saving: deducted from salaries at the SACCO, paid at the group meeting at the MFI;
- voluntary deposits and withdrawals, and one teller's mistake cancelled and entered again;
- loans paid out from Hamle to Hidar, each with the next member as guarantor. Each was appraised on the member's income
  (a third of it to the instalment, rent for some; a few teachers' loans cut to what their salary repays), approved, with
  the credit committee's minute from 100,000 birr at the SACCO and 50,000 at the MFI, and paid out the day after its
  agreement was signed. The demo signs in as one administrator, so its settings let the same person approve what they
  entered or appraised; a real institution keeps that rule on and gives appraisal and approval to different staff. Every
  member has their particulars recorded and has been a member long enough (6 months for the general and small-business
  loans, 3 for the emergency and group loans); the SACCO's members hold their ten shares; no member is late on another
  loan and none has more than two at once;
- repayments on each due date up to the day the demo is loaded. Some members pay twelve days late, some stopped after the
  first instalment, some missed the last two, and some repaid early in full;
- one loan cancelled and applied for again under a new number, one application rejected for asking more than the savings
  cover and applied for again for less, one appraised application waiting for the decision, and one approved loan
  waiting for its signed agreement and payout;
- collections follow-up on the loans behind: a call not answered with a visit due today, a promise to pay made at a visit
  and broken, the employer (SACCO) or the guarantor (MFI) asked to help with a promise still to come, and the newest left
  for the loan officer to pick up;
- interest on savings for Hamle to Meskerem, less 5% tax;
- the provision for loan losses on the loan classes; at the MFI, the board writes off the loan longest in arrears, and
  the guarantor has since paid 15% of it (a recovery);
- at the SACCO, the share register taken on: 32,000 shares of 100 birr (the 3,200,000 of share capital), at least 10 each,
  and two members buying 50 more in Tikimt;
- at the MFI, the group loan's penalty of 36.5% a year after three days of grace (the late payers pay it), market traders
  who repay their group loan weekly, one loan rescheduled over six months after the flood at the market, and two fixed
  deposits for a year, one broken early and moved to the client's voluntary savings;
- the morning's text-message reminders, in Amharic or English as set on each member (kept as not sent without a gateway).

The opening balances are cash, the bank, fixed assets, borrowings and equity; the SACCO's share capital comes in with the
share register against 3900, which is zero once it is in. The loan portfolio and the savings come only
from the members' accounts, so the ledger agrees with them. Every movement reaches the ledger at the member's branch once
the API delivers the postings, as do payroll for Meskerem, Tikimt and Hidar 2019 and depreciation from Hamle to Hidar. Rent
by branch is posted as journals.

```bash
deploy/institutions-demo.sh setup   # databases gebeta_sacco and gebeta_mfi, the demo data, realms and users, a RabbitMQ virtual host
deploy/institutions-demo.sh api     # the API for both on :5091, with only the modules they use
deploy/institutions-demo.sh web     # the web app on :5174
```

Open `http://localhost:5174/`: it asks which institution, with both listed (`SignIn:ListInstitutions`), or go straight in
with `?institution=sacco` or `?institution=mfi`. The password is `GEBETA_DEV_PASSWORD` from `deploy/.env`. "Switch
institution" in the user menu signs out and asks again. Setup can be run again: it skips what is there. The script loads into
the compose PostgreSQL on the port it is published on, whatever `POSTGRES_PORT` says. The realms come from
`deploy/keycloak/demo/`, not `deploy/keycloak/import/`, so a real installation never imports them.

`tests/Gebeta.Api.Tests/DemoInstitutionTests.cs` loads both in every API test run.
