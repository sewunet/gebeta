---
title: Manufacturing
---
# Manufacturing

What each product takes, the work orders that make it, the job cards of the shop floor, and the maintenance and downtime of the machines, with the real cost of every batch.

{{screens}}

## Bills of materials and workstations

- **Workstations**: the machines, with an hourly cost built from electricity, operators, depreciation, maintenance and fuel.
- **Bills of materials**: for a quantity of a product, the materials, the operations (minutes on a workstation), and the by-products and scrap whose value is credited, such as molasses or bran. Submit a bill to use it; a change is a new version. Gebeta adds up the cost, level by level, from the materials' own bills or their value in stock.

## A work order

1. Make a **work order** from a bill of materials, for a quantity and a start date.
2. Issue the materials from stock to production.
3. The operators record their work on **job cards**: each operation, the time worked and the quantity done.
4. Receive the finished goods and by-products into stock and complete the order.

The work order shows the planned cost against what materials and machines really cost.

## Maintenance and downtime

- **Maintenance**: a breakdown or a service: the technicians, the spare parts used and how long the machine stood.
- **Maintenance plans**: preventive servicing every so many days or running hours. The plans that are due come first; **Raise due requests** makes a maintenance request for each one.
- **Downtime**: the machines' stops by cause, with the mean time to repair (MTTR), the mean time between failures (MTBF) and availability.

## Step by step: a work order

These pictures were taken while doing the task in the demo company, Abay Food Complex. The part to click, or the part that changed, is outlined in gold.

1. In **Manufacturing › Work orders**, choose **New work order**.

   ![The list of work orders](../img/en/manufacturing-1.jpg)

2. Choose the bill of materials and the quantity to make (here 200 cartons of pasta). The materials and the planned cost come from the bill.

   ![The work order form](../img/en/manufacturing-2.jpg)

3. Choose **Save draft**, then **Submit**. Job cards are made for each operation and workstation.

   ![The saved draft](../img/en/manufacturing-3.jpg)

4. The store issues the materials with **Issue materials**; when the goods are made, **Receive production** puts them into stock.

   ![The submitted work order with its job cards](../img/en/manufacturing-4.jpg)
