# Sugar module

> **Built so far** (steps 1 to 4 and the estate step, `src/Modules/Sugar`, schema `sugar`): the **cane estate and
> harvest**, **outgrowers**, the **crushing season and production**, **sugar sales and allocation**, and the **estate
> planning, machinery, irrigation and field observations** taken over from `esig_agriculture`.
> Campaign years, farm sections, varieties, the field operations catalogue and estate machines. Fields and their
> crops (plant cane, then ratoon after ratoon). Field job cards: an operation on a field, with machine hours, fuel,
> labour and materials, costed. Weighbridge tickets for the cane harvested from each field. Yield per hectare and
> cost per hectare and per tonne, for each crop and campaign. Runs on Core alone. With Stock installed, materials on
> a job card are issued from a warehouse. Outgrowers and cooperatives, their plots, cane prices with a pol premium,
> services charged back, advances, cane payment runs with the levy and withholding, and grower statements; with
> Accounting installed, these post to the ledger. Crushing seasons with their plan, the mill's products, daily mill
> reports (cane, yard, hours, stoppages, laboratory, sugar and by-products made; received into Stock at standard cost)
> and the season to date. Sugar allocations to buyers for a period, loading orders paid in full (CPO, transfer or cash)
> before they are submitted, a paid sales invoice and its credit note made in Accounting, gate passes that let each truck
> out and take the bags out of Stock, and the sales by buyer, region and channel. Operation procedures that plan a
> crop's operations and cost, machine rates per operation and implement, machine down time, the canal register,
> irrigation rounds and the dry list, field observations (yield samples, growth, weather, soil moisture, smut), and the
> plantation card, machinery, irrigation and observation reports.

The module is for a sugar estate and factory such as those of the Ethiopian Sugar Industry Group (ESIG): it grows its
own cane on irrigated fields, buys cane from outgrowers, crushes it in a season of about seven months, and sells the
sugar under an allocation. Everything else the factory does (payroll for thousands of seasonal workers, stock,
maintenance, fixed assets, accounting) stays in the modules that already do it.

**Source.** ESIG runs ERPNext with the app `esig_agriculture` (71 doctypes, `/home/sewunet/sugar/apps/esig_agriculture`).
Its backup of 2 July 2026 shows what is used: 166 fields, 199 field stages, 657 field operation job cards with 776 time
logs and 522 machine usage records, 154 operation procedures, 113 canals, 59 irrigation books. Cane transport trips
(26) and weighbridge entries (20) were only started. That app covers only the estate: it has nothing for outgrowers,
the mill or sugar sales. Gebeta keeps what is used, joins what ERPNext spread over several doctypes (field
registration, crop information, field history card and field stage are one field with its crops here; job card, machine
usage and FO time log are one job card), and leaves the rest for a later step or out (see "Not taken over").

## How it connects

The module follows [plugin-architecture.md](../plugin-architecture.md): it references only Core and other modules'
`*.Contracts`, owns the `sugar` schema, and works with every fallback.

It requires only Core. Its `Enhances` entries are `stock` and `accounting`:

- when Stock is installed, Stock serves `ISugarStock`;
- when Accounting is installed, Accounting serves `ISugarLedger` (account check, withholding rates, the VAT rate and
  invoice numbers), posts the Sugar journals, and makes the sugar sales invoices and credit notes.

Sugar sales do not need Selling: the allocation, the loading order and the gate pass are the factory's own documents, and
the invoice is made in Accounting (see section 4). Payroll comes in with a later step.

| Needs | From | Without it |
|---|---|---|
| Supervisors and drivers | Typed as text on sections, cards and tickets (a link to Core `IEmployeeDirectory` can come later) | — |
| Items for materials (fertiliser, herbicide, seed cane) | Core `IItemDirectory` | — |
| Issuing materials from a warehouse to a field | `ISugarStock` (Sugar.Contracts), provided by **Stock** | The job card records quantity and the rate typed; no stock moves |
| Growers' names, TINs and withholding status | Core `IPartyDirectory` (growers are suppliers) | — |
| Advances, cane payments and their payment posted to the ledger; account codes checked; withholding rates | `SugarJournalRequested` / `SugarJournalCancelled` and `ISugarLedger`, served by **Accounting** | Nothing is posted; every code is accepted; withholding at the Ethiopian default (3% above 10,000 birr, 30% without a TIN) |
| Machine and labour cost of the estate's own fields posted to the ledger | `SugarJournalRequested` → **Accounting** (later step) | Costs stay on the job cards and reports |
| Bagged sugar and by-products into stock | `ISugarStock.ReceiveAsync`, **Stock**: a receipt per mill report, at standard cost, crediting the materials account of the settings (production) | Quantities on the daily mill report only |
| Buyers' names, TINs and withholding status | Core `IPartyDirectory` (buyers are customers) | — |
| The paid sales invoice for a loading order, and the credit note when it is cancelled | `SugarSaleMade` / `SugarSaleCancelled`, consumed by **Accounting** | No invoice; the order and its payment are recorded in Sugar only |
| VAT on the sale | `ISugarLedger.VatPercentAsync`, **Accounting**: its VAT rate when the company is VAT-registered, otherwise 0 | 15% |
| Bags out of the store on a gate pass | `ISugarStock.IssueAsync`, **Stock**: an issue per gate pass from the product's store, debiting the cost of sales account of the settings | The gate pass records the truck and the bags; no stock moves |

Machines are the estate's own list (tractors, harvesters, grab loaders, trailers, implements). Each machine has its
asset number and plate as text, so it can be matched with Fixed assets and Fleet, but Sugar does not depend on either.

## 1. Cane estate and harvest (built)

### Setup

- **Campaign years** (`/api/sugar/campaigns`): the estate's season, such as "2018/19" (Ethiopian years). Each has a start
  and an end date. Campaigns do not overlap, and one is the current campaign. A job card or a ticket falls in the campaign
  of its date.
- **Farm sections**: the blocks fields are grouped into, with a code, a name and a supervisor.
- **Varieties**: the cane varieties grown, such as N14, B52-298 or NCo334 (the list is the estate's own).
- **Field operations**: the catalogue of work done on a field (ESIG has 155). Each one has a code, a name, the stage it
  belongs to (land preparation, planting, cultivation, irrigation, harvesting), the unit its work is counted in
  (hectare, hour, tonne or each), whether it is machine or labour work, and a standard rate per unit for planning.
- **Machines**: code, name, kind (tractor, harvester, grab loader, trailer, implement, other), plate and asset number,
  cost per engine hour and fuel litres per hour. They are used on job cards and as haulage on tickets.
- **Settings** (`PUT /api/sugar/settings`): the diesel price per litre that costs fuel on new job cards; the hours after
  burning when cane counts as stale (48 by default, 1 to 720); and `materialsAccountCode`, the account that materials
  issued from stock are charged to. Left empty it is `1350` Work in progress (`SugarAccounts.GrowingCane`): the chart of
  accounts has no account just for growing cane, so an estate that wants one creates it and gives its code here.

### Fields and crops

A **field** (`/api/sugar/fields`) has:
- a number that is unique in the company;
- its section, and its gross and net cane area in hectares. The net area cannot be more than the gross area;
- the soil type, the irrigation method (furrow, sprinkler, drip, overhead, rain-fed or other) and the canal that feeds it;
- the village, its latitude and longitude, and the supervisor.

The cane on a field is its **crop**. Each crop has:
- a cycle number: 0 for plant cane, then 1, 2, 3 and so on for each ratoon;
- the variety, the date planted or ratooned, and the area;
- the estimated yield in tonnes of cane per hectare (TCH);
- whether it is growing, being harvested, harvested or abandoned.

A field has at most one growing crop. The field's page shows the age of the crop in months, and every crop the field has
had, with its yield and cost. This takes the place of ESIG's field history card.

How a crop moves on:
- **Plant** a crop on a field with no growing crop.
- The first submitted weighbridge ticket starts the harvest.
- **Finish the harvest** when the field is cut. The harvest end date and the actual TCH are set.
- After that, either **ratoon**: the next crop starts on the same stools, with the cycle number plus one, the same variety
  and area, dated the day the harvest finished. Or leave the field fallow for replanting.
- A crop that failed (fire, flood, smut) can be **abandoned**, with a reason.

The yield figures:
- **Actual TCH** is the net cane tonnes delivered over the crop's area.
- **TCHM** is TCH over the crop's age in months at harvest. It is the figure that compares plant cane, harvested at about
  18 to 24 months, with ratoons, harvested at 12 to 16 months (**verify** these ages with the estate).

### Field job cards

A **job card** (`FJC-.FY.-#####`, a document) records one operation on one field on a date. It has the area or quantity
done, in the operation's unit, and up to three kinds of cost:

- **Machine**: the machine with the engine hour meter at the start and at the end. The hours worked are the difference,
  which cannot be more than 24 in a day. It also records the fuel in litres. Machine cost is hours × the machine's rate
  on the day the card was written. Fuel cost is litres × the estate's fuel price per litre (a setting). A machine can
  only be on one job card for the same hours: overlapping meter readings on submitted cards are refused.
- **Labour**: lines of workers. Each line has a description (a gang, an employee group or a named employee), the number
  of workers, the days or hours, and the rate per worker per day or hour. Daily labourers are paid through Payroll or
  Cash; the job card only costs them.
- **Materials**: item, quantity, rate and warehouse. With Stock installed and a warehouse given, submitting the card
  issues the items through `ISugarStock` to the materials account of the settings (by default `1350` Work in
  progress). The rate is then
  the stock valuation, and the stock entry number is kept on the line. If Stock refuses (not enough in the warehouse),
  the card is not submitted. Without Stock, the quantity and the typed rate are kept.

Submitting adds the card's cost to its crop. Cancelling takes it off again, and Stock reverses the issue.

The card has the usual life cycle: edit or delete a draft, cancel, and amend with a new number. Its crop is the field's
growing crop on the card's date, and a card cannot be written for a field with no crop, except for land preparation
operations.

### Weighbridge tickets

A **ticket** (`WBT-.FY.-#####`, a document) is one load of cane at the factory's weighbridge. It records:
- the field (and so its crop), and the date and time weighed;
- the harvest method: burnt and cut by hand, green and cut by hand, or machine harvested;
- when the field was burnt, when relevant;
- the haulage: a machine, or a plate typed for a hired truck; a trailer; and the driver;
- the **gross** and **tare** weights in kilograms. The net weight is the difference, and the gross must be more than the
  tare.

The ticket shows the hours from burning to weighing. Cane loses sucrose once burnt, so a load weighed **more than 48
hours** after burning is marked **stale** (the limit is a setting, **verify** with the factory). Stale cane counts in the
yield like any other cane.

Submitting a ticket adds its net tonnes to the crop and, if it is the first, starts the harvest. Cancelling takes them
off again. A harvested crop takes no new tickets: if a load was missed, **reopen the harvest** on the field
(`POST /api/sugar/fields/{id}/reopen-harvest`), weigh it, and finish the harvest again. This is refused once the field
has a newer crop. The only load of a harvested crop cannot be cancelled; reopen the harvest first.

### Reports

- **Yield by campaign** (`/api/sugar/reports/yield?campaignId=`): one row for each crop harvested in the campaign. Each
  row shows the field, section, variety, cycle, area, age at harvest, tonnes, TCH, TCHM, the estimated TCH and the
  difference, cost per hectare and cost per tonne. Totals by variety and by cycle (plant cane, ratoon 1, ratoon 2…).
- **Daily cane supply** (`/api/sugar/reports/cane-supply?from=&to=`): net tonnes per day, by section and harvest method,
  with the number of loads and the stale tonnes. This is the cane the mill receives.
- **Field costs** (`/api/sugar/reports/field-costs?campaignId=`): machine, fuel, labour and material cost per field and
  stage.

### Permissions

| Permission | Allows |
|---|---|
| `sugar.setup.read`, `sugar.setup.edit` | Campaigns, sections, varieties, operations, machines, the settings |
| `sugar.fields.read`, `.create`, `.edit` | Fields; planting, finishing a harvest, ratooning, abandoning |
| `sugar.job-cards.read`, `.create`, `.submit`, `.cancel` | Field job cards |
| `sugar.weighbridge.read`, `.create`, `.submit`, `.cancel` | Weighbridge tickets |
| `sugar.reports.read` | The reports |

### Not taken over (yet), from `esig_agriculture`

Checked against all 71 doctypes and 47 reports of the app, with the rows in the backup of 2 July 2026. Operation
procedures, machine rates, down time, the canal register, irrigation and field observations are taken over in the
estate step (section 5). Of that list, these stay out for now:
- machine requests (20) and mechanical cultivation requests (32: requested, executed, the area not done and why): the
  plan of a crop and its job cards already show what is due and what is done;
- the cane composition report (it needs the laboratory's juice analysis per field, which is not kept);
- an irrigation premium or charge to outgrowers.

Maintenance requests (34) go to Manufacturing's maintenance.

**Smaller, when asked for**:
- land use per field (171 lines over 10 land uses);
- the area an agrochemical was applied to, against the field (15; the job card already issues the material);
- the grab loader and its operator, and trip status (in transit, then weighed), on a ticket (20 weighbridge entries,
  26 transport trips);
- villages (30) and houses (6), kept as text on the field;
- seed cane requests (14) and the planting scheme from them;
- odd jobs (13), LPC annual and weekly plans (13), the cane burning order (1).

**Not needed**:
- unused in the backup: irrigation request, machine allocation, field problem report, herbicide spraying follow-up, the
  daily planting performance report;
- the timesheet-based additional salary, which is Payroll's additional salary;
- 16 of the 47 reports, which are empty in the app.

The field, crop, job card and weighbridge reports are covered by the field page, yield, daily cane supply and field
costs.

## 2. Outgrowers (built)

Outgrowers are farmers and cooperatives who grow cane on their own land under contract with the factory. Their cane
crosses the same weighbridge as the estate's.

### Growers and plots

- A **grower** is a Core party of the company, a supplier (or both), never a customer. Sugar keeps its own record for it:
  - the code (unique in the company), the kind (a farmer or a **cooperative**) and, for a farmer, the cooperative they
    belong to;
  - the contract number and date, the land in hectares and the village;
  - the bank and account number.

  A party can be only one grower. The name, TIN and withholding status are read again from Core every time a run is
  made, so a correction on the party shows on the next run.
- A cooperative can have a **levy per tonne**, taken from its members' cane and owed to the cooperative. A member can
  be **paid through the cooperative**, which puts the member's net pay into the cooperative's bank account. A cooperative
  cannot belong to another one, and one that has members cannot become a farmer.
- A grower's **plots** are fields with an owner (`grower_id` on the field; empty means the estate's own). The owner can
  change only while the field has no crop. Every crop, job card and ticket keeps the grower it was grown for. Planting,
  ratooning, yields and costs work as on the estate's fields, so they can be compared directly.

### Cane price

There is a price per campaign from an effective date, and a load is paid at the price in force on the day it was
weighed. Each price holds:

- birr per tonne;
- optionally a **base pol**, with a premium per point above it and a deduction per point below it;
- cutting and haulage per tonne, charged when the factory did them.

The laboratory's pol is recorded on the ticket, when it is weighed or later (*Record pol*, 1–30 %). A load with no pol
is paid at the base price. The pol cannot change once the load is paid. Prices are edited in Estate setup, and a
campaign cannot have two prices from the same date.

### Services charged back

- **Ticket.** On a grower's plot, the ticket says whether the factory cut and/or hauled the load. Each is charged per
  tonne.
- **Job card.** A job card on a grower's plot (land preparation, planting material, fertiliser and so on) is
  **charged to the grower** by default, at its full cost. Clearing the box keeps the cost with the estate.

### Advances

A **grower advance** (`GAD-` number) is cash or inputs given before the harvest, paid from a named account. It is a
document with the usual life cycle: edit and delete drafts, cancel, and amend under a new number.

- Advances are recovered from cane payments, oldest first.
- An advance that has been recovered cannot be cancelled; cancel the run that recovered it first.
- When a run's deductions are more than the grower's cane earned, the rest is **carried forward**. It becomes a
  submitted advance of the kind *Carried forward* and is recovered from the next run.

### Cane payment run

A **cane payment run** (`CPR-` number) is a document for a campaign, covering cane up to a date. Making the run (or
recalculating a draft) takes in:

- every submitted, unpaid grower ticket of the campaign weighed by that date;
- every grower job card by that date that is charged and not yet charged in a run;
- every submitted advance with a balance, dated by then.

A load with no price in force stops the run with an error that names the ticket. For each grower:

| | |
|---|---|
| Cane | Σ tonnes × price of the day |
| Quality | Σ tonnes × points above or below the base × premium or −deduction (when both the pol and the base are known) |
| Gross | cane + quality, not below zero |
| − Charges | cutting and haulage per tonne (on the loads the factory cut or hauled), plus the job cards charged |
| − Levy | tonnes × the cooperative's levy per tonne |
| − Withholding | see below |
| − Advances | recovered oldest first, up to what is left |
| Net | paid to the grower's account, or to the cooperative's when the member is paid through it |

**Withholding** follows Ethiopian practice through Accounting's settings:

- The run withholds only when the company is a designated withholding agent.
- It withholds only from a grower whose party is a business (B2B or B2G), such as a cooperative or a commercial
  farm, and only when the gross is above the goods threshold (20,000 birr).
- The rate is 3%, or 30% when the grower has no TIN.
- A smallholder farmer, recorded as a B2C party, is not withheld from.

While the run is a draft, its lines are worked out again on every recalculation. **Submitting** it:

- works the lines out again;
- marks the tickets as paid and the job cards and advances as charged in the run, so no later run takes them twice;
- creates the carried-forward advances;
- posts the journal.

A ticket or job card that has been paid cannot be cancelled until the run is cancelled. **Record payment** (the date,
the bank account and a reference) posts the payment. A run is paid once, on or after its own date.

**Cancelling** a submitted run puts everything back and reverses both journals:

- the loads and job cards become unpaid again;
- the advances it recovered are owed again;
- its carried-forward advances are cancelled. This is refused if a later run has already recovered them; cancel that
  run first.

The run prints as a cane payment sheet, with one line and a signature box per grower. Its bank list has one transfer
per account; members paid through their cooperative are added to the cooperative's transfer.

### Ledger (with Accounting)

Sugar publishes `SugarJournalRequested` and `SugarJournalCancelled`. Accounting posts and reverses them as
`JournalSource.Sugar`, one journal per source. The accounts are set in Estate setup. Each defaults to an account of
the standard chart, and every code is checked against the chart when saved and when a document is submitted.

| Event | Debit | Credit |
|---|---|---|
| Advance submitted | Grower advances (1200) | The account it was paid from |
| Run submitted | Cane purchased (1350, work in progress) for the gross; grower advances for anything carried forward | Services income (4200) for the charges; levy payable (2100); withholding payable (2400); grower advances for the advances recovered; grower payables (2100) for the net |
| Run paid | Grower payables | The bank account given |

The payable is kept in the grower payables control account, and each grower's balance is on the **grower statement**.
The statement shows:

- the advances;
- the cane delivered (tonnes);
- each run (gross less charges, levy and withholding);
- each payment;
- an opening balance, a running balance owed and the cane not yet paid.

The period can be at most 800 days. The statement does not appear on the party's statement in Accounting. Without
Accounting nothing is posted; the runs, the bank list and the statements still work.

### Permissions (step 2)

| Permission | Allows |
|---|---|
| `sugar.growers.read`, `sugar.growers.edit` | Growers and cooperatives, the statement |
| `sugar.advances.read`, `.create`, `.submit`, `.cancel` | Grower advances |
| `sugar.payments.read`, `.create`, `.submit`, `.cancel` | Cane payment runs; `.submit` also records the payment |

Cane prices and the payment accounts are part of the setup (`sugar.setup.edit`). Recording pol needs
`sugar.weighbridge.create`.

### Endpoints

- `/api/sugar/growers`: list, get, create, update; `/growers/{id}/statement?from&to`.
- `/api/sugar/prices`: create, update.
- `/api/sugar/tickets/{id}/pol`.
- `/api/sugar/advances`: CRUD, `/submit`, `/cancel`.
- `/api/sugar/payment-runs`: CRUD, `/submit`, `/cancel`, `/pay`.

## 3. Crushing season and production (built)

ESIG's app has no mill doctypes, so this step follows the design of the factory's daily mill report as kept on paper
and in spreadsheets.

### Crushing season

One a campaign (set up in Estate setup, `sugar.setup.edit`):
- the day crushing **started** and the day it **ended** (both within the campaign; an end needs a start);
- the **plan**: cane to crush (t), sugar to make (t) and days of crushing. From these: the planned **recovery**
  (sugar ÷ cane %) and **TCD** (cane ÷ days).

The dates cannot be moved so that a submitted mill report falls outside them.

### Mill products

What the mill makes: sugar by grade and bag (for example *PW50*, plantation white in 50 kg bags), molasses, bagasse,
others. Each has a kind, the kilograms in one unit (50 for a bag, 1,000 for a tonne) and a standard cost. With an
item, and a warehouse when Stock is installed, what is made is received into stock; without them it is only reported.
The item must be a stock item when there is a warehouse.

### Daily mill report

A document (`DMR-.FY.-.#####`), **one a day**, for a day within the crushing season.

| | |
|---|---|
| In the yard at the start | what the last submitted report left; typed only on the season's first report |
| Cane received | the net tonnes of the submitted weighbridge tickets of the day |
| Cane crushed, hours crushed | typed |
| Left in the yard | start + received − crushed; never below zero |
| Stoppages | hours by cause (mechanical, electrical, process, no cane, no power or steam, cleaning, other) with a remark; hours crushed + stopped ≤ 24 |
| Laboratory | pol % cane (0–30), purity (0–100), fibre % cane (0–40) |
| Made | the quantity of each product; tonnes = quantity × unit kg ÷ 1,000; the sugar cannot weigh more than the cane crushed |

The report works out **TCD** (crushed ÷ hours × 24), **time efficiency** (hours ÷ 24), **recovery** (sugar ÷ cane
%), **TC/TS** (cane ÷ sugar) and molasses and bagasse as a % of cane. The form shows them as the figures are typed,
with the cane received and the yard taken from the tickets and the day before.

**Submitting** (`sugar.mill.submit`) works out the cane received and the yard again, then receives the products that
have an item and a warehouse into stock in one receipt, at standard cost, crediting the materials account of the
settings. If the receipt fails, nothing is submitted. A report cannot be submitted while a later day is already
submitted: the days are submitted in order, so each starts from the yard the one before left.

**Cancelling** (`sugar.mill.cancel`) is from the last day back: a day cannot be cancelled while a later day is
submitted. Cancelling cancels the stock receipt. The corrected report takes a new number, as everywhere.

### Season to date

For a season (`/sugar/season`): the cane crushed and sugar made, recovery, TCD, time efficiency and TC/TS, each
against the plan; day by day with the cane and sugar to date and the planned cane to date (planned TCD × days since
crushing started); the stoppage hours by cause, ranked, with the days each occurred; and each product made.

### Permissions (step 3)

| Permission | Allows |
|---|---|
| `sugar.mill.read` | Mill reports, the season to date |
| `sugar.mill.create`, `.submit`, `.cancel` | Mill reports |

Crushing seasons and mill products are part of the setup (`sugar.setup.edit`). The season to date is also open to
`sugar.reports.read`.

### Endpoints

- `/api/sugar/products`, `/api/sugar/seasons`: create, update (listed in `/api/sugar/setup`).
- `/api/sugar/mill-reports`: CRUD, `/submit`, `/cancel`; `/mill-reports/day?companyId&date` gives the cane received,
  the yard at the start and any report already made for that day.
- `/api/sugar/reports/season/{seasonId}`.

## 4. Sugar sales and allocation (built)

Domestic sugar is sold at prices the government sets, to buyers who receive an allocation: the Ethiopian Trading
Businesses Corporation, regional distributors, consumer cooperatives and industrial users (**verify** the current
channel and price rules with ESIG). The buyer pays in full before loading, by CPO or bank transfer, and a buyer that is
a withholding agent withholds part of the price before VAT (the rate from Accounting's withholding rates, 3% by
default) and gives a withholding receipt.

The design said a loading order would become a Selling sales order and delivery. It does not: the order is paid before
anything is loaded, so there is nothing for a sales order to track, and Sugar would have had to depend on Selling. The
order makes a **paid sales invoice in Accounting** instead, and the gate passes take the bags out of **Stock**.

### Allocation

An allocation (`ALC-.FY.-.#####`) is for a period of up to 93 days (a month, or a quarter), with a title such as
*Tahsas 2019*. Each line is a buyer (a customer of the company), its channel (trading corporation, distributor, consumer
cooperative, industrial user, other), the region it goes to, the product (a mill product of step 3), the store it comes
from, the quantity and the price each before VAT. A buyer has one line per product, store and region. The store is kept
only when the product has an item and Stock is installed; it defaults to the product's own store.

Orders are taken only on a submitted allocation, within its period. Each line shows what is ordered, loaded and left. An
allocation cannot be cancelled while an order stands against it.

### Loading order

A loading order (`LO-.FY.-.#####`) is for one allocation line: the quantity, never more than what is left on the line
(orders still in draft do not hold it), and the truck and driver if known. The form shows what it comes to, from
`/loading-orders/terms`: the price, VAT at the company's rate (0 when the company is not VAT-registered), and the
withholding suggested when the buyer is a withholding agent (`IsSubjectToWithholding`) and the price before VAT is above
the threshold (3% above 20,000 birr by default).

The payment is on the order: CPO, bank transfer or cash; its number, the bank, the day paid, the amount, the account it
was deposited to (1120 by default, 1110 for cash), the amount withheld and the withholding receipt number. **It is
submitted only when the payment matches to the cent** what the buyer owes (total with VAT less withheld), paid on or
before the order date, with a reference and a deposit account; more withheld than the price, or withholding without a
receipt, is refused. Saving and submitting from the form keeps the draft when the check fails and opens it for
correcting.

On submit, `SugarSaleMade` goes to Accounting, which makes a submitted sales invoice (`SINV-`) for the buyer, paid: one
line for the product (sales account of the settings, 4100 by default, with the item when there is one), output VAT, the
withholding receivable (1260) and the receipt to the deposit account. The order shows the invoice number once it is made.

A loading order is **cancelled** only while nothing is loaded on it (cancel the gate passes first). `SugarSaleCancelled`
makes a credit note (`CN-`) for the whole invoice, with its VAT and withholding, and no refund: the buyer is in credit
for what was paid, to be refunded or used against the next order through Accounting.

Not yet: an order partly loaded cannot be closed short (the rest refunded and given back to the allocation); cancel the
remaining quantity by agreement with the buyer outside the order for now.

### Gate pass

A gate pass (`GP-.FY.-.#####`) lets one truck out: the loading order, the day (not before the order), the bags loaded,
the truck plate (upper case) and trailer, the driver and licence, and who checked it. A truck cannot take more than is
left to load on the order. On submit the bags are issued from the store through Stock (`ISugarStock.IssueAsync`, at the
stock's own cost, debiting the cost of sales account of the settings, 5000 by default), and the order's loaded quantity
goes up. Cancelling a gate pass cancels the stock issue and puts the bags back on the order. It prints for the gate, with
the storekeeper's, driver's and guard's signatures.

### Sugar sales report

For a period (`/sugar/sales`): the tonnes sold (submitted orders dated in the period), before VAT, VAT and the tonnes
loaded; each buyer, region and product with what was allocated (allocations overlapping the period), ordered and
loaded; and the totals by region and by channel.

### Permissions (step 4)

| Permission | Allows |
|---|---|
| `sugar.sales.read` | Allocations, loading orders, the sugar sales report |
| `sugar.sales.create`, `.submit`, `.cancel` | Allocations and loading orders |
| `sugar.gate-passes.read` | Gate passes (and the loading orders, to see what is left to load) |
| `sugar.gate-passes.create`, `.submit`, `.cancel` | Gate passes |

The gate is usually a different person from the sales office: a storekeeper or guard with only the gate pass rights
sees the orders but cannot change them. The sales report is also open to `sugar.reports.read`. The sales and cost of
sales accounts are in the settings (`sugar.setup.edit`).

### Endpoints

- `/api/sugar/allocations`: CRUD, `/submit`, `/cancel`.
- `/api/sugar/loading-orders`: CRUD, `/submit`, `/cancel`; `/loading-orders/terms?companyId&allocationId&lineId&qty`
  gives what is left, the price, VAT and the withholding suggested.
- `/api/sugar/gate-passes`: CRUD, `/submit`, `/cancel`.
- `/api/sugar/reports/sugar-sales?companyId&from&to`.

### Still to verify

- **Excise**: whether excise applies to sugar under Excise Tax Proclamation 1186/2020. If it does, it belongs to Selling
  and Stock as a rate per item (docs/open-work.md), and the sugar invoice would carry it.
- The channel and price rules of the current allocation, with ESIG.

## 5. Estate planning, machinery, irrigation and observations (built)

The part of `esig_agriculture` that ESIG uses and steps 1 to 4 did not have. The settings gain four figures: the hours a
machine is meant to work a day (16), the days a crop is dried off before harvest (42), and the usual age at harvest of
plant cane (18 months) and of a ratoon (12 months).

### Operation procedures and the crop plan

A procedure is the standard list of operations for a plant cane or a ratoon crop (154 in the backup). Each line has:
- an operation;
- the day it starts, counted from planting or the start of the ratoon (negative for land preparation before it);
- the days it takes;
- its passes a hectare (a quantity a hectare for work not counted in hectares);
- its cost a hectare.

A crop is planned from a procedure when it is planted or ratooned, or later from its page. Each operation then gets the
crop's own area, dates and cost. The job cards of the crop count against the plan, oldest first. Each operation is shown
as not started, in progress, done or late. Work the plan did not have is shown apart, and each stage shows its planned
cost against the actual cost. Planning again replaces the plan; the job cards stay.

The **plantation card** (`/sugar/plantation`) shows each week's planned hectares and cost against the job cards of the
planned crops, the stages, and the operations that are late.

### Machine rates and down time

A **machine rate** is the cost of an hour of one machine on one operation, with or without an implement. It has:
- the machine part (operator, depreciation);
- the consumables and maintenance parts;
- the hectares done in an hour.

There is one rate for each machine, operation and implement. A job card on that machine and operation is costed at the
rate, and its expected hours are the area over the hectares an hour.

**Machine down time** (`MDT-`) is one machine's day, as spells stood, each with a reason:
- **mechanical**: breakdown, scheduled maintenance, waiting for parts;
- **operational**: daily upkeep, refuelling, service, moving to the field;
- **non-operational**: no work, no operator, weather, no fuel, no transport, the field too wet, other.

Spells may not overlap. With the job cards of that day, they may not pass 24 hours. The record is submitted, cancelled
and amended like any document.

The **machinery report** (`/sugar/machinery`) gives each machine's figures:
- days worked, hours against expected hours, hectares;
- fuel, and litres an hour against the standard;
- down time by kind;
- **utilization**: the hours over the days × the hours a day;
- **availability**: the planned hours less mechanical down time, over the planned hours;
- cost.

It also gives each operation's output an hour and cost a unit, down time by reason, and the hours, fuel and cost by
field and month.

### Irrigation

The **canal register** holds:
- main, secondary, tertiary and quaternary canals and field ditches;
- for each canal, the canal of the level above that feeds it, its bank, length and command area.

A field is put on its canal, and the field's canal text follows the canal's code.

An **irrigation record** (`IRR-`) is one round of water on a field, made of sets (the area watered in one go, with the
start and end), over up to 14 days. Rounds of the same field may not overlap. Each record shows its round on the crop
and the days since the round before.

The **irrigation report** (`/sugar/irrigation-report`) shows:
- the rounds, fields, area and hours each week;
- each field's last water, days since, average interval and longest gap;
- the sections;
- the canal network, with each field coloured by its days since water.

The **dry list** (`/sugar/dry-list`) gives the crops whose harvest is near, with the day their water should stop. A
crop's harvest is the first harvesting operation of its plan, or else its start plus the usual age at harvest. Each
crop on the list is due soon, drying off, watered after its dry-off began, or due for harvest.

### Field observations

One record with a kind:
- **yield estimate**: stalks counted and weighed over a measured length of rows. TCH = kilograms / square metres × 10.
  It may be made the crop's estimated TCH.
- **growth**: the height and stalks a metre at each picket.
- **weather**, at a station: rainfall, temperatures, humidity, wind, evaporation.
- **soil moisture**: the depth, the reading and dry, moist or wet.
- **smut**: the area inspected, whips and stools uprooted.

The **observation report** (`/sugar/observation-report`) shows:
- the weather by month and the days it rained;
- the yield estimates with the cane expected from the fields sampled;
- growth by age;
- smut and soil moisture by field.

### Permissions (estate step)

| Permission | Allows |
|---|---|
| `sugar.setup.read`, `sugar.setup.edit` | Also procedures, machine rates, canals, weather stations, the estate settings |
| `sugar.fields.edit` | Also planning a crop and taking its plan off |
| `sugar.downtime.read`, `.create`, `.submit`, `.cancel` | Machine down time |
| `sugar.irrigation.read`, `.create`, `.submit`, `.cancel` | Irrigation records |
| `sugar.observations.read`, `.edit` | Field observations |
| `sugar.reports.read` | Also the plantation card, machinery, irrigation, dry list and observation reports |

### Endpoints

- `/api/sugar/estate-setup?companyId`: procedures, machine rates, canals, stations, operations, machines.
- `/api/sugar/procedures`, `/machine-rates`, `/canals`, `/stations`: POST, PUT.
- `/api/sugar/fields/{id}/crops/{cropId}/plan`: GET the plan and its progress, POST to plan or take the plan off.
- `/api/sugar/machine-downtime`, `/api/sugar/irrigation`: CRUD, `/submit`, `/cancel`.
- `/api/sugar/observations`: CRUD.
- `/api/sugar/reports/plantation`, `/machinery`, `/irrigation` (`companyId&from&to`), `/dry-list` (`companyId&asOf&daysAhead`),
  `/observations` (`companyId&from&to`).

## Web

The menu has a **Sugar estate** group with these screens:
- Cane fields (each with its crops);
- Field job cards;
- Weighbridge;
- Yield by campaign;
- Daily cane supply;
- Field costs;
- Outgrowers (with plots, members, advances and the statement);
- Grower advances;
- Cane payments (each run with its growers, bank list and print);
- Mill reports (each day's cane, stoppages, laboratory and what was made);
- Season to date;
- Sugar allocations (each with its buyers, ordered, loaded and left);
- Loading orders (with what the order comes to and the payment);
- Gate passes (each with its print for the gate);
- Sugar sales (by buyer, region and channel);
- Machine down time, Irrigation and Field observations (each with its record page);
- Plantation card, Machinery report, Irrigation report (with the canal network), Dry list and Observation report;
- Estate planning (operation procedures, machine rates, canals and weather stations);
- Estate setup (campaigns, sections, varieties, operations, machines, cane prices, crushing seasons, mill products,
  the settings and the payment, sales and cost of sales accounts).

Each record page has its actions in the bar at the top. From a field, *New job card*, *Weigh cane*, *Irrigate* and *New observation* open the form on that field, and its
*Crop plan* section plans the crop from a procedure.
From a grower, *New advance* opens the form for that grower. A field's owner is chosen on the field form. The ticket
form shows *Cut by the factory*, *Hauled by the factory* and pol only for a grower's plot, and the job card form shows
*Charge to the grower* only there.
