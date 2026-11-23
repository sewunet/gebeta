# Demo data

`src/Tools/Gebeta.Demo` loads one demonstration company into a Gebeta database, **through the API itself** (in-process), so
every rule, number series, VAT and withholding calculation and check applies exactly as when a person enters the data.

```bash
dotnet run --project src/Tools/Gebeta.Demo -- "Host=localhost;Database=gebeta;Username=gebeta;Password=…"
# or: GEBETA_DEMO_DB="Host=…" dotnet run --project src/Tools/Gebeta.Demo
```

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
| Core | Company with TIN, VAT and trade licence numbers; cost centres (mill, pasta plant, head office, sales); 9 items (wheat, flour, pasta, bran, packaging, spares, a transport service); 5 suppliers and 5 customers with TINs and credit limits; Eid al-Adha and Mawlid 2027 as announced holidays (demo dates: correct them when announced) |
| Accounting | Chart of accounts; opening balances on 7 July 2026; CBE and Awash bank accounts; 13 supplier invoices (wheat, packaging, spares, electricity, rent) and 5 sales invoices with 15% VAT and 3% withholding where the customer withholds; payments, some partial and one invoice unpaid and overdue; rent as a recurring invoice by Ethiopian month (Hidar's left as a draft); monthly bank charges; the FY 2019 budget with the mill's electricity by month |
| Buying | A blanket agreement for wheat with a farmers' cooperative union; 4 purchase orders: completed, part received and not billed |
| Stock | Raw material, finished goods and spare parts stores; receipts against orders; a landed cost (freight) on spare parts; deliveries against sales orders; reorder levels |
| Selling | 6 sales orders: completed, part delivered, and one not yet delivered |
| Assets | Categories (buildings, plant, vehicles, computers) with their income tax class; a register of 7 assets behind the opening 22,000,000 on 1500 and 6,621,666.67 depreciation on 1590 (the mill's main motor as a sub-asset of the line); depreciation posted Hamle–Tikimt 2019 (Hidar still to post); the fully depreciated 2018 pickup sold in Tikimt at a gain |
| Material requests | V-belts for maintenance, approved and half issued; bearings at reorder level, approved and waiting for the buyer; cartons for the pasta plant awaiting approval |
| VAT | Hamle–Tikimt 2019 closed in order; months with VAT to pay paid to the Ministry of Revenue with receipt numbers, Tikimt's due by the end of Hidar |
| Manufacturing | Roller mill, pasta press and two-machine packing line with hourly costs (electricity at 1.80 birr/kWh, operators, depreciation); BOMs for flour (bran as by-product) and pasta; 6 completed work orders, one in process and one draft; job-card time by named operators in 10-hour shifts (so there is overtime); 2 breakdowns with labour, spare parts and downtime, a preventive plan serviced, an annual overhaul plan, and a packing machine still down |
| Cash | Factory-gate sales counter and petty cash with automatic top-up requests |
| HR | 12 employees with TINs; FY 2019 annual leave allocated; sick and annual leave approved, one application waiting; an absence and a half day |
| Payroll | Standard structure (income tax, 7% and 11% pension); bank and pension details; a Meskel allowance; payroll runs for **Meskerem** and **Tikimt 2019** submitted; Tikimt's overtime (Proclamation 1156/2019 rates) and packers' piece work from job cards; a salary advance from Hidar |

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
