# Stock module

> **Built so far** (step 28, `src/Modules/Stock`; items in Core): items (`/api/core/items`: code, name, unit,
> group, stock or not), warehouses each carrying stock on a stock account (default 1300), and stock entries
> (`STE-<FY>-#####`: receipt, issue, transfer) that write the append-only stock ledger through the valuation
> engine, moving average or FIFO per item (fixed from the first movement; golden tests in `Gebeta.Stock.Tests`).
> Rates of outgoing stock come from the engine; stock never goes negative; postings are serialised per item and
> warehouse with PostgreSQL advisory locks. Each entry asks Accounting for its value journal (`StockJournalRequested`:
> stock account against the counter account, default 5100 Stock Adjustment, or between stock accounts for
> transfers); cancelling posts the reversal. Reports: stock balance as of a date, stock ledger per item.
>
> **Reposting** (step 30): an entry may be backdated, and any entry may be cancelled. Both happen in one
> transaction: the entry's rows are written from the stock on its posting date (or marked cancelled), then every later
> row of each item and warehouse is replayed in posting order (date, then sequence). Receipts keep their value;
> issues and transfers out are repriced by the engine; a transfer out whose value changed passes it to its transfer
> in, whose warehouse is replayed in turn. A replay that would take stock below zero at any point is refused and
> nothing changes. Repriced entries get their line values updated and an adjustment journal for the difference
> (`StockJournalAdjusted`); cancelling sends one that takes the entry's value back out. Ledger rows carry their
> movement kind. Running it inline (not as a background job) keeps it simple at today's volumes; a large history
> would move it to a job with a reposting page, as designed below.
>
> **Goods received and delivered** (step 31): a receipt or issue can name the supplier or customer and a reference
> (their delivery note, our invoice). With a supplier the counter account defaults to 2150 Stock Received But Not
> Billed; the supplier's invoice line for the item debits 2150, clearing it (any price difference stays there to be
> reviewed). With a customer it defaults to 5000 Cost of Sales. Invoice lines can carry a Core item (kept as its code).
>
> **Stock counts** (step 34): a stock entry of purpose *Reconciliation* sets each line's quantity in its warehouse, at
> the given rate or the current one. The difference from the books is booked against the counter account (default
> 5100 Stock Adjustment) and may be negative; counting zero writes the stock off. In reposting a count keeps its counted
> quantity and value; what changes is its difference (an earlier movement entered later changes how much was short or
> over), with an adjustment journal for that. At cut-over, leave stock out of the opening balances journal and bring it
> in with an opening count against the equity account the opening balances used (e.g. 3100), so the two together match
> the old trial balance. Purchase and sales orders follow receipts and deliveries (docs/modules/buying.md, selling.md).
>
> **Landed costs** (step 59): freight, duty, clearing and LC charges are added to a submitted receipt by value,
> quantity, weight or volume (`LandedCost`, `LCV-` numbers). Submitting raises the receipt's ledger rows and
> reposts later movements, so item cost and issued cost include them; the charges are credited to 2150 by default
> (the forwarder's invoice clears it). A receipt with live landed costs cannot be cancelled. Details and limits:
> docs/requirements/sap-features.md ("Landed costs").
>
> **Reorder levels** (step 64): a level and reorder quantity per item and warehouse (`stock.reorder_level`), the
> report `/api/stock/reports/reorder` of what is at or below them, a purchase order prefilled from that list, and the
> alert condition `stock.below-reorder-level`. Details and limits: docs/requirements/competitive-features.md #6.
>
> **Material requests** (step 80, `MRQ-<FY>-#####` (maintenance requests are `MR-`), `/api/stock/material-requests`): a department asks for items to be
> issued from a store (store requisition), moved between warehouses, or bought (purchase requisition). Draft → submitted
> (awaiting approval) → approved or rejected with a reason by `stock.requests.approve` (department head or store manager);
> writing, submitting and cancelling need `stock.requests.create`. Only an approved request is fulfilled: an issue or
> transfer naming it (`materialRequestId` on the stock entry) must match its type and items, and cannot move more than is
> left; the check runs when the draft is made and again on submit under a row lock on the request, so two issues at
> once cannot hand out more than was approved. A purchase request is fulfilled by purchase orders naming it
> (`materialRequestNumber`); Buying checks the request is approved and open and that every item is on it, and allows
> ordering more than requested (pack sizes, minimum order). Fulfilled quantities are worked out from submitted entries
> and orders, so cancelling one gives the quantity back. Stop closes what is left; a request with anything fulfilled
> cannot be cancelled. The reorder list opens a purchase request filled with the items below their level. Not yet:
> approval by amount or by a chain of approvers (needs the workflow engine), notifying the approver, a request per cost
> centre or work order, and requests made automatically from reorder levels.
>
> **Supply plans** (step 99, `SPL-<FY>-#####`, `/api/stock/supply-plans`; replaces `item_supply` and `supply_items`): a
> department's annual plan of the items it expects to need over a fiscal year, each with a quantity and an estimated
> price (zero if not known), and the plan's estimated value. The year is the company's: Hamle–Sene for an Ethiopian fiscal
> year, otherwise January–December. It is named by any date in it (`inYear`), so next year's plan can be prepared in
> Sene, and it is numbered in the year it covers. Draft → approved (submit) → cancelled. A plan is revised by cancelling
> it and making a new one: one live plan per department and year, held by a unique index. The department is matched
> to material requests without case or surrounding spaces. Making one needs `stock.requests.create`; approving or
> cancelling needs `stock.requests.approve`; reading needs `stock.requests.read`. Each plan line shows what the
> department has **requested**: the quantities on its approved, not cancelled material requests (any type) dated in the
> year, with what remains and whether it is **over plan**. Items requested but not in the plan are listed as
> unplanned, with the request numbers. The old app checked only that no item appeared twice. Not yet: a quarterly split,
> stopping or flagging a request beyond the plan when it is approved, a company-wide procurement plan rolled up from the
> departments, and measuring purchases (orders and receipts) rather than requests.
>
> **Transfers through transit** (step 96, `TRR-<FY>-#####`, `/api/stock/transfer-receipts`, `/api/stock/in-transit`; replaces Material
> Receipt for Transfer): a warehouse can be marked a **transit warehouse** (goods on the road between our stores; its stock account
> defaults to 1370 Stock in Transit). A transfer into it is a **dispatch**: every line goes into transit and names its destination
> (`finalWarehouseId`); a dispatch cannot mix transit and direct lines. Nothing is received, issued or counted in a transit warehouse
> directly. The receiving store records a **transfer receipt** against the dispatch: for each line the quantity received and the
> quantity rejected with a reason (damaged, missing, wrong item, other); received plus rejected must equal what was sent (as the old
> app checked). Submitting posts, in one transaction, a transfer from transit to each destination (and of rejected goods that did
> arrive to a rejects warehouse, when one is named) and an issue writing off the rest (always the missing goods) against the
> write-off account: 5100 Stock Adjustment, or 1290 Claims Receivable when the transporter or insurer will pay. One live receipt
> per dispatch, under a row lock on the dispatch. The receipt's entries are cancelled only by cancelling the receipt, which puts the
> goods back in transit; the dispatch cannot be cancelled while a receipt stands. Permissions: `stock.entries.create` to record,
> `stock.entries.submit` to submit or cancel. The Goods in transit page lists dispatches still on the road with their days on the
> road. The truck, driver and freight of a dispatch are a transport order in Buying (step 97). Not yet: partial receipts of one dispatch over several days and a claim
> follow-up for what was written off to 1290.
>
> **Units** (step 135): an item keeps its stock unit (`uom`) and may have others, each with how much of the stock unit it holds
> (1 ctn = 24 pcs, 1 ton = 10 qt), and which of them buying and selling start in (`units`, `buyingUnit`, `sellingUnit` on
> `/api/core/items`; leaving `units` out of an update keeps them). Purchase and sales orders, sales quotations, invoices and stock
> entries take a `unit` on a line; quantity and rate are then for that unit. The line is **stored in the stock unit** (rates to ten
> decimals), so the ledger, reservations, order progress, credit limits and invoice matching never convert. It also keeps how it was
> written (`PackedQty`: unit, its size that day, quantity, price), and its amount comes from that: 10 ctn at 100 is 1,000 and never
> 240 × 4.1667. A later change of the size leaves documents alone; an accepted quotation makes its order, and a credit note returns,
> at the size written then. A form offers what is left of an order in its unit while that comes out whole, else in the stock unit.
> The stock unit cannot change while other units count in it, and should be the smallest one used: stock keeps three decimals.
> Material requests, supplier quotations (RFQ), tenders, agreements, price lists, recipes and BOMs are in the stock unit; a sales
> line multiplies its list price by the unit's size.
>
> **Batches and expiry** (step 136): an item may be kept in batches (`tracksBatches`, and `shelfLifeDays` for a batch given no
> expiry date). A receipt names the batches of each line (`batches`: number, quantity in the stock unit, expiry, made on; one line
> may be split over several), and must account for the whole quantity; a batch number already known keeps its expiry. Production
> receipts put what was made into one batch named after the work order, with the shelf life as expiry. Issues and transfers take
> the batches chosen, and the rest automatically: stock in no batch first (it was there before batches were turned on, so it is the
> oldest), then the batch that expires first. A sale, production, the kitchen or an issue to a department never takes an expired
> batch (expired = the expiry date is before the posting date), and there is no override; expired stock leaves only by a
> **write-off** (an issue with `writeOff`, to no customer and for no request, which takes expired batches first), a return to the
> supplier, or a transfer (the batch moves with the goods). The kitchen counts expired milk as missing and records a shortage.
> A stock count of an item with batches counts batch by batch, and leaves nothing without a batch. When batches are turned on,
> the stock there is "no batch" and still sells; the item's Batches section assigns it to batches (`/api/stock/items/{id}/batches/assign`)
> and corrects a batch's dates (`PUT /api/stock/batches/{id}`; documents keep the dates they were written with). Cancelling an
> entry is refused once a batch it brought in has gone out. Batches hold quantities only: valuation stays per item and warehouse
> (moving average or FIFO). Batch movements are kept per stock entry (`stock.batch_movement`); a backdated issue may take a
> batch received later, and a receipt out of transit takes the batches by expiry, not the ones the dispatch sent.
>
> **Serial numbers**: an item may have a serial number on each unit (`tracksSerials`, and `warrantyDays` counted from the
> delivery); it is kept either in batches or by serial number, not both. Quantities of such an item are whole units. A receipt
> names every unit (`serials` on the line; the screen reads one per line or a run such as `AP-001..AP-050`), and a number already
> in stock is refused. Production numbers what it makes after the work order (`WO-…-001` on). A delivery to a customer, and a
> return to the supplier, name the serial numbers that go, past any stock from before serial numbers were turned on ("no
> serial", which goes first); the delivery starts the warranty. Our own issues and transfers may leave them out: Gebeta takes
> "no serial" stock first, then the serial numbers received first (transfer receipts out of transit too). A customer's return
> names what it sends back, which must have been delivered to that customer; a count lists the serial numbers found, and those
> not listed are marked as not in stock. Each movement is kept with the serial number as it was before
> (`stock.serial_movement`), so cancelling an entry puts its serial numbers back, or removes those it made, and is refused once
> one has moved since. `GET /api/stock/serials` finds them by number, item, warehouse and state (at most 200), and
> `GET /api/stock/serials/{id}` shows one with its movements; the screens are Serial numbers under Inventory and the item's
> Serial numbers tab.
>
> Not yet: the expiry report and alert, tracing a batch from supplier to customers, and batches on delivery papers (step 137).

## Scope

| Area | Contents |
|---|---|
| Masters | Item, item group, UOM and conversions, warehouse tree, batch, serial number, item specification templates (current custom) |
| Documents | Material Request (with request types), Purchase Receipt, Delivery Note, Stock Entry (receipt, issue, transfer, manufacture, repack), Stock Reconciliation, Material Receipt for Transfer, Transport Order (current custom) |
| Valuation | FIFO, Moving Average (per item, chosen once) |
| Ledger | Stock ledger, linked to GL stock accounts (perpetual inventory) |
| Reports | Stock balance, stock ledger, ageing, valuation, projected quantity, reorder |

## The stock ledger

```
stock.stock_ledger_entry   (append-only, except the computed columns below)
  id, company_id, item_id, warehouse_id, batch_id, posting_date, posting_time, sequence,
  actual_qty, incoming_rate, outgoing_rate,
  -- computed by the valuation engine:
  qty_after_transaction, valuation_rate, stock_value, stock_value_difference, fifo_queue jsonb,
  voucher_type, voucher_id, voucher_line_id, is_cancelled
```

The computed columns are the one exception to "append-only": the reposting engine rewrites them.
The movement itself (`actual_qty`, voucher) never changes.

## Valuation engine

- Pure domain code: `IValuationMethod.Apply(state, movement) → (newState, outgoingRate)`.
  FIFO state is a queue of `(qty, rate)` batches; Moving Average state is `(qty, value)`.
- Every outgoing movement gets its rate from the engine, never from the user.
- The stock value difference of each voucher is sent as `JournalRequested` (stock account vs.
  expense/COGS/WIP). With Accounting installed it is posted to the GL; otherwise it is kept for export.

## Backdated entries and reposting

Posting or cancelling a movement dated in the past changes every later rate for that item and
warehouse. Process:

1. The submitting transaction writes the new movement and creates a `repost_request`
   (item, warehouse, from date/time/sequence).
2. A Hangfire job takes a lock per `(item, warehouse)`, recomputes every later ledger row in order,
   and collects the vouchers whose stock value changed.
3. For those vouchers it sends **adjustment** journals (`JournalRequested` with the difference),
   so the GL stays append-only and matches the stock ledger.
4. Transfers and manufacturing entries create follow-up repost requests for the target warehouse
   or the finished item.
5. Progress and failures are visible on a reposting page; stock reports show a warning while
   reposting is pending for an item.

Rules: future-dated stock postings are not allowed; negative stock is off by default (per company setting).

## Batches and serial numbers

- Batch: expiry, manufacturing date, own valuation optional.
- Serial number: one row per unit, status (in stock, delivered, in maintenance), full history.
- Selection on transactions through a bundle child table (like ERPNext v15's Serial and Batch Bundle).

## Standalone and plugged in

**Alone** (on Core): items (Core item + Stock's own item settings), warehouses, all stock
documents, the stock ledger with valuation, batches, serials and reposting. Stock value journals
are kept for export.

**When plugged in with:**

| Module | Adds |
|---|---|
| Accounting | Perpetual inventory: value journals and reposting adjustments posted automatically; stock-vs-GL daily reconciliation |
| Manufacturing | Stock provides `IStockService` and `IItemValuation`: real reservation, transfer to WIP, consumption, finished goods at actual cost |
| HR | Issues to employees; outstanding items blocked on clearance |
| Buying / Selling | Receipts and deliveries from purchase and sales orders |

## Tests that must exist

- Golden tests: sequences of receipts/issues with known FIFO and moving-average results.
- Backdated receipt → all later rates and GL adjustments are correct.
- Stock ledger value per account equals GL balance of the stock account (daily check job too).

> **Returns against orders** (step 115): a stock receipt or issue can be marked `isReturn`, naming the party and the
> order number as its reference. **Back from a customer**: a receipt against the sales order, at most what the order
> delivered less what already came back, valued at the average cost it went out at (unless a rate is given), against
> 5000 Cost of Sales, so the cost of sales is reversed. **Back to a supplier**: an issue against the purchase order, at
> most what was received less what already went back, against 2150 Stock Received But Not Billed, which the debit note
> or the supplier's credit then clears. The orders net returns out of what they show as delivered or received, so an
> order expects the returned quantity again until it is closed. The sales and purchase order pages open the return
> form filled from the order, and link to the invoices for the credit or debit note. Not yet: a returned-goods column
> on the orders, making the credit or debit note in the same step, and refunds of paid invoices.

## Ingredients used in Restaurant

`RestaurantIngredientsUsedConsumer` issues the ingredients of paid bills and of cooked dishes that were cancelled from the outlet's warehouse (`stock.restaurant_use` keeps each message's id, so
it is taken once). It never refuses: what the warehouse does not show goes to `stock.restaurant_shortage`, is taken with a later use once it is there, and is settled by a stock count. See
[restaurant.md](restaurant.md).
