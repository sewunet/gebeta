# Walkthrough findings

What came up while making the step-by-step screenshots of the user manual: each flow was done as a user would, in the demo
company, in English and in Amharic (`website/manual/user/img`). **Fixed** items are corrected in the code; the others are
suggestions, in order of how much they would help a user.

## Fixed

| Where | What was wrong | Fix |
|---|---|---|
| Every dialog opened from another dialog (`ui/fiori.tsx`, `Dialog`) | Hiding a dialog to show the next one counted as the user closing it, so the page forgot the record. On a quotation, *Accepted: make the order* opened an empty dialog and its button did nothing. | `onClose` is called only when the user closes the dialog (×, Escape, a click outside), not when the page hides it. Escape lets the page close the dialog. |
| Demo data, price lists (`src/Tools/Gebeta.Demo/DemoVolume.cs`) | Every item had a made-up price, flour too: 661 birr a 50 kg bag against a cost of 4,302, so every flour quotation showed a margin of −640 %. | The factory's products are priced at what the demo sells them for (flour 5,650, pasta 1,950, bran 1,300); the demo database was corrected the same way. |
| Cashier's book (`CashUseCases.cs`) | Entries were listed in the order they were typed, with the balance stored when each was saved. A receipt dated earlier than the last entry showed out of date order and the balance jumped. | The book is in date order and the running balance is worked out in that order (`CashTests` checks a back-dated receipt). |
| Cashier's book, Amharic (`CashierDetail.tsx`) | The *Type* column showed `Receipt`, `Payment`, `TransferIn` in English. | The kinds are translated (`cash.kinds`). |
| Restaurant till (`pos.css`) | At 1,280 px the floor of the demo restaurant (36 tables, 12 columns) was wider than the space beside the order panel, so tables were cut off on the right. | Table tiles are narrower (at least 64 px) and their small text wraps; the floor fits, and a wider floor scrolls. |
| Amharic text (`am.json`) | *Submit* was አቅርብ on most documents but አስገባ on the job card, the fleet forms, the rights of a role and *Checks before submit*. | One word everywhere: አቅርብ (ማቅረብ, ከማቅረብ በፊት). |
| User manual | Page titles differed from the menu: *Letters*, *Stock* and *Administration* in English, three in Amharic. | The pages and the manual's menu headings use the app's names (*Documentation office*, *Inventory*, *Settings*; Overview, Operations, Finance, People, System). |

## Suggestions

1. **Items, accounts and other master data have no Amharic name.** In Amharic every screen is translated, but the item
   (`COFFEE · Coffee beans, roasted`) and the account (`4100 · Sales`) on an invoice stay in English. Departments and
   holidays already have a second name; items, item groups, warehouses and accounts would need one too, shown when the user
   works in Amharic and printed on Amharic documents.
2. **A negative margin goes out without a word when the item group has no minimum margin.** Only *Consumables* has a
   rule in the demo, so a quotation sold far below cost was sent with no warning. Warn on any line below cost, whatever the
   rules, and suggest setting a minimum margin for the group.
3. **Payroll lets a negative net pay through.** In the demo run *Checks before submit* lists EMP-00202 with a net pay of
   −574.24, because a canteen deduction of 1,100 is more than the pay. The check marks it *Error*, but the run can still
   be submitted. Refuse to submit a run with a net pay below zero. Stopping each deduction at the legal limit and carrying
   the rest to the next month waits on the rule itself: the cap of one third of the wage (Labour Proclamation 1156/2019,
   believed Art. 59) is still to be checked with a labour expert (`docs/requirements/competitive-features.md`).
4. **The cashier's book is squeezed beside *Quick actions*.** *Resolved: the Quick actions panel is gone (one action bar, sections as tabs); the book has the full width.* Six columns in about 650 px: the description wraps a word to
   a line and the newest entry is at the end of a long list. Put *Quick actions* above the book on this page (or let the
   book use the full width), and open the book at its last page or offer newest first.
5. **The other account of a cash receipt is typed as a code.** The user has to know that employee advances are `1310`.
   Use the account picker of the journal entry, with the usual accounts for a receipt (advances, sundry income, deposits)
   first.
6. **A new employee has no joining date.** *Add employee* leaves *Joined* empty; today's date would be the right default
   for most hires, and it drives leave, probation and severance.
7. **A back-dated cash payment can make an earlier day negative.** Now that the book is in date order, a payment dated
   before the receipts that funded it shows a negative balance on that day. Check the balance on the payment's date, not
   only today's.
8. **The *Savings and loans* tiles show for a company without members.** In the demo the savings data belongs to the
   savings institution (`?institution=sacco`), yet Abay Food Complex shows the module with 13 screens and nothing in them.
   Hide a module's menu where it is not set up, or say on its home page where its data is. (The savings walkthrough was not
   recorded for this reason.)
9. **Master data and test entries in the demo.** The *Factory gate sales* cash book has two receipts of 700,000 and
   900,000 described as `yes` and `90 hjhjh` (CR-2019-00068, CR-2019-00069). They look like someone's tests: cancel them
   before the demo is shown, and see suggestion 1 for the English names (*Bran sold at the gate*, *Fertiliser
   application*) that show in Amharic.
