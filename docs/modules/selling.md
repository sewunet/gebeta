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
