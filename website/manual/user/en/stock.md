---
title: Inventory
---
# Inventory

What each store holds and what it is worth: receipts, issues, transfers and counts, valued by moving average or FIFO. Stock never goes below zero.

{{screens}}

## Items and stores

- **Items**: each product or service, with its unit, group and whether it is kept in stock. An item may be bought and sold by a larger unit, such as a carton, a quintal or a pallet, while stock is counted in its own unit. An item may be kept by **batch** with an expiry date.
- **Warehouses**: the stores and locations. Each store's value sits on a stock account in Accounting.

## Moving stock

Every movement is a **stock entry**:

- **Receipt**: goods come in, from a supplier (against a purchase order) or otherwise.
- **Issue**: goods go out, to a customer (against a sales order), to a department or to production.
- **Transfer**: from one store to another. A transfer on the road shows in **Goods in transit** until the receiving store counts what arrived.

Submitting the entry moves the stock and posts its value to Accounting. Cancelling it reverses both. A backdated entry recalculates the later movements of the same item and store.

Batches leave in order of expiry, earliest first. Expired stock can only be written off, returned or moved.

## Asking for goods

1. A department makes a **material request**: from the store, or for purchase.
2. The request is approved.
3. The store issues the goods, or Purchasing orders them.

**Supply plans** hold each department's needs for the year, and show what has been requested against them.

## Counting

A count is a stock entry of the kind *Reconciliation*: it sets each item's quantity in the store to what is really on the shelf. The difference from the books is posted to Accounting.

## What to look at

- **Stock balance**: what each store holds, and its value, on any date.
- **Stock ledger**: every movement of an item, with the balance after each.
- **Below reorder level**: the items to buy again.

## Step by step: receiving stock into a store

These pictures were taken while doing the task in the demo company, Abay Food Complex. The part to click, or the part that changed, is outlined in gold.

1. In **Inventory › Stock entries**, start a receipt: choose the item, the quantity, its cost, the store and the delivery note's number.

   ![The stock receipt form](../img/en/stock-1.jpg)

2. Choose **Save and post**. The stock and its value go up in that store, and the entry is posted to the books.

   ![The posted receipt](../img/en/stock-2.jpg)
