# Buying module

> **Built so far** (step 32; framework agreements step 61, `src/Modules/Buying`): purchase orders (`PO-<FY>-#####`) to a supplier with item lines
> (quantity, rate, suggested warehouse), a required-by date, submit, close or reopen (nothing more expected), and
> cancel (only before anything is received or billed). Each order shows, per line and in total, what has been
> received and billed, and its state: draft, to receive and bill, to receive, to bill, completed, closed, cancelled.
>
> **Orders for material requests** (step 80): an order may name a purchase request (`materialRequestNumber`); Stock
> answers whether it is approved and open (`IMaterialRequestLookup`), and Buying tells Stock what submitted orders
> ordered against each request (`IMaterialRequestOrders`). Without Stock, an order cannot name a request.

> **Import letters of credit** (step 93, replaces `lc_master`, its linked-document tables and `cif_value_accounts`):
> only for a company set up as an importer (`isImporter` on the company; the Letters of credit tile shows only for
> importers and opening an LC is refused otherwise). `/api/buying/letters-of-credit`, numbered by the bank's LC number (unique per company), for one submitted purchase
> order of the supplier (one LC per order). Amount in the LC's currency and the bank's rate give the FOB value in birr.
> Costs are recorded as paid (`/costs`, permission `buying.lc.create`, `.edit`, `.cancel`, also given to accountants): each posts a journal
> through Accounting (`BuyingJournalRequested`): freight, insurance, customs duty, excise, surtax, clearing and
> forwarding, LC bank charges, inland transport and other costs to **1360 Goods in Transit (Import LC)**; import VAT to
> 1250 (input VAT, claimed back); the withholding collected at customs to 1260 (a tax credit); the LC margin to **1365
> LC Margin Deposits**; each against the cash or bank account paid from. A cost removed while open reverses its journal.
> CIF = FOB + freight + insurance (the base customs works duty out on); the landed value adds every cost that is part of
> the goods. Closing the LC on a submitted receipt of its order asks Stock (`ImportLandedCostRequested`) to add those
> costs to the receipt as a submitted landed cost shared by value and credited to 1360, so the goods' cost includes them
> and Goods in Transit is cleared. An LC past its expiry while open shows as expired. Not yet: foreign-currency invoices
> and payments (the LC amount is converted at the opening rate), settling the supplier's invoice from the margin, and
> LCs covering several orders.

> **Tenders** (step 94, replaces `tender_bidding_settings`, `tender_specification` and `supplier_specification_score`):
> `/api/buying/tenders` (`TND-<FY>-#####`): the items and quantities asked for, technical criteria with merit points,
> the committee (usernames; empty: anyone with `buying.tenders.evaluate`), a technical and a price weight adding up to
> 100%, the minimum technical score to qualify, and one or two envelopes. Draft → publish → bids recorded (one per
> supplier, on or before the closing date; a unit price per line and the specification offered per criterion) → close
> bidding → the committee scores every bid (each criterion from 0 to its merit points) → award. Technical score = points
> awarded over points possible; a bid qualifies at the minimum. Price score = lowest qualified total over the bid's
> total; with two envelopes the price of a bid that did not qualify is never weighed. Combined = technical × its weight
> + price × its weight; qualified bids are ranked by it. The award (the best ranked, or a chosen qualified bid, once all
> are scored) makes the winner's draft purchase order at its unit prices through the ordinary order rules. Not yet:
> per-item awards to several suppliers, a printed bid evaluation report, and bid security.
>
> **Bid types and bid documents** (step 95): a tender is **technical** (proposals only, scored on the criteria; no prices;
> the best technical score wins and no purchase order is made, the prices being agreed with the winner), **technical and
> commercial** (both, weighed as above, one or two envelopes) or **commercial** (prices only, no criteria and no scoring;
> the lowest total ranks first). A tender has a **bid document price** (zero for a free document). A supplier must buy
> (collect) the bid document while the tender is published and before it closes (`POST /tenders/{id}/documents`: supplier,
> date, receipt number, and the cash or bank account paid into), once; only a supplier with the document may bid. The
> price received posts Dr that account / Cr 4200 Other Income through Accounting (`BuyingJournalRequested`). VERIFY the VAT
> treatment of bid document sales for a VAT-registered company.
>
> **Specification templates** (step 98, replaces `item_specification_template` and its criteria table):
> `/api/buying/specifications` keeps one standard specification per item: the components it is judged on (fabric weight,
> strength, print), the specification wanted and the merit points, with the total. `PUT` with no components removes it.
> The rules match a tender's criteria: unique component names, positive points. `GET /specifications/criteria?itemIds=`
> turns the templates of a tender's items into criteria. With one item they keep the component names; with several,
> each name starts with the item code (`PP-BAG-50: Fabric weight`) so the names stay unique. Items without a template
> add nothing. The new-tender form's **Fill from specifications** adds those criteria to whatever was already typed,
> and they can still be changed before saving. A tender keeps its own copy, so changing a template later never
> changes a published tender. Reading needs `buying.tenders.read`, keeping templates `buying.tenders.edit`. The old
> app allowed several templates per item, with one marked standard, and used only the standard one; Gebeta keeps just
> that one.

> **Transport orders** (step 97, replaces `transport_order`, `transport_order_item`, `transport_order_warehouse_change` and
> `warehouse_distance`): `/api/buying/transport` (`TO-<FY>-#####`, permissions `buying.transport.read` and
> `buying.transport.create`, `.edit`, `.cancel`). **Route distances** (`PUT /routes`) keep the road kilometres between two of our warehouses,
> either direction. A transport order hires a transporter (a supplier) to carry goods from one of our warehouses or a
> named place (the supplier's store, a port) to one of our warehouses: truck plate, driver and phone, the items and
> quantities carried, and the goods it carries, which are either a submitted purchase order or a stock dispatch (by
> number), not both. Freight is priced the Ethiopian way: **quintals × kilometres × rate per quintal per km**. The
> distance comes from the route, or must be given when no route is kept (always the case from a place). When the weight
> is not known at loading, the freight stays at zero until the truck is weighed on arrival. Draft → submit (on the road)
> → deliver (date, quantity delivered per line, the weight if not known yet) → billed. While on the road the
> **destination can change**: give a reason, and the new route's distance prices the freight again. Each change keeps the
> old and new warehouse, distance and amount, who changed it and when. The transporter's bill is an ordinary purchase
> invoice in Accounting (VAT and withholding as for any service), linked with `POST /orders/{id}/bill`. It must be from
> the same transporter, and draft or submitted. The order suggests the account: **6450 Freight and Transport** for goods
> moved between our stores or sold, **2150 Stock Received But Not Billed** for goods bought, so their freight joins
> their cost through a landed cost on the receipt. A billed order cannot be cancelled until its bill is. A cancelled
> bill frees the order for a new one. Not yet: making the bill from the order in one step, the landed cost on the
> receipt made automatically, several trucks for one dispatch, and freight rates kept per transporter and route.

> **Requests for quotation** (step 111; the pro-forma collection done on paper): `/api/buying/rfqs` (`RFQ-<FY>-#####`,
> permissions `buying.rfq.read|manage`). The items and quantities wanted (optionally for an approved purchase request),
> a closing date, the date wanted, terms, and the suppliers invited. Draft → sent (printed request for each supplier to
> sign and stamp) → quotations recorded (reference or pro-forma number, date, valid until, delivery days, payment terms,
> a unit price excluding VAT per item; an item left empty was not quoted; a supplier not invited is added when their
> quotation is recorded) → closed → awarded, or cancelled. The comparison shows every supplier's price per line with the
> lowest valid one marked, totals, and which quotations are partial or expired. Award goes line by line: the lowest
> valid price unless another supplier is chosen; a line awarded to someone else, or with fewer than three valid
> quotations (the practice below the tender threshold; VERIFY for private companies), needs a reason. A line nobody
> quoted is not bought here. The award makes one **draft purchase order per supplier** at the quoted prices, through
> the ordinary order rules, naming the request; the comparison sheet prints for the committee to sign.
>
> **Purchase order approval** (step 111): a company's approval threshold (`/api/buying/approval-policy`, net amount
> excluding VAT; empty for none). Submitting an order at or above it sends it for approval instead: it stays a draft,
> marked waiting. Someone with `buying.orders.approve` who neither made nor sent it approves (the order is submitted,
> with the framework-agreement check under its lock) or rejects with a reason (back to draft, to be changed and sent
> again). Whoever sent it is notified of the decision. Not yet: several approval levels by amount, and notifying
> approvers when an order arrives (they filter the list by "Awaiting approval").

> **Purchase analysis** (step 116): `GET /api/buying/analysis?companyId&from&to`. Net ordered and received (net of
> returns), late orders (open, past their required date, goods still to come) and their value, orders awaiting and
> given approval, orders made from quotations and from agreements, requests awarded with the saving against the
> average price quoted for each awarded line, and lines awarded on fewer than three quotations; the top 20 suppliers
> (with their late orders) and items (with the lowest and highest price paid, flagged when they differ by more than
> 20%), and every Ethiopian month. Page: Purchasing → Purchase analysis.

## Fulfilment without reaching into other modules

Buying keeps no copies of receipts or invoices. It asks the modules that hold them, through capabilities defined in
`Gebeta.Buying.Contracts` (docs/plugin-architecture.md):

| Capability | Provided by | Counts |
|---|---|---|
| `IPurchaseReceiptLookup` | Stock | submitted stock receipts whose reference is the order number |
| `IPurchaseBillingLookup` | Accounting | submitted purchase invoices whose order reference is the order number (debit notes negative) |

Without Stock or Accounting the empty fallbacks answer "nothing received" or "nothing billed", so Buying runs on Core
alone. The web app's **Receive goods** opens a stock receipt filled from the order (supplier, order number as the
reference, what is still to come); **Record supplier invoice** opens a purchase invoice filled with what is not billed
yet, on 2150 for stock items (cleared against the goods received).

## Landed costs

Landed costs (freight, duty, clearing, LC charges) are kept by Stock against the goods receipt, not by Buying: they
change stock value, and Buying keeps no copy of receipts. Nothing in Buying changes; the forwarder's invoice is an
ordinary purchase invoice whose line debits 2150, which clears the charge (docs/modules/stock.md).

## Framework agreements

> **Built (step 62).** When someone other than the creator cancels a purchase order, the creator gets a notification in their inbox
> (`INotifier`, step 62; skipped when no notifier is installed).

> **Built (step 61).** A framework (blanket) agreement is an agreement with one supplier for a period: items at agreed
> rates, capped by a planned quantity per item, an amount for the whole agreement, or both. Purchase orders call off
> against it and it shows what remains.

- **Document:** `BPA-<FY>-#####`, draft then submitted, or cancelled. Fields: supplier, agreement date, valid from and
  to (both days inclusive), optional amount limit, and lines (item, agreed rate, optional planned quantity). It needs
  an amount limit, or a planned quantity on every line, so there is always something to call off against.
- **Calling off:** a purchase order carries an optional `agreementId` (`POST /api/buying/purchase-orders`). It is
  refused when the agreement is not submitted, the supplier differs, the order date is outside the period, a line's item
  is not on the agreement or its rate is not the agreed rate, a line is above the item's remaining quantity, or the
  order's total is above the remaining amount. It is checked when the order is written (early feedback) and again on
  submit, under a row lock on the agreement (`SELECT ... FOR UPDATE` in the submit transaction), so two orders cannot
  overdraw it together.
- **Balance is derived, not stored:** called off = the lines of the agreement's **submitted** orders (closed ones too);
  remaining = agreed - called off, never shown below zero. Nothing is kept on the agreement, so **cancelling an order
  gives its share back** with no extra step, and a draft holds nothing. The agreement shows, per item, quantity and
  amount called off and remaining, the total amount and remaining, and the list of orders.
- **State:** Draft, Active, Exhausted (amount used up, or every item at its planned quantity), Expired (after the last
  day), Cancelled. Expiry is worked out from today's date (Addis Ababa), not stored.
- **Cancel:** refused while any submitted order calls off against it (cancel those first); takes the same row lock.
- **Related documents and attachments:** an order lists its agreement and an agreement its orders under related
  documents (read permission `buying.agreements.read`); files on an agreement follow `buying.agreements.read` to open and
  `buying.agreements.create` to add or remove (`IRecordPermissions`).
- **Permissions:** `buying.agreements.read`, `.create`, `.submit` (the Purchaser role has them through `buying.*`;
  Accountant and Store Keeper can read).
- **Screens:** Buying, **Framework agreements** (list, create, object page with a **Create purchase order** action that
  opens a new order with the agreement's items and rates filled in). The order page shows its agreement.
- **Buying alone:** nothing here uses another module.

Decisions you may want to revisit:
1. **Rate must equal the agreed rate** (not just "not above"). Strict and simple; a tolerance or "price not above" rule
   is a small change in `BlanketAgreement.CheckCallOff`.
2. **A closed order still counts** what it ordered (closing an order does not release the unreceived part).
   Cancel to release; cancelling is refused once goods are received or billed, as for any order.
3. **Only submitted orders count**, so many drafts can be written against the same balance; the lock on submit is what
   stops overdrawing.
4. **Quantities are in the item's unit**; the amount cap uses order line amounts (rounded to the currency).
5. **Draft agreements cannot be edited** (no edit screen for any Buying document yet): cancel is only for submitted
   ones, so a mistaken draft is left unused. Same as purchase orders today.

## Not yet

Scheduled releases (delivery dates and quantities within an agreement), price breaks by quantity, renewal or amendment
of an agreement, an expiry warning, agreement terms and a tender that issues one (Phase 5), and the selling-side mirror.
Also:

Over-receipt tolerance (supplier quotations, approval and returns: steps 111 and 115),
price lists, and the matching mirror on the selling side (sales orders, deliveries, sales invoices).
