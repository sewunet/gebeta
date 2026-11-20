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
> **Next:** Stock and Accounting (material transfer to WIP, the manufacture entry, WIP and variance journals), then
> maintenance requests; piece-rate and overtime from job-card time in Payroll (Labour Proclamation 1156/2019).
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
