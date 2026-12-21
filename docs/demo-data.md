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
