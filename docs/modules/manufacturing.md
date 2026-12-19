# Manufacturing module

Runs alone on Core; Stock and Accounting make it much richer (see below).

> **Built so far** (step 70, `src/Modules/Manufacturing`, schema `manufacturing`):
> - **Workstations** (`/api/manufacturing/workstations`): code, name, number of parallel machines, and an hourly
>   rate per machine built from **cost components**, each a quantity per hour × a rate (electricity as kWh an hour
>   at the EEU industrial tariff, operators × their hourly cost, depreciation, maintenance, fuel). This replaces the
>   custom `workstation_detail` / `workstation_operating_component` / `cost_components`.
> - **Bills of materials** (`/api/manufacturing/boms`): for a quantity of an item (e.g. 10 quintals of sugar):
>   materials, operations (minutes on a workstation), and **by-products and scrap** (molasses, bagasse, filter cake)
>   whose value is credited against the main product: the by-product method a sugar factory uses. Draft → submitted
>   (locked) → inactive; a change is a **new version** (`BOM-<item>-<nnn>`), and the item's first submitted BOM is its
>   default.
> - **Cost roll-up**, multi-level: a material with a default BOM of its own is costed by it; otherwise by its current
>   **valuation in stock** (Stock provides `IItemCostLookup`; without Stock none), and only then by the estimate on the
>   line. Total = materials + operations − by-products and scrap; shown per unit. A BOM that, through its materials'
>   BOMs, contains itself cannot be submitted.
> - Permissions `manufacturing.workstations.read/manage`, `manufacturing.boms.read/manage/submit`; a **Production
>   Officer** role. Web: a Manufacturing group with Bills of materials (list, create, page with the cost breakdown,
>   edit drafts) and Workstations. English and Amharic texts; not opened in a browser by the author.
>
> **Work orders and job cards** (step 71): a work order (`WO-<FY>-#####`, `/api/manufacturing/work-orders`) is made
> from a submitted BOM (or the item's default) for a quantity and a planned start, and keeps that BOM version, its
> materials scaled to the quantity with their estimated rates, and the plan cost. Submitting creates **job cards**
> (`JC-<FY>-#####`, `/api/manufacturing/job-cards`): one per operation and **per machine** of its workstation, the
> quantity shared among the machines and each card's time = time per unit × its own quantity (`JobCardPlan`; the
> regression test for the old double division is `WorkOrderTests` and `WorkOrderApiTests`). Time is logged on a card
> per shift (an employee from Core, or a name for a contractor; no overlaps for one operator; never more finished
> than the card is for); the card completes when its quantity is done. Until Stock is connected, the order records
> what was made (never beyond the order) and the materials used. Stop, resume, close (short) and cancel (only with
> nothing recorded; the cards are cancelled too). The order shows plan against actual: materials used × rate, and
> machine minutes × the workstation's hourly rate. Permissions `manufacturing.work-orders.read/manage/submit`,
> `manufacturing.job-cards.read/log`; a **Machine Operator** role. Web: Work orders (list, new, page) and Job cards
> (the shop floor, with Log time).
>
> **With Stock and Accounting** (step 72): work in progress is an account (1350), not a warehouse.
> - **Issue materials** (`POST /work-orders/{id}/issue`): an ordinary stock **issue** naming the work order, valued by
>   Stock (FIFO or moving average) with 1350 as its counter account: Dr 1350 / Cr 1300. Stock refusing (not enough in
>   the warehouse) leaves no draft behind.
> - **Operating cost**: before each receipt and on closing, the job cards' machine time × the workstations' hourly
>   rates not yet absorbed is journalled by Manufacturing (`ManufacturingJournalRequested`, source *Manufacturing*):
>   Dr 1350 / Cr 5200 Manufacturing Overhead Absorbed.
> - **Receive production** (`POST /work-orders/{id}/receive`): an ordinary stock **receipt** with 1350 as counter. The
>   quantity takes its share of the order's work in progress by quantity still to make (the last of the order takes
>   all that is left); its by-products come out at their BOM rates (molasses), the main product takes the rest, so
>   sugar = materials + operating cost − molasses.
> - **Variance**: when the order completes or is closed short, its figures are brought to what Stock says its entries
>   are worth now (an earlier movement may have repriced the materials) and what is left in 1350 for the order is
>   journalled to 5300 Production Variance. Accounting adds 1350, 5200 and 5300 to the chart.
> - With Stock installed, the order's own "record production" and "materials used" are refused; without Stock they
>   remain, and no journals are made.
> - `ProductionStockTests` follows sugar through the general ledger: 1350 back to zero, 5200 and 5300 as expected.
>
> **Absorbed cost by account** (step 101, replaces `component_expense_account`): each cost component of a workstation
> may name the account its share of absorbed machine time is credited to, and a cost centre (`accountCode`,
> `costCenterId` on the component; the cost centre must be an active one of the company). Electricity credited back to
> 6300 Utilities on the mill's cost centre leaves the period's electricity expense net of what went into stock, so the
> remainder is the under- or over-absorption per cost. A component without an account goes to 5200 as before. A job
> card's cost (minutes × hour rate, rounded as a whole) is shared over the accounts by cost per hour, the largest share
> taking the cent; the work order keeps what each account has absorbed on its movements (`Overhead` movements carry the
> account and cost centre), so a later absorption journals only the difference per account: Dr 1350 / Cr each account.
> The account code is not checked against the chart when the workstation is saved (as for asset categories); an
> unknown code fails when Accounting posts the journal.
>
> **Not built:** a WIP warehouse (stock in process is not counted); reserving materials for an order; issuing with
> batch or serial numbers; additional costs on the manufacture (freight into the factory); cancelling a receipt from
> the order (cancel the stock entry in Stock, then the order no longer agrees). **VERIFY** with the factory's
> accountant: accounts 1350/5200/5300, and valuing molasses at a fixed rate rather than by net realisable value.
>
> **Maintenance** (step 73; replaces the custom maintenance_request, maintenance_department, maintenance_employee and
> maintenance_material_table): a **maintenance request** (`MR-<FY>-#####`, `/api/manufacturing/maintenance`) for a
> machine (a workstation, or named), of a type (**breakdown** during the crushing season, **preventive**, the
> **off-crop overhaul** in the rainy season, improvement) and a priority, for a **maintenance department**
> (mechanical, electrical, instrumentation…; `/api/manufacturing/maintenance-departments`). Operators raise it
> (`manufacturing.maintenance.request`, given to the Machine Operator role); a Maintenance Supervisor
> (`manufacturing.maintenance.create`, `.edit`, `.cancel`) logs technicians' hours (employees, at most 24 a day each), uses **spare
> parts** (with Stock, a stock issue from the store at its value to **6500 Repairs and Maintenance**, the request's
> number as reference; without Stock, quantities only) and completes it. **Downtime** runs from when the machine
> stopped to when it ran again (stored in UTC, shown in Addis Ababa time). Open requests list the most urgent first.
>
> **Preventive maintenance plans** (step 75, `/api/manufacturing/maintenance-plans`): a plan for a machine with the
> work to do, due every N days, every N **running hours** (the time logged on its workstation's job cards since the
> count started), or whichever comes first; the off-crop overhaul is a plan every 365 days. Due plans come first with
> their progress; **Raise due requests** makes one maintenance request per due plan (one open request per plan at a
> time), and completing that request restarts the count from when it was completed.
>
> **Downtime report** (step 77, `GET /api/manufacturing/reports/downtime?companyId&from&to`, at most a year): per
> machine (workstation, or the equipment named on requests), the stops from maintenance requests clipped to the period,
> **breakdown** hours apart from **planned** ones (preventive, overhaul, improvement); a machine not running again is
> counted to the end of the period and flagged. With job-card **running hours**: MTTR (breakdown hours per breakdown),
> MTBF (running hours per breakdown) and availability (running ÷ running + breakdown hours; planned stops do not count
> against it). Labour hours and spare-parts value of requests dated in the period. The screen offers the Ethiopian month
> and the fiscal year (Hamle 1 – Sene 30); the crushing season is chosen by its dates.
>
> **Not built:** plans raising requests by themselves on a schedule (they are raised from the list); running hours
> from a machine counter rather than job-card time; a named crushing season per company; lost production (tonnes not
> crushed) per stop; labour cost on the request (technicians are paid through
> payroll, so their hours are not costed twice); linking to Assets (Phase 6).
>
> **Overtime from job cards** (step 74): Manufacturing provides employees' job-card time to Payroll, which works out
> overtime at the Proclamation's rates (docs/modules/payroll.md, "Overtime").
>
> **Piece work** (step 76): Payroll pays per unit from job-card completed quantities that name an employee (see
> docs/modules/payroll.md).
> **VERIFY** with the factory: units (quintal, tonne), the by-products it values (molasses, bagasse used as fuel)
> and at what rate, and its workstation list.

## Standalone and plugged in

**Alone** (on Core): BOMs, work orders, job cards, workstations (including parallel
workstations), capacity planning, maintenance. Materials are recorded as quantities on the work
order (planned vs. used), and costs are estimated from the standard cost on the item.

**When plugged in with:**

| Module | Adds |
|---|---|
| Stock | Real material reservation, transfers to WIP, consumption and finished goods entries; actual costing from stock valuation (`IStockService`, `IItemValuation`) |
| Accounting | WIP, operating cost absorption and variance journals posted automatically |
| HR | Operators picked from employees; time logs per employee |
| Payroll | Piece-rate and overtime earnings from job-card time logs |

## Scope

| Area | Contents |
|---|---|
| Masters | BOM (multi-level, operations, scrap, by-products), workstation, workstation operating cost components (current custom), routing |
| Documents | Production Plan, Work Order, Job Card, Stock Entry (material transfer, manufacture), Maintenance Request (current custom) |
| Costing | Raw materials + operating cost + overhead → finished goods valuation |
| Reports | Production analytics, work order summary, BOM cost comparison, workstation load |

## BOM

- Tree of items with quantities per unit of output; operations with workstation and time.
- Cost roll-up from the current valuation rate, last purchase rate or a price list.
- Versioned: a work order keeps the BOM version it was created with.

## Work order flow

```
Work Order (submitted)
  → reserve materials
  → Material Transfer to WIP warehouse      (stock: store → WIP)
  → Job Cards per operation (time logs)
  → Manufacture entry                       (stock: WIP → finished goods, scrap)
       finished goods value = materials consumed + operating cost (from job cards) + additional costs
  → close (variance posted to GL)
```

## Job cards and workstations

- One job card per operation, with time logs per employee and workstation.
- **Parallel workstations** (current customisation in `customized_forcommon`): an operation can run
  on several machines of the same type at once. Each job card gets the full operation time per
  unit; time must **not** be divided again by the number of machines when job cards are created.
  (This was a real bug, fixed in the current system in commit `b510d57`; keep a test for it.)
- Workstation operating cost is built from components (electricity, labour, depreciation) per hour.

## Tests that must exist

- Multi-level BOM cost roll-up.
- Manufacture entry valuation = materials + operating cost, and GL matches.
- Parallel workstation job-card times (regression for the bug above).
