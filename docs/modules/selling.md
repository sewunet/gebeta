# Selling module

> **Built so far** (step 33, `src/Modules/Selling`): sales orders (`SO-<FY>-#####`) from a customer with item lines
> (quantity, rate, warehouse the goods come from), a delivery date, submit, close or reopen, and cancel (only before
> anything is delivered or invoiced). Each order shows, per line and in total, what has been delivered and invoiced,
> and its state: draft, to deliver and invoice, to deliver, to invoice, completed, closed, cancelled.

> **Quotations and pro-forma invoices** (step 112): `/api/selling/quotations` (`QTN-<FY>-#####`, permissions
> `selling.quotations.read|manage`). A quotation goes to a customer, or to a prospect named on it (with a TIN if given,
> 10 digits) who is not set up yet. Lines carry the rate and a discount in percent; the net rate is what the customer
> pays. Valid 30 days unless another date is given; delivery and payment terms; VAT shown at the company's rate (15%
> for a VAT-registered company, none otherwise). Draft → sent → accepted, lost (with the reason: price, delivery, a
> competitor) or cancelled; a sent quotation past its date shows as expired and can no longer be accepted (quote
> again at today's prices). **Accept** makes a draft sales order at the quoted net prices through the ordinary order
> rules (the credit limit is checked when it is submitted); for a prospect, the customer they have been set up as is
> chosen then. It prints as a **pro-forma invoice** (`/print/quotation/$id`, not a tax invoice). The list shows the
> open quotations' value and the share won.

> **Price lists and discounts** (step 113): `/api/selling/price-lists` (permissions `selling.prices.read|manage`). A
> company's lists: the **default** (the first made; exactly one), and others such as agents' or wholesale prices. Each
> list prices items excluding VAT, with lower prices from larger quantities and dated prices (a promotion) that apply
> instead of the open price between their dates. Customers are put on a list (on one only: putting them on a list
> takes them off any other); everyone else, and any item their list does not price, gets the default list's price. An
> inactive list is not used; the default stays active. `POST /api/selling/prices` gives the price for a customer, items
> and quantities on a date, with the list it came from; new orders and quotations fill the rate from it when an item
> or quantity is entered (unless the rate was typed). **Discounts**: a sales order line takes a discount in percent;
> the order keeps the list rate and the discount, and its rate is the net rate the customer pays, so deliveries,
> invoices and the credit limit work on the net amount as before. An accepted quotation passes its discounts to the
> order. Not yet: discounts on the whole order, price lists in foreign currency, and a price list per customer group.

> **Sales analysis** (step 116): `GET /api/selling/analysis?companyId&from&to` (up to two years; submitted orders
> dated in the period). Net ordered, number and average of orders, the value delivered and invoiced (each line up to
> its quantity, net of returns), what open orders still have to deliver, discounts given (list less net), quotations
> sent, won and lost with the value won and the commonest reasons lost; the top 20 customers and items with their
> share, and every Ethiopian month. Page: Sales → Sales analysis, defaulting to the fiscal year so far.

> **Tender bids, cost and margin, minimum margin approval, bid bonds** (step 121; SevenPlus RFP SA-02, 03, 05, 06, 07, 09).
> A quotation with the buyer's **tender reference** is a tender bid: it needs the tender's closing date, stays valid at least
> until then (90 days after closing unless another date is given; VERIFY against the tender's own bid validity), cannot be
> sent after the closing date, and may name the **bid bond** the tender asks for. Every quotation keeps its **sales owner**
> (whoever made it) and a **product line** (chosen, or the item group when all lines share one). Each line keeps the item's
> **unit cost** from Stock when it was priced (`ISalesItemCosts`: value over quantity across the company's stores today;
> never typed in; unknown for an item with nothing in stock, and without Stock) and shows its **margin** on the net selling
> price, (net rate − cost) ÷ net rate; the quotation shows the cost and margin of its costed lines. **Minimum margins**
> (`/api/selling/margin-policy`, permission `selling.margins.manage`): a default and a minimum per item group. A stock item
> under its minimum, or whose cost is not known, makes the quotation **need approval**: it cannot be sent (`send`) until it
> is submitted for approval (`request-approval`; the role Sales Manager is notified) and approved (`approve`, with an optional
> comment, or `reject` with a reason; permission `selling.margins.approve`) by someone other than its sales owner, who made
> it or who asked; the asker hears the decision. Services (non-stock items) are not checked. A company without a policy
> checks nothing, as before. A draft is changed with `PUT /api/selling/quotations/{id}` (not while waiting): lines are
> costed again, the **revision** goes up and an approval falls away; the history keeps every request, decision and change
> with the margin at the time. **Bid bonds and guarantees** (`/api/selling/guarantees`, `BG-<FY>-#####`, permissions
> `selling.guarantees.read|manage`): bid bond, performance or advance payment guarantee; CPO, bank guarantee, insurance
> bond or cash; the issuer and its number, the amount, issue and expiry dates; optionally the bid it secures (the buyer
> then defaults to its customer or prospect). Active until returned or forfeited (with the reason); extended to a later
> date. A tender asking for a bid bond is submitted only with active bid bonds for it of at least that much expiring no
> earlier than the closing date. The alert condition `selling.guarantees-expiring` (default 14 days) warns of active ones
> expiring or expired, again after an extension. **Live stock** while pricing (`/api/selling/availability`): per item and
> store, on hand, held for open orders and available, with the unit cost and minimum that the line will get. The Sales
> Manager system role has the new permissions; the Sales Officer manages guarantees. Not yet: quoting in foreign currency
> (needs a central exchange-rate table), approval levels by amount, the bid bond's CPO posted to the ledger (money tied up
> at the bank), a cost for items out of stock from the last purchase price, the tender cover letter and price schedule
> printed from templates, AI summaries of the tender notice, and turning a won tender into a contract with milestone
> invoices.

> **Stock held for orders** (step 117): every submitted, not closed sales order holds what it still has to deliver
> (ordered less delivered, net of returns) in the warehouse its line names. Submitting an order checks each stock
> line against what is available there: on hand today (from Stock, `ISalesStockLookup`; goods in transit not
> counted) less what other open orders hold; a line naming no warehouse is checked against the whole company, and
> orders naming none hold against every store. Short lines are refused with the figures ("30 available: 100 on hand,
> 70 held for other orders") unless the user has `selling.orders.overcommit` (a back order), given to the Credit
> Controller role; the Sales Officer role now lists its Selling permissions instead of `selling.*`, so it no longer
> has it (revoked on existing installations). Stock's balance shows, per item and store, what is held and what is
> available (`ISalesReservations` from Selling), and notes what orders naming no store hold. Without Stock nothing is
> checked. Not yet: holding stock for a quotation, a date by which a hold expires, and allocating scarce stock among
> orders by priority.

## Fulfilment

The mirror of Buying (docs/modules/buying.md), through capabilities in `Gebeta.Selling.Contracts`:

| Capability | Provided by | Counts |
|---|---|---|
| `ISalesDeliveryLookup` | Stock | submitted stock issues whose reference is the order number |
| `ISalesBillingLookup` | Accounting | submitted sales invoices whose order reference is the order number (credit notes negative) |
| `ISalesVatRate` | Accounting | the VAT percent on the company's sales (15% when VAT-registered, else 0), for the credit limit; 0 without Accounting |

The web app's **Deliver goods** opens a stock issue filled from the order (customer, order number, what is still to
deliver, cost of sales as the counter account); **Create sales invoice** opens a sales invoice with what is not
invoiced yet.

## Credit limits

Step 65: a customer's credit limit (kept on the Core party) is checked when a sales order is submitted. Selling
adds the customer's open orders not yet billed, with VAT at the rate Accounting provides (`ISalesVatRate`: 15% for
a VAT-registered company, 0 otherwise), to what Accounting says is unpaid; going over needs
`core.parties.credit-control`. Details and limits: docs/requirements/competitive-features.md #7.

## Not yet

(Returns: step 115, docs/modules/stock.md; stock held for orders: step 117), delivery returns against an order,
and point-of-sale.
