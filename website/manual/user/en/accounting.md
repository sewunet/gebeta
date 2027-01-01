---
title: Accounting
---
# Accounting

The books of the company: invoices with VAT and withholding, payments, banks, journals, the chart of accounts, budgets, VAT closing and the closing of months and years. The other modules (stock, payroll, cash, fixed assets and the rest) post their own journals here, so the reports are always up to date. This page also covers **fixed assets**.

{{screens}}

## The chart of accounts

Each company starts with the Ethiopian chart of accounts. Add accounts under the right group in **Chart of accounts**. Customers and suppliers are set up once, in **Customers & suppliers**, with their TIN and whether they are VAT-registered or withhold tax.

## Invoices

1. In **Invoices**, make a sales or a purchase invoice: the party, the date, the lines (an item or a description, quantity and rate).
2. Gebeta works out the tax as you type:
   - **VAT 15%** on sales when the company is VAT-registered, and on purchases when the supplier is. A line can be VAT-exempt.
   - **Withholding 3%** on purchases of goods above 10,000 birr and of services above 3,000 birr, when the company is a withholding agent; on sales, when the customer withholds.
3. Submit it. It is posted to the books.

A supplier's invoice number is recorded only once per supplier, so its VAT is claimed only once. For withholding on purchases, print the numbered **withholding receipt** for the supplier.

## Payments and advances

- **Record a payment** on an invoice, up to what is outstanding, from or to a bank or cash account. An invoice with payments cannot be cancelled.
- **Payments due** suggests which supplier invoices to pay, by due date.
- **Customer advances**: deposits received before the invoice, with their VAT, set against the invoice later.

## Banks

Import the bank's **statement** (its CSV file) in **Banks**; a line imported twice is skipped. Match each statement line to the entries in the books. The reconciliation shows the book balance, what is on the statement and not in the books, and what is in the books and not on the statement.

## Journals and recurring documents

- **Journals**: entries typed by hand, which must balance. Submitting posts them; cancelling posts the reversal.
- **Recurring documents**: rent, accruals and other entries made again every month from a model.

## VAT and closing

- **VAT closing**: at the end of each month, close the VAT: output less input gives the VAT to pay, or a credit carried forward.
- **Closing**: close a month so nothing more is posted in it. On the Ethiopian fiscal year these are its twelve months (Nehase takes Pagume). Months close in order, and only when no draft journal or invoice is left in them. A closed month can be reopened, latest first, with a reason.

## Fixed assets

1. **Asset categories**: the accounts, the depreciation method (straight line over months, or declining balance) and the income tax class of each kind of asset.
2. **Fixed assets**: register each asset with its cost, the date it came into use, its tag, location and custodian. Registering posts nothing; the cost reaches the books through the supplier's invoice.
3. **Depreciation**: run each month's depreciation; it is posted to the ledger.
4. Dispose of an asset (sale or write-off) from its page. **Asset loans** follow assets lent to sister companies or outside parties, and those borrowed in.

The reports are on the [Reports](reports.md) page.

## Step by step: a sales invoice paid by bank transfer

These pictures were taken while doing the task in the demo company, Abay Food Complex. The part to click, or the part that changed, is outlined in gold.

1. In **Accounting › Customers & suppliers**, choose **New customer or supplier**.

   ![The list of customers and suppliers](../img/en/accounting-1.jpg)

2. Type the name, the TIN and the phone, and choose **Save**.

   ![The new customer form](../img/en/accounting-2.jpg)

3. Open **Invoices** and start a sales invoice: choose the customer, add a line (here 20 at 850 birr) and check the VAT and the total.

   ![A sales invoice being filled in](../img/en/accounting-3.jpg)

4. Choose **Save draft**. The draft can still be changed; when it is right, choose **Submit**. The invoice gets its number and is posted to the books.

   ![The saved draft with its Submit button](../img/en/accounting-4.jpg)

5. When the customer pays, choose **Receive payment** on the invoice.

   ![The submitted invoice with Receive payment](../img/en/accounting-5.jpg)

6. Choose how it was paid, type the bank's reference and choose **Save**.

   ![The payment dialog](../img/en/accounting-6.jpg)

7. The invoice now shows it is paid and nothing is outstanding.

   ![The paid invoice](../img/en/accounting-7.jpg)
