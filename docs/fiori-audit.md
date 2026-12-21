# SAP Fiori (Horizon) audit of the web app

Checked against the SAP Fiori design guidelines (Horizon theme), November 2026, on the demo company in a browser at
desktop and phone widths. ✓ follows Fiori · ✎ fixed in this audit · ⚠ deliberate difference.

| Area | Fiori asks | Gebeta |
| --- | --- | --- |
| Shell bar | Logo and title, breadcrumb, search, notifications, help, user avatar; white in Horizon | ✓ |
| Side navigation | Top-level items with icons, expandable sub-items, collapsible to icons, selected item marked | ✓ one group open at a time; the menu scrolls when it does not fit, keeping the current page in view; ✎ group titles in sentence case |
| Launchpad | Tiles 176 × 176 (148 × 148 on a phone), title, subtitle, key figure at the bottom | ✎ back to the standard size and layout |
| List report | Dynamic page title with variant management, filter bar with adapt filters, table toolbar with title and count, search, table settings, row navigation chevron | ✓ views, adapt filters and table settings on every list; plus search, sorting and paging |
| Tables | Column headers in sentence case; numbers right-aligned; status as object status | ✎ headers no longer in capitals; ✓ the rest |
| Buttons | 36 px (cozy), semibold; one emphasized action per area; transparent buttons in table toolbars | ✎ size and weight; ✎ table toolbar buttons transparent |
| Dialogs | Title, content, a footer with the emphasized action first and a transparent Cancel/Close | ✎ every dialog has a footer (Close when it has no buttons of its own); ✎ Cancel transparent |
| Confirmation | A message box before a destructive action (cancel a document, delete) | ✎ every "Cancel" of a document (28 buttons) asks first; ✎ leaving a dialog with typed input asks in the same Fiori box |
| Messages | Message strip for information, warning and error on the page; message toast for a short success | ✎ dismissible success messages are toasts, bottom centre, closing after 4 s (hover keeps them) |
| Forms | Labels above fields, required asterisk after the label, errors in a message strip | ✓ |
| Object page | Header with key figures, anchor bar, sections, footer toolbar for Save/Cancel | ✓ |
| Dates and numbers | Locale formats, numbers right-aligned | ✓ Ethiopian and Gregorian dates; ✎ two lines in lists |

## Deliberate differences

- **× in the dialog header.** Fiori closes dialogs from the footer only; the × was asked for by the users and stays, next to
  the footer's Cancel/Close.
- **ETB before the amount** ("ETB 13,000.00"). Fiori's object number puts the unit after; Ethiopian invoices and banks write
  the currency first, and Ethiopian practice comes first.
- **Font.** SAP's "72" font is not openly licensed for this use; Inter / the system font is used, with Noto Sans Ethiopic or
  Nyala for Amharic.
- **Gold for the selected menu item**, the company colour, where Horizon uses blue; brand colours are allowed by the theme.

## Completed after the audit

- **Saved views (variant management)**: the view menu by the page title ("Standard ⌄"): save the list as it is (filters,
  search, sorting, columns, rows per page, which filters show) under a name, open the list with a default view (★),
  switch views, and manage them (default, delete). Standard brings the page's own filters, columns and order back.
- **Adapt filters**: choose which filter fields the list shows (a hidden filter keeps its value); reset the filters.
- **Table settings**: show or hide columns and move them up or down; reset columns.
- **Illustrated messages**: an empty list or search shows a picture above its message.

All four are on every list report (`ListReport` in `web/src/ui/fiori.tsx`), kept per viewer in the browser
(`gebeta.views.*`, `gebeta.columns.*`, `gebeta.filters.*`); they do not follow a user to another computer yet.

## Still different

The "72" font and icon font (licensing); views kept in the browser rather than on the server.
