# Frontend

> **Built so far** (`web/`): Keycloak sign-in (authorization code + PKCE, tokens in memory), Fiori-style shell (see
> below) built from installed modules and permissions, company switcher, English/Amharic and calendar
> preference saved on the user profile, Ethiopian dates and birr formatting, and screens for home,
> companies, employees (list and add), employee self-service ("For me": my payslips, printable, and my leave with
> applying for myself), users (list, invite, roles, company access, link to an employee, deactivate) and roles
> (permissions, who holds them), salary slips (list by month, detail, submit/cancel), payroll run
> with CSV report downloads, salary structures (list, create with a try-it calculation, details) and each
> employee's salary assignments with pay values, the salary calculator; HR leave (apply, approve, cancel, balances, annual
> allocation) and attendance; Cash cashiers (balances, receipts, payments, transfers, ledger) and petty
> cash approval; Accounting chart of accounts, journals (list, details, balanced entry form) and trial balance; customers and suppliers, sales and purchase invoices with VAT and withholding (submit, cancel, receive or pay, credit and debit notes, payment history with cancel), receivables and payables ageing, open invoices at cut-over, banks (accounts, CSV statement import, reconciliation, booking charges and interest from the statement), one payment for several invoices, VAT and withholding report, profit and loss, balance sheet, general ledger, and closing (month close and reopen, year-end closing, opening balances). Styling is plain CSS with the Gebeta palette for
> now; shadcn/ui and Tailwind can come later. The OpenAPI client is hand-typed in `src/lib/types.ts`
> until client generation is set up.
>
> **UI pattern: SAP Fiori floorplans in the Fiori Horizon visual system** (chosen over Odoo and NetSuite styles; Gebeta's
> name and mark, no SAP fonts or branding). **Tokens** in `src/app.css` `:root`: canvas `#F5F6F7`, white cards and
> tables, navigation rail `#F9FAFB`, hairline borders `rgba(0,0,0,.08)`, Horizon blue `#0070F2` (hover `#0058C4`,
> active tint `#EBF5FF`) as the one accent, slate ink `#1D2D3E` and muted `#556B82`; `tabular-nums` on codes,
> numbers and dates. Icons: `lucide-react`. Building blocks in `src/ui/fiori.tsx`:
> - **Shell bar** (52 px, white): menu, Gebeta, a breadcrumb (home › group › screen), the **search** pill (⌘K /
>   Ctrl+K, `src/app/CommandPalette.tsx`: screens by name, a document by its number through `GET /api/documents/find`
>   for a user who may read it, items, customers and suppliers), the **company** pill, notifications (a dot when
>   unread), help (shortcuts) and the user menu (language, calendar, sign-out).
> - **Sidebar** (`<aside>` + `<nav aria-label="Main navigation">`, `src/app/Layout.tsx`): from 1024 px always
>   beside the page, 240 px or a 64 px rail of group icons with tooltips (200 ms), remembered in the browser; below
>   1024 px an off-canvas drawer over a 40% backdrop, with focus kept inside, Escape to close and the rest inert.
>   Settings and the collapse toggle are pinned at the bottom; the active page is a `#EBF5FF` pill in Horizon blue
>   with `aria-current="page"`. The menu and the home tiles come from the app registry `src/app/apps.ts`.
> - **Status** pills: tinted background, matching border and an icon per tone (emerald posted, amber open or in
>   approval, crimson blocked or overdue, blue information, grey neutral).
> - **Not adopted from the Horizon brief:** a slide-over drawer instead of object pages (object pages stay full pages:
>   they are linked to from search, notifications and related documents, and carry history and attachments).
> - **Launchpad** home: (replaced, see "Home page" below) tiles grouped by area, key tiles with a live figure (receivables, payables, VAT this
>   month, lock date, bank accounts, employees).
> - **List report**: filter bar in the page header, a table card with its own toolbar (title with count,
>   actions), rows that open the object page; tables collapse to label/value cards on phones.
> - **Object page**: header with title, status and key figures, actions top right, an anchor bar jumping to
>   sections; the header shrinks on scroll. Create and edit pages put Save and Cancel in a **footer bar**.
> - **Dialogs** for short tasks (pay, credit note), **message strips** for results, **object status** colors
>   (positive, critical, negative, information).
>
> Every screen uses it: Accounting (invoices and journals as list report, create page and object page; customers
> and suppliers, chart of accounts, trial balance, financial reports, ageing, banks, VAT and withholding, closing),
> Payroll (salary slips and slip object page, the payroll run as a three-step process, the calculator), HR (leave
> and attendance with dialogs), Cash (cashiers with a cashier object page, petty cash approve and reject
> dialogs) and Core (companies and employees with object pages). The withholding receipt keeps its print layout.
>
> **Edit mode** (step 27): companies (name, VAT registration, trade licence), employees (names, gender, joining
> date, TIN; record or take back a leaving) and customers or suppliers (with their own object page listing their
> invoices and open amounts) are edited in place: Edit in the header, fields become inputs, Save and Cancel in the
> footer bar. Every page is loaded on first use (`lazyRouteComponent`), so the first download stays small.
>
> **Stock screens** (step 29): items (list, create dialog, item page with edit mode, stock per warehouse and the
> valuation method), warehouses, stock entries (list report; create page per purpose with Save and post or Save as
> draft; object page with post and cancel), stock balance (filter by warehouse, click through to the ledger) and
> stock ledger per item. A Stock group on the home page shows the stock value.
>
> **Purchase orders** (step 32): list report with fulfilment percentages and state, create page, object page with
> received and billed quantities per line; Receive goods and Record supplier invoice open the stock receipt and the
> purchase invoice pre-filled from the order (`?po=<id>`).
>
> **Sales orders** (step 33): the same pattern; Deliver goods and Create sales invoice open the stock issue and the
> sales invoice pre-filled from the order (`?so=<id>`).
>
> **Reorder** (step 64): reorder levels on the item page and Stock, Reorder (`/stock/reorder`); ticked rows open a
> new purchase order pre-filled with them (`?reorder=itemId~qty~warehouseId,...`).
>
> **Credit limits** (step 65): the limit and a Credit section on the customer page (edited only with
> `core.parties.credit-control`); `CreditWarning` (`src/app/credit.tsx`) on new and draft sales orders and draft sales
> invoices.
>
> **Copy** (step 66): `?copy=<id>` on the invoice, sales order, purchase order and journal create pages fills them
> from the original (see docs/requirements/competitive-features.md #8 for what is left out).
>
> **Recurring documents** (step 67): `/accounting/recurring` (due now, make drafts; all templates) and
> `/accounting/recurring/$id`; **Repeat** on journals and invoices (`src/app/recurring.tsx`); the supplier's invoice
> number on a draft purchase invoice.
>
> **Three-way match** (step 68): the Order and goods received section and "Submit, accepting the differences" on
> purchase invoices that name an order; the billed-beyond-received warning on purchase orders.
>
> **Budgets** (step 69): `/accounting/budgets` and `/accounting/budgets/$id` (paste lines, approve, the budget
> against actual report by month and cost centre); the paste parser is `pages/accounting/budgetPaste.ts`.
>
> **Manufacturing** (step 70): a Manufacturing group: `/manufacturing/boms` (list, `new`, `$id` with the cost
> breakdown and the editor for drafts) and `/manufacturing/workstations` (list and an editor with cost components).
> Step 71: `/manufacturing/work-orders` (list, `new`, `$id` with job cards, operations and materials, plan against
> actual) and `/manufacturing/job-cards` (the shop floor; Log time takes an employee or a name, in Addis Ababa time).
> Step 72: with Stock, the work order page has Issue materials and Receive production (instead of recording them on the
> order) and a Work in progress section with each movement, linked to its stock entry.
> Step 73: `/manufacturing/maintenance` (open requests, most urgent first, or all in a period; Raise a request;
> Departments) and `/manufacturing/maintenance/$id` (log hours, use spare parts, complete with the time the machine ran
> again).
>
> **Every API has a screen** (after step 73): Payroll, Back payments (`/payroll/back-payments`: list, new, page with
> the arrears month by month, each month's tax by its own table; submit, cancel) and Income tax tables
> (`/payroll/tax-tables`); Settings, Naming series (`/settings/naming-series`) and Public holidays
> (`/settings/holidays`, by Ethiopian year; add an announced or company holiday); Leave rules from the leave page;
> Manufacturing, Job card page (`/manufacturing/job-cards/$id`: time logs with operator, Addis Ababa times and units, Log
> time, Complete, history; job-card numbers link to it); Payroll run reopens the month's run (`GET /api/payroll/runs`)
> and lists recent runs, and a second run for the same month is refused (409);
> Accounting, Fixed assets (`/assets`: register with totals; new asset; asset page with the schedule posted and to
> come, Put in use, Dispose of), Depreciation (`/assets/depreciation`: preview a month, post it, cancel the latest),
> Asset categories (`/assets/categories`) (step 81);
> Stock, Material requests (`/stock/material-requests`: list by state; new store, transfer or purchase request; object
> page with Send for approval, Approve, Reject, Stop the rest, and Issue / Transfer / Create purchase order opening a
> prefilled stock entry or order; the reorder list opens a purchase request) (step 80);
> Accounting, VAT closing (`/accounting/vat-closing`: VAT months with output, input, credit brought and carried
> forward, payable and due date; Close a VAT month with a preview, Record payment with the MoR receipt, Cancel the
> latest) (step 79);
> Accounting, Payments due (`/accounting/payment-proposal`: open supplier invoices due by a date, grouped by supplier,
> ticked by supplier or invoice, Pay ticked makes one payment per supplier) (step 78);
> Manufacturing, Downtime (`/manufacturing/downtime`: Ethiopian month or fiscal year, per-machine breakdown and planned
> hours, MTTR, MTBF, availability, labour, parts) (step 77); `lib/ethiopian.ts` gains `fromEthiopian`, `fiscalYearOf`
> and `ethiopianMonthOf`;
> Manufacturing, Maintenance plans (`/manufacturing/maintenance-plans`: progress by days or running hours, Raise due
> requests, plan editor) (step 75);
> Payroll, Piece work (`/payroll/piecework`: list, new with Fill from job cards and unrated operations, page with units
> and pay per employee) and Piece rates (`/payroll/piece-rates`) (step 76);
> Payroll, Overtime (`/payroll/overtime`: list, new with Fill from job cards, page with per-employee totals and the
> legal-limit warnings; submit pays it with the month's slips) (step 74);
> Cash settings from the cashiers page (new `GET /api/cash/companies/{id}/settings`); maintenance departments edited in
> place.
> Data hooks shared between screens (parties, items, warehouses, bank accounts, cashiers, orders) live in
> `src/lib/queries.ts`; screens never import each other.

React 19 + TypeScript (strict) + Vite, in `web/`.

## Structure

```
web/src/
├─ app/                # router (lazy routes), providers, layout (sidebar, top bar), app registry (apps.ts), help,
│                      # and shared pieces: FormCheck, DateField, Units, Lifecycle, chatter, history, attachments,
│                      # print, Problem, UnsavedGuard, CommandPalette
├─ ui/                 # building blocks: fiori.tsx (pages, lists, dialogs, status), SearchSelect, Paged, PdfPages, Qr
├─ pages/              # one folder per area (accounting, selling, buying, stock, hr, payroll, cash, manufacturing, …);
│                      # screens never import each other
├─ lib/                # API call and hand-typed DTOs (api.ts, types.ts), auth, rights, queries (shared data hooks),
│                      # Ethiopian calendar and formatting, life cycle steps, units, matching, sorting, theme
├─ i18n/               # en.json, am.json (texts.test.ts keeps them the same)
└─ app.css             # tokens and every style, in layers: Horizon, the frame, calm, dark, sheet
```

## Shared building blocks

| Piece | Where | What it does |
|---|---|---|
| `ListReport`, `FilterBar`, `FilterField` | `ui/fiori.tsx` | A list with filters in the header, search, paging and sorting; rows open the record |
| `ObjectPage` | `ui/fiori.tsx` | A record as a sheet: action bar, life steps as a status bar, key figures, sections as tabs, side panel |
| `DynamicPage` | `ui/fiori.tsx` | A page; when its body is a `<form>` it is drawn as one sheet with its buttons in the bar above |
| `Dialog`, `confirmAction`, `More` | `ui/fiori.tsx` | Sheet-style dialogs, one confirmation question, the overflow menu of a bar |
| `ObjectStatus`, `statusTone`, `MessageStrip`, `flash`, `PageLoading` | `ui/fiori.tsx` | Status pills, messages and the loading shape |
| `LifeSteps`, `documentSteps`, `stateSteps` | `ui/fiori.tsx`, `lib/lifecycle.ts` | A document's life as steps |
| `SearchSelect` | `ui/SearchSelect.tsx` | Searchable choice of a linked record (customer, item, account, employee) |
| `Paged` | `ui/Paged.tsx` | A long table outside a list, 25 rows at a time with a search |
| `FormCheck`, `FormRule` | `app/FormCheck.tsx` | Names every missing or wrong field on Save, from `required`, `min`, `max`, `pattern` and `FormRule` |
| `DateField`, `formatDate`, `formatMoney` | `app/DateField.tsx`, `lib/ethiopian.ts` | Dates in the reader's calendar; amounts in birr |
| `Qty` | `app/Units.tsx` | A quantity with its unit |
| `historySection`, `attachmentsSection` | `app/history.tsx`, `app/attachments.tsx` | Changes and files, shown in the record's side panel with its notes (`app/chatter.tsx`) |
| `UnsavedGuard` | `app/UnsavedGuard.tsx` | Asks before leaving a form with unsaved changes |

Screens are written per document. There is no generic metadata-driven form.

## Apps by role

The UI is split into focused workspaces, not one giant menu:
- **Desk** for accountants, HR, store keepers (full lists and forms).
- **Self-service** for employees: payslips, leave, attendance, expense and per diem requests.
- **Cashier** screens: balances, petty cash requests, top-ups, transfers.
- **Approvals inbox** for managers, across all modules.

## Rules

- Server state only through TanStack Query; no copying server data into global stores.
- Fields carry their own rules (`required`, `min`, `max`, `pattern`, and `FormRule` for rules across fields);
  `FormCheck` reports them on Save. The server is still the final check, and its refusal is shown through `Problem`.
- Permissions come from the API (`permissions` on `/api/me`, tested with `can()` in `lib/types.ts`) and only hide or
  disable UI; the server enforces them.
- All text through i18next, in English and Amharic; no hard-coded strings.
- Accessible by default: keyboard navigation, visible focus, a label on every field (see "Look" for what is measured).
- Colours only through the tokens in `app.css` (light and dark); never a raw hex in a screen's styles.

## Auth

- OIDC Authorization Code + PKCE against Keycloak (`oidc-client-ts`).
- Access token in memory, silent refresh; never in localStorage.

## Lists with many rows

Every `ListReport` searches and pages the table it renders (`useTableTools` in `web/src/ui/fiori.tsx`), so no page has to:
a search box in the table toolbar (or the page's own `type="search"` filter, which then stays alone), "/" to jump to it,
and a pager under the table ("1–25 of 715", 25/50/100/all rows per page, remembered per viewer in local storage). A row
with the class `detail` (an expanded row) goes with the row above it. Lists of fewer than 10 rows show neither. The page's
own filters (status, month, employee) still decide what the table holds; search and paging only act on what it shows.

A click (or Enter) on a column header sorts the list by it, again the other way (`aria-sort` and an arrow show which).
Amounts and quantities sort by value, dates by the day they are (Ethiopian, Gregorian or both, `web/src/lib/sortKey.ts`),
other text in natural order (SAL-2019-00009 before SAL-2019-00010), empty cells last. In the "both" calendar a date is
written with a line break before the Gregorian date; a list cell holding only a date shows it on two lines, the
Gregorian one in grey, and everywhere else the break reads as a space.

## Filters in the page address

`DynamicPage` (so every list report and report page) keeps the filters of its header in the address, as `?list=…`
(`ui/useListAddress.ts`, `lib/listAddress.ts`), with nothing to do in the page itself. Back, a reload and a copied link bring
them back. Only what differs from the page's own first values is written, by a filter's place in the filter bar, so a link works
in both languages; moving filters around in a page makes older links to it point at the wrong filter. A list report adds its
search, sorting, page and saved view; a `role="tablist"` in the header adds its tab. A page that already keeps its tab in the
address marks the tab list `data-address="own"`. The choice replaces the current address, so Back still leaves the page.

## Fields to type in, dates, and what a form still needs

- **`SearchSelect`** (`ui/SearchSelect.tsx`) for a list that can be long (customers, items, employees, accounts). It is used exactly
  like `<select>`, with the same options, and is typed in: every word typed must be in the option, or in its `data-search` (a TIN).
  Amharic letters of one sound (ሀ ሐ ኀ, ሰ ሠ, አ ዐ, ጸ ፀ) count as the same (`lib/match.ts`). `create` adds a last choice for what is not
  there yet; `app/NewParty.tsx` is the dialog for a customer or supplier, placed beside the document's form, not in it.
- **`DateField`** (`app/DateField.tsx`) for every date, in place of `<input type="date">`. People who chose the Ethiopian calendar, or
  both, type it (9/4/2019, 9/4, Tahsas 9 2019, ታኅሣሥ 9 2019) or pick it in an Ethiopian calendar; the others get the browser's date
  field. The value is the Gregorian date either way. Months (`type="month"`) are still the browser's.
- Both keep the real select or date input in the form, out of sight, with the value; the text box over it is marked `data-helper`, and
  the filters in the address and the unsaved-work question leave it alone.
- **What is missing** (`app/FormCheck.tsx`): Save is not greyed out because something is missing. Put `required`, `min`, `max` or `pattern`
  on the fields, and `<FormRule ok message>` in the form for what is not one field (a line with an amount, debit equal to credit).
  Pressing Save marks each field, names them in one message and goes to the first.
- **Invoice totals** while typing come from `POST /api/accounting/invoices/totals`, which works them out with the same code as saving and
  saves nothing. Tax rules are not repeated in the browser.

## Unsaved work

`app/UnsavedGuard.tsx` watches the forms of every page in the shell. Leaving one that was changed and not saved (a link, Back,
closing the tab) asks first. Use a `<form>`, save with `useMutation`, and put the buttons in the footer, and it works by itself:
a save that goes through lets the page move on, a failed one still asks. Fields outside a form are not watched. A form whose
content is nothing to lose takes `data-unsaved="ignore"`.

## When a screen fails

`app/Problem.tsx`: a screen that fails shows a plain message in its place, with the menu still there; an address no screen has
says so. Both are the router's defaults, in both languages.

## Dialogs and the sidebar

Every `Dialog` closes the same three ways: the × in its header, Escape, and a click outside it. A click outside first asks
before throwing away anything typed into it (any input event in the dialog marks it changed). The ⌘K search closes on
Escape, a click outside, or its own close button (× on a phone, where there is no Escape key).

The sidebar stays where it is while the page scrolls. One group is open at a time (an accordion, remembered). When the
groups and the open group's screens do not fit, the menu scrolls, with a thin bar that says so, and it keeps the page you are
on in view. Settings is the last group of the same list; the ☰ button in the top bar shrinks the sidebar to a
rail of icons. "Find a screen" at the top filters the whole menu; Enter opens the first match and Escape clears it. In the
phone drawer the menu may scroll, as a drawer does.

## Density

Type is 14 px throughout, as in Fiori. From 1024 px wide the app uses Fiori's compact density: 32 px table rows, fields and
buttons, tighter form, page and dialog spacing, and pages that use the whole width. Below 1024 px (tablets and phones) the
roomier touch sizes stay. All of it is in the "Density" block at the end of `web/src/app.css`.

**Nothing distorted at 1280, 820 and 390 px** (last block of `app.css`). `formatDate` joins a date with no-break spaces, so it
stays on one line. A list wider than its card scrolls sideways with its last column (status, buttons) in sight. Lines of a document
being written keep readable field widths on a tablet and phone. `.receipt` is every document printed on A4; the till's 80 mm receipt
is `.till-receipt`, and the two must not share a name. `texts.test.ts` fails when a screen asks for a text that does not exist.

## Full-screen pages

The restaurant's till (`/pos`) and kitchen display (`/kds`) are shown without the shell bar and the menu: the root route leaves the layout out for these two paths. They share
`pages/pos/screen.css` (the bar on top, a page as high as the screen), have targets of at least 44 px, switches for language and full screen, and a way back to Gebeta. The till keeps what it
shows in the address (`?table=`, `?order=`, `?tab=`), so the back button and a reload work. Signing in again after a reload replaces the page in the browser's history.

## Print designs

Every document people sign on paper prints from the shared voucher (`web/src/pages/vouchers/Vouchers.tsx`): the company
with its TIN and VAT number, the title in English and Amharic, the number, the date in both calendars, the lines, the
amount in words in Amharic and English when there is a money total, signature boxes, and a DRAFT or CANCELLED watermark.
A4, one page for a short document, no menus, rows and signatures never split across pages.

| Document | Route | Opened from | Signatures |
| --- | --- | --- | --- |
| Journal, payment, cash and purchase vouchers; withholding receipt; payslip; party statement | existing | their pages | — |
| Goods receiving note / store issue voucher / delivery note / stock transfer voucher / count adjustment | `/print/stock-entry/$id` (by the entry's purpose and party) | stock entry | delivered by, store keeper, inspected by, approved … |
| Purchase order | `/print/purchase-order/$id` | purchase order | prepared, approved, supplier's acceptance |
| Sales order | `/print/sales-order/$id` | sales order | prepared, approved, customer's acceptance |
| Store or purchase requisition | `/print/material-request/$id` | material request | requested by, head of department, approved, store keeper or purchaser |
| Transport order and waybill | `/print/transport-order/$id` | transport order dialog | dispatched by, driver, received at destination, approved |
| Per diem or expense claim | `/print/claim/$id` | claim | claimant, head of department, approved, cashier |
| Advance request (with the undertaking to account for it) | `/print/advance/$id` | advance | requested by, head of department, approved, cashier |
| Clearance certificate with the final settlement | `/print/separation/$id` | separation | HR, finance, employee |
| Disciplinary action letter | `/print/discipline/$id` | disciplinary actions list ("Letter") | HR manager, employee's receipt |
| Guarantor's undertaking / guarantee confirmation letter | `/print/guarantee/$id` | guarantees list | guarantor, witnesses, HR / HR and general manager |
| Promotion or transfer letter, one page per employee | `/print/job-change/$id` | promotions and transfers | HR manager, general manager, employee |
| Internal vacancy notice / competition ranking sheet | `/print/vacancy/$id` | internal vacancies | HR manager / committee and HR manager |
| Education commitment agreement | `/print/training-commitment/$id` | training commitments | employee, guarantor, witnesses, HR manager, general manager |
| Request for quotation / quotation comparison | `/print/rfq/$id` | requests for quotation | purchaser / committee and purchaser |
| Pro-forma invoice | `/print/quotation/$id` | sales quotations | prepared, approved |
| Customer advance receipt | `/print/customer-advance/$id` | customer advances | prepared, received |
| Asset handover (loan) form | `/print/asset-loan/$id` | asset loans list | handed over, borrower, approved, returned and checked |

## The file viewer

`web/src/app/FileViewer.tsx` shows PDFs and pictures in a dialog: `<FileViewer path name type onClose />`. PDFs are drawn by **pdf.js** (`pdfjs-dist`, Apache-2.0), because a
browser's own viewer shows nothing inside a page on Android. It is loaded only when a PDF is opened; its fonts and decoders are served by us from `/pdfjs/` (`vite.config.ts`).

- Files come from strangers. Pages are drawn as pictures: scripts, links and forms in a PDF do nothing. Keep `pdfjs-dist` at **6.2.108 or later**: 5.6 to 6.1 let a malicious
  PDF run code (GHSA-hq66-cqwq-w95j). Run `npm audit` before every release.
- The type of the file comes from the record, never from the bytes, so a web page cannot pass for a PDF in the new tab.
- Pages are drawn when they come near and released when they are far.
- Its package asks for Node 22; that concerns drawing PDFs on a server, which we do not do. The build works on Node 20, with a warning from npm.

## Wide lists

On a laptop (1024–1500 px) every amount of a list has to be in sight without scrolling. Use `formatAmount` in a list whose heading, total or hint names the currency,
`.cell-note` for a note under an amount and `.cell-button` for a button under a status. The last column stays at the edge when a list scrolls.

## Home page

`pages/Home.tsx` shows, in this order: what waits for the reader, the company's figures, their favourite screens and the pages they opened last. The menu
lists every screen, so the home page no longer does; someone with 12 screens or fewer still sees them all as tiles.

- **Waiting for you** (`pages/home/useWaiting.ts`) reads the same lists as the screens, and only those the reader may both read and act on: orders, requests,
  quotation prices, leave, claims, advances and letters to approve, letters sent to them, overdue letters, customers and suppliers past due, and drafts. A heading
  opens the screen with its filters set (`?list=`). To add a kind, add a `source` there and its name under `home.groups`.
- **Favourites and recent pages** (`lib/visits.ts`) are kept in this browser, per user (recent pages also per company). They do not follow the user to another computer.

## Page title, rows and document lines (`app/pageWatch.ts`)

The shell watches the page and does three things for every screen:

- The browser tab takes the page's `h1`. A page can give a shorter or more discreet one with `tab` (a letter uses its number, not its subject).
- A `tr.navigable` can be reached with Tab and opened with Enter. A row that opens a page of its own has a real link instead (`className="row-link"`, with
  `stopPropagation` so the row's own click does not open it twice), which also opens in a new tab.
- The cells of an `.edit-table` get the name of their column, so on a phone each line is a card.

## Buttons of a list and a document

- A list's toolbar has one solid button, named after what it makes ("New sales invoice"). Mark the others `secondary`.
- "Cancel" alone means leaving a form. Cancelling a document says which ("Cancel invoice", `cancelDoc.*`) and sits in `<More>`, with `data-confirm` for the question.
  Do not add `window.confirm` to it: that asks twice.

## Phones and long tables

- `FilterBar` keeps the first field and folds the rest behind "Filters", which says how many are set.
- List rows become short cards; a cell holding only "—" is left out.
- A long table outside a `ListReport` goes in `ui/Paged.tsx` (25 rows at a time, with a search).

## Messages in both languages

The server writes an inbox title as "English · Amharic: number"; `lib/bilingual.ts` shows the reader's half. Alerts people define themselves keep the name they gave.
