# Assets module

> **Built so far** (step 81, `src/Modules/Assets`, schema `assets`): asset categories, the asset register, monthly
> depreciation runs posted to the general ledger, and disposal. Runs on Core alone; with Accounting installed, runs and
> disposals are posted through `AssetJournalRequested` (source `Assets`, once per source) and a cancelled run is
> reversed through `AssetJournalCancelled`. Replaces the custom `asset_disposal`, `disposal_method` and `sub_asset`.

## Categories

`/api/assets/categories`: a code and name, the three accounts (asset 1500, accumulated depreciation 1590, depreciation
expense 6600 by default, all in the Ethiopian chart), a default method (straight line over a life in months, or
declining balance at a yearly rate) and the **income tax class**: buildings and structures, intangibles, computers and
software, other business assets, or not depreciated (land). The class is kept for the tax depreciation report (not yet
built); the rates of Income Tax Proclamation 979/2016 and its regulation (5% and 10% straight line; 25% and 20% on the
pooled written-down value) are in `docs/ethiopia.md`, **to be verified**.

## The register

`/api/assets/assets` (`AST-<FY>-#####`): description, category, in-use date, cost, residual value, method and life (from
the category unless given), depreciation start (defaults to the in-use date), tag number, location, custodian, parent
asset (sub-assets) and purchase reference. **Registering posts nothing**: the cost reaches the asset account through
the supplier's invoice line (account 1500 or the category's asset account) or the opening balances at cut-over. An
asset brought in at cut-over carries the depreciation the old system charged (`openingAccumulatedDepreciation`, which the
opening balances put on 1590). Draft → in use (submit). An asset can be cancelled only while nothing has been
depreciated in Gebeta; afterwards it is disposed of (write-off). `GET /register?companyId` totals cost, accumulated
depreciation and book value by category for the assets held, to agree with accounts 1500 and 1590.

## Depreciation

A run covers one accounting month: an Ethiopian month for companies on the Ethiopian fiscal year (Pagume goes with
Nehase, as in Accounting), else a calendar month. `GET /depreciation/preview?companyId&date` shows what the month would
charge; `POST /depreciation` posts it (`DEP-<FY>-#####`) with one journal: each category's expense account debited and
its accumulated depreciation credited, dated the month's last day. Months post in order, one per month (a unique index
and a row lock on the latest run); only the latest can be cancelled (with a reason), which takes its charges off the
assets and reverses the journal.

- **Straight line:** what is left (book value less residual value) spread over the months left of the life, counted
  from the depreciation start. Cents even out month to month and the last month lands exactly on the residual value; an
  asset brought in at cut-over continues from its brought-in depreciation.
- **Declining balance:** a twelfth of the yearly rate on the book value each month, never below the residual value.
- A charge starts in the month of the depreciation start, in full (no part-month); none in the month of disposal.

## Disposal

`POST /assets/{id}/dispose` (`date, method: Sale | Scrap | Donation | WriteOff, proceeds?, proceedsAccountCode?,
reason?`): depreciation must be posted up to the month before, and the date must be after the last month depreciated.
The journal debits accumulated depreciation and the proceeds account (bank, cash or receivable), credits the cost, and
books the difference as a gain (4250) or loss (6950). Only a sale has proceeds. A sale invoiced to the buyer: post the
invoice line to a clearing or receivable account and use it here as the proceeds account.

**Moves and loans** (step 85). `POST /assets/{id}/transfer` (`date, location, custodian, reason?`) moves an asset in use to
another location or custodian and keeps the move as history (`GET /assets/{id}/movements`). `POST /loans` (`assetId,
borrowerCompanyId? | borrowerName, startDate, expectedReturnDate?, remark?`) lends it, numbered `ALN-<FY>-#####`, to a sister
company in Gebeta (which then sees it as borrowed in, `GET /loans?companyId=`) or to an outside party. Unlike the old
`asset_borrowing`, which moved the asset into the borrowing company, the asset stays on the owner's register and books and
keeps depreciating there. While on loan it cannot be moved, disposed of or cancelled, and it cannot be lent twice (one open
loan per asset, enforced in the database). `POST /loans/{id}/return` (`date, condition?`) and `/cancel` (`reason`, for a loan
entered by mistake) close it; only people with access to the owning company do. A loan past its expected return is overdue;
the Asset loans page lists overdue loans first.

Permissions: `assets.assets.read`, `assets.assets.create`, `.edit`, `.submit`, `.cancel` (categories and register), `assets.depreciation.post` and `.cancel` (runs and
disposal). Role: Asset Accountant.

## Not yet

The income tax depreciation report by pool; revaluation and impairment; creating the asset from the purchase invoice line; capital work
in progress; part-month depreciation; cancelling a disposal; marking an asset pledged as collateral for a loan (`collateral_type` itself turned out to be the collateral of employee guarantees, built in HR, step 100).
