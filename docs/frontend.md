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
>   unread), help (shortcuts, and the user manual at the page of the screen's menu group: `src/app/help.ts`) and the
>   user menu (language, calendar, sign-out).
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
> - **Object page**: header with title and status, the record's **life as steps** and its key figures, actions top right,
>   then its sections as **real tabs** (one shown at a time); the header shrinks on scroll. Create pages are **forms in
>   steps** with Cancel, Back and Next, and Save in a **footer bar**.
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

## Look

The frame (the block "The frame" at the end of `web/src/app.css`, which overrides the Horizon tokens above it): a **navy
sidebar** (`#0D2847`) the full height of the screen, with Gebeta's mark, name and the current company at its top, the groups
under headings (Overview, Operations, Finance, People, System; `SECTIONS` in `src/app/Layout.tsx`), and the page you are on
as a filled blue pill. Beside it a 56 px white **top bar**: menu, the search on the left, then the company, notifications with
the number unread, help, and who is signed in (initials, name and first role). Pages sit on a cool grey canvas (`#F2F4F8`)
in white cards; the **page title** has where it is under it (home › group › screen and the favourite star, given by the shell
through `ShellTrailContext` in `src/ui/fiori.tsx`; a page's own breadcrumb takes the screen's place). An object page's
sections are tabs in a white strip, underlined in blue (`#1A6FE0`). Secondary buttons are white with a grey edge; status pills
are a soft tint without an edge.

**Calm** (the last block of `web/src/app.css`, chosen with the ui-ux-pro-max skill in `.claude/skills/`): a quieter palette (blue
`#2456C8`, sidebar `#111C2E`), borders rather than shadows, empty parts of a record as one quiet line, no counts in the sidebar.

**One action bar.** A record's actions are its header buttons and `<More>`; there is no panel of tiles beside the sections.
The first filled button in the bar is the next step and the only one drawn filled (any later filled button looks secondary);
deleting is red text, never a red block. Extra actions a page passes as `quickActions` on `ObjectPage` (weigh cane from a field,
print a gate pass, a season report) show as plain buttons after the page's own; those that only jumped to a section are left out,
since the tabs do that.

**Life steps.** `ObjectPage` and `Dialog` take `steps` (`LifeStep[]`, drawn by `LifeSteps` under the title): every step reached
ticked, the next one outlined to match the filled button, a stop (cancelled, rejected, lost, written off) crossed in red. A
submittable document uses `documentSteps(t, status, { end })` from `src/lib/lifecycle.ts` (Draft › Submitted › and the end in
view, such as Paid); one with a longer path describes it with `stateSteps(t, labels, state, at, stops)`, mapping each state to the
milestone it has reached (a purchase order: Draft › Submitted › Received › Billed; a work order: … › Started › Completed). The
words for milestones are under `steps.*`.

**Tabs.** An object page with more than one section shows them as tabs (`role="tablist"`, arrow keys, Home and End), one panel
at a time; the tabs wrap onto a second line rather than scroll. The open tab is the address's `#fragment`, set through the router
with a replace, so a link, a reload or Back opens the same tab; signing in keeps it (`returnPath` in `lib/institution.ts`). A
section's own heading is hidden on screen (the tab names it) and every section prints, one after the other.

**Forms as one sheet** (like an Odoo form; the "Sheet" block at the end of `web/src/app.css`). A page whose body is a `<form>` is
a form page (`DynamicPage` finds it): the form is one white sheet, and the page's footer buttons ride in the page header above it
(`.control-bar`, sticky with the header): the form's own buttons first, the filled one leftmost, then Cancel. Inside the sheet each
`section.object-section` is a group under a quiet heading, `.form-columns` lays fields out in two columns with the label beside its
field, fields are an underline, an edit table is a plain list with *Add a line* as a link, and a section with `sheet-totals` sits at
the bottom right. Nothing in a form needs to change for this. `useStepFlow`, `useFormSteps`, `FormStepper`, `FormStep` and
`FormStepFooter` once drew forms in steps; they keep their names and now draw the whole form at once.

**Records as a sheet**, in every module: `ObjectPage` draws the actions on the left of a bar above the sheet and the life steps as
a status bar on its right (the state the record is in, highlighted); in the sheet the record's name large, its key figures as boxes
at the top right, its other sections as tabs; and beside the sheet (from 1440 px, below it on a narrower screen) the side panel
(`app/chatter.tsx`): a box to log a note, the Attachments section, and one feed of notes and changes, newest first. Sections marked
`aside` (History and Attachments, from `historySection` and `attachmentsSection`) go to the panel; their `recordId` names the record
for its notes. Notes are Core's (`/api/notes`): whoever may read the record (its module's `IRecordPermissions`) reads and writes
them; a note is a log, never changed. A table wider than the sheet scrolls sideways inside it.

**Dialog forms** (`.dialog-form`) are small sheets: a label holding one field shows beside it, the field is an underline, and the
dialog's buttons are on the left with the main one first. A label with more in it (a hint, two fields) keeps its own layout.

**Dark** (the "Dark" block at the end of `web/src/app.css`): the user menu's *Appearance* is Light, Dark or As device
(`src/lib/theme.ts`; kept in the browser under `gebeta.theme`, per device; "as device" follows `prefers-color-scheme` and its
changes). An inline script in `index.html` applies it before the page draws, so it never flashes white. It sets
`data-theme` and `color-scheme` on `<html>`; the dark layer redefines the tokens (`--bg`, `--surface`, `--surface-2`, `--ink`,
`--muted`, `--line`, `--field-line`, `--accent`, `--on-accent`, and the status pairs `--pos-*`, `--crit-*`, `--neg-*`, `--info-*`)
and the few rules that had a raw light colour. Desaturated slate, not inverted: text pairs at least 4.5:1, field borders 3:1. A
filled button is light blue with dark text (`--on-accent`), since white on a dark-mode blue fails. It is screen only: printing is
always light, and paper previews (receipts, vouchers, letters, payslips, PDF pages, the QR code) keep light tokens. The till and
the kitchen display keep their own colours. **Write new styles with the tokens**, never a raw hex: a raw light colour shows as a
white patch in dark mode. The pro-max audit has a dark run (`THEME=dark`) that measures every pair.

**Checked against the ui-ux-pro-max rules** (its `references/quick-reference.md`, measured on every screen at 1366 px and 390 px):
no text under 12 px; every pointer target at least 24 × 24 px, and 44 px to tap with text in fields at 16 px on a phone or touch
screen (smaller makes iPhones zoom in); one filled button per bar; headings without a skipped level; every field labelled
(a field in a table row takes `aria-label` with its column's name); `prefers-reduced-motion` stops animation and smooth scrolling
everywhere. After a page change, focus moves to the page (`main`) unless the page put it in a field. A record that is loading
shows `<PageLoading />` (the shape of a page in grey), not a line of text. On a phone, step bars keep the name of the step you are
on; the others stay readable to screen readers.

## The ERPNext form body

Every module uses ERPNext's form body (`docs/erpnext-parity.md`) under Gebeta's own header. The
Sales Invoice (`pages/accounting/invoices/InvoiceDetail.tsx`, `InvoiceCreate.tsx`) is built from
`ui/DocForm.tsx` as a whole. The other modules get the same body in two ways:

- **From the stylesheet.** Every `ObjectPage` sheet and every `.form-page` create or edit form
  shows labels above bordered fields, sections split by a line, and tables in the grid style. You
  write the usual `section.object-section` with `.form-columns`; nothing changes in the page.
- **`ChildTable` for the lines of a form.** Lines to add, remove and reorder use `ChildTable`, with
  `withoutRows(rows, gone, blank?)` and `movedRow(rows, from, to)` from `ui/DocForm.tsx` for Delete
  and Move. `blank` keeps one empty line where a form needs one. A fixed list to fill in (the
  receipt's own lines, or every employee) passes `readOnly` and keeps its inputs in the cells. A
  `.edit-table` stays only where a line opens a sub-row, such as the batches of a stock entry, or
  where a long list is paged.

- **Gebeta's own parts**, kept as they were by the user's decision:
  - A record's `actions` go in the bar above the sheet: the next step filled, the rest secondary,
    and seldom-used or irreversible ones under `More`. `steps` (`documentSteps`) draws the status
    bar beside them.
  - The sheet opens with the record's name, its `subtitle`, its `status` pill and its `kpis` as
    boxes.
  - A new or edited form's buttons go in `bar`, under the title (`FormStepFooter`: Save and submit,
    Save draft, Cancel).
  - `recordId` and `asides` (attachments) make the side panel, with notes, files and activity. It
    sits beside the sheet from 1440 px and below it on narrower screens.
- **The ERPNext body:**
  - `tabs`: each `FormTab` holds `FormSection`s. A section has a heading (optional), then `columns`
    (each entry is one column of `Field`s, stacked) or `content` across the width. Labels sit above
    their fields. A section can fold (`collapsible`) only if nothing in it is required. Pass `form`
    to make the tabs one HTML form; its buttons call `steps.finish(...)` from `useFormSteps`.
  - `Field`: a label with a read-only `value`, or a label around an input (`children`); `required`
    draws the red star.
  - `ChildTable`: ERPNext's grid, with a tick box, the row number, the columns and a pencil that
    opens the row editor (every column with its label, plus Move up, Move down and Delete row).
    Below the grid are Add row and Delete for the ticked rows. Columns marked `editorOnly` show only
    in the row editor. `footer` puts a total under its column. On a phone each row becomes a card.
  - `connectionsTab(t, id, number)` adds the Connections tab.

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
