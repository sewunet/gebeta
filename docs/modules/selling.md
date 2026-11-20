# Selling module

> **Built so far** (step 33, `src/Modules/Selling`): sales orders (`SO-<FY>-#####`) from a customer with item lines
> (quantity, rate, warehouse the goods come from), a delivery date, submit, close or reopen, and cancel (only before
> anything is delivered or invoiced). Each order shows, per line and in total, what has been delivered and invoiced,
> and its state: draft, to deliver and invoice, to deliver, to invoice, completed, closed, cancelled.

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

Quotations, price lists and discounts, reserving stock for an order, delivery returns against an order,
and point-of-sale.
