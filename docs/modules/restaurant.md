# Restaurant module

For restaurants, cafés, bars and hotel dining rooms in Ethiopia. `src/Modules/Restaurant`, PostgreSQL schema `restaurant`, runs on
Core alone. It covers what URY does for ERPNext, designed again for Ethiopian practice; URY is AGPL, so none of its code is used.

> **Built so far**: setting a restaurant up (step 122), cashier shifts and orders (123), kitchen tickets and screen (124), bills, payment and packaging (125), shift close and
> posting to Accounting (126), recipes and food cost (127), reports (128), ordering with a QR code (129), and the full-screen till and kitchen display.

## Outlets

`/api/restaurant/outlets` (permissions `restaurant.setup.read|manage`). An outlet is one restaurant, café or bar of the company:

- **Ways of serving**: at the table, takeaway, delivery.
- **Service charge** in percent (0 to 25), and whether **menu prices** include service charge and tax or have them added.
- **Tax** follows the company: 15% VAT when it is VAT-registered, turnover tax on services when it charges that, otherwise none
  (`Restaurant:VatRatePercent`, `Restaurant:TotRatePercent`). The tax is on the price with the service charge (VERIFY, [ethiopia.md](../ethiopia.md)).
- **Start of the business day** (05:00): what a bar sells after midnight belongs to the evening before.
- The registration number of its **sales register machine** (fiscal printer), recorded only. Gebeta does not talk to the machine yet.

**Rooms and tables** (`PUT .../floor`): a floor plan on a grid; table names are unique in the outlet. A table keeps its identity when it is
renamed or moved. **Stations** (`PUT .../stations`): kitchen, bar, coffee (buna), juice, butchery…; each item group goes to one station and
everything else to the default one.

## Menus

`/api/restaurant/menus` (permission `restaurant.menus.create`, `.edit`): sections and dishes (items of the company) with a price, and names in English
and Amharic. An outlet has a usual menu and may use others for a way of serving or a room (VIP prices). For an order at a table the room's
menu comes first, then the one for the way of serving, then the usual one. A menu in use cannot be made inactive.

**Add-ons** belong to a section (extra injera for every wot, a double shot for coffee), each with a price, which may be zero.

**Sold out** (`PUT .../items/{itemId}/sold-out`, its own permission `restaurant.menus.sold-out`): marked during service, and kept until it is
marked available again, also when prices change.

## Fasting days (ጾም)

Dishes without meat, milk, butter or eggs are marked fasting. `FastingCalendar` computes the fasts of the Ethiopian Orthodox Tewahedo Church
(`GET /api/restaurant/fasting-days?from&to`). On a fasting day the menu shows fasting dishes first in each section, or only those, as the outlet
chooses. `GET /api/restaurant/outlets/{id}/menu?service&roomId&date` gives the menu offered on a day, with the net price, service charge, tax
and total the guest pays, and the station that prepares each dish.

## Cashier shifts

`POST /api/restaurant/shifts` and `.../{id}/close` (permission `restaurant.shifts.operate`). A cashier opens a shift with the change in the drawer and
closes it with the cash counted. Each has one open shift at an outlet; several cashiers may work at once. Orders are taken only while a shift is
open, and the last shift cannot close while orders are open; the next cashier opens theirs first to take over. Cashiers see their own shifts;
`restaurant.shifts.manage` sees all and can close one left open.

**Closing**: the cash expected is the change at the start, with the cash taken less what was given back. A cashier sees the shift's figures (per way of
paying, expected cash, difference) only after counting; `restaurant.shifts.manage` sees them while it is open.

## In the books

With Accounting installed, closing a shift publishes `RestaurantShiftClosed`, and Accounting makes **sales invoices already paid at the till**:

- **one for all walk-in guests** of the shift, under the shift's number;
- **one of its own for each bill of a customer or a buyer with a TIN**, under the bill's number; what is on credit stays owed on that invoice and is paid in Accounting like any other;
- a **credit note** for money given back for a bill of an earlier shift. Money given back in the same shift simply makes that shift's sale smaller.

The tax is what the guests were charged, not worked out again, so the VAT and turnover tax reports agree with the receipts. The sale is dated on the business day. A **difference
in the drawer** is posted too: missing cash to an expense, too much to other income.

`PUT .../outlets/{id}/accounts` (`restaurant.setup.edit`) sets the outlet's accounts: sales 4100, service charge 4100, cash 1110, each other way of paying 1120, cash missing 6900, too
much 4200. They are checked against the chart of accounts, and a change applies to shifts closed afterwards. The Shifts screen shows the invoice numbers once Accounting has made them.
Without Accounting the shift keeps its own figures and nothing is posted.

**Credit limit**: a bill on credit is refused when it would take the customer over the limit set in Core, unless the user may exceed it (credit control). Bills of shifts still open count.
A bill on credit in a shift that is still open can only be taken off the customer's account in that shift, or after it is closed.

## Ingredients and food cost

**Recipes** (`/api/restaurant/recipes`, permissions `restaurant.recipes.read|manage`) say what goes into a dish for the number of portions cooked. An ingredient is an item kept in
stock, or one with a recipe of its own (a sauce, berbere); nothing can be made from itself. An ingredient may be marked **only to take away** (the box or cup), which counts whole for part
of a portion. A drink sold as it is bought needs no recipe. An **add-on** may name the item it uses, with a quantity (one injera).

**With Stock installed**, an outlet chooses its **store** (`PUT .../outlets/{id}/store`). Then:

- a **paid bill** publishes `RestaurantIngredientsUsed`, and Stock issues the ingredients, naming the bill, against the ingredients account (5000);
- a **dish cancelled after the kitchen began it** is waste, issued against the waste account (5100). One cancelled before costs nothing;
- **payment never waits for stock.** When the store shows too little, what is there is taken and the rest is a **shortage**, shown on the Food cost screen. It is usually goods received but
  not entered yet: once they are, the next bill with that item takes the missing part too. A **stock count** settles it, as the count already reflects what was used;
- the recipe of the moment of payment counts. Quantities are rounded to three decimals per bill.

A refund gives money back, not food, so nothing returns to the store. An unopened bottle that is put back is received in Stock.

**Food cost** (`.../outlets/{id}/dish-costs` and `/food-cost?from&to`): for each dish what it costs to make now, at the average cost in stock, against its price before service charge and tax; for
a period the ingredients and waste against sales. The cost of a dish is not known while an ingredient is not in stock. An ingredient price corrected later changes the period's figures.

## Ordering with a QR code

A guest scans the code on the table, sees the menu in Amharic or English at the prices they pay, and asks for dishes, the waiter or the bill. No app and no account.

- **Off until switched on** per outlet (`PUT .../outlets/{id}/guest-ordering`). `POST .../outlets/{id}/table-codes` makes the codes; the Table cards screen prints them. `?renew={tableId}` gives
  one table a new code, and its old card stops working.
- **A request is not an order.** Anyone with a photograph of the code can send one, so it appears above the floor plan and reaches the kitchen when a waiter with `restaurant.orders.take` accepts
  it. It then is an ordinary order of that waiter, or a round on the table's open order, with the menu's prices, tax and rules. A refusal gives the guest the reason.
- **Once only.** The phone makes the request's key: sent again after a lost answer, or accepted by two waiters at once, it is ordered once.
- **Limits** per table: 4 requests waiting, 12 in ten minutes, 30 dishes each, 20 of a dish. Requests end after three hours. Orders are taken only while a cashier shift is open.
- Guests pay the waiter or cashier as always; there is no payment on the phone.

**Security.** `/api/restaurant/guest/{code}` is the only business endpoint without sign-in. The code has 128 random bits and gives the menu, sending a request, and the state of requests whose
keys the phone knows: nothing about the bill, other guests or the company. If the system is reached from the internet, let the reverse proxy limit requests per address for this path as well.

**Address.** The cards hold the address Gebeta was opened with when they were printed. Guests' phones must reach it, over the internet or the restaurant's Wi-Fi.

## Reports

`GET /api/restaurant/reports/sales?companyId&from&to&outletId` (permission `restaurant.reports.read`; a Restaurant Manager has it, cashiers and waiters do not) covers one outlet or all of
them, for at most a year, and is the **Restaurant reports** screen:

- **sales** by business day, Ethiopian month, hour (with the Ethiopian clock), waiter, way of serving, outlet and way of paying; average bill, average per guest, time at a table;
- **dishes and add-ons** by what they brought in. A dish has its share of the bill's discount and refunds, so the dishes add up to the sales, but for santims of rounding;
- **to ask about**: dishes cancelled, those **after the bill was given** first; discounts and refunds with reason and person; orders of earlier days not paid; cash missing per cashier;
- **kitchen speed** per station, and **regular guests** by the telephone of their takeaway and delivery orders (0911... and +251911... are the same).

Sales are before service charge and tax unless it says what guests pay. A refund lowers the day its bill was sold on; Accounting books it on the day the money was given back, so the two can
differ for a day, not over time. `&format=csv&part=days|waiters|dishes|cancelled|corrections` gives a file for Excel.

## Orders

`/api/restaurant/orders` and `/outlets/{id}/orders` (permissions `restaurant.orders.read|take|manage|cancel`). An order is at one or more tables, to take
away, or a **delivery**, which needs a phone number and an address (sub-city and a landmark). Its **waiter is an employee**, so waiters who share a
tablet need no sign-in of their own; by default it is the signed-in employee.

- Dishes are **sent in rounds**. The server takes prices, add-ons and sold-out from today's menu, never from the screen. Quantities go to three
  decimals: kitfo or raw meat by the half kilo is 0.5.
- The order keeps the service charge and tax in force when it was opened. Amounts are rounded per line.
- **Sent dishes are not changed, only cancelled**, all or in part, with a reason, by someone with `restaurant.orders.cancel`. They stay on the order, marked.
- Waiters work on **their own orders** (as waiter, or because they took them); `restaurant.orders.manage` works on all, gives an order to another
  waiter and puts two orders together for one bill (dishes, guests and tables move; the other order becomes Merged).
- A table has one open order. **Moving** to a room with other prices does not change dishes already ordered.

**Slow connections**: the screen gives each order and each round a key. When no answer comes, the same dishes are sent again under the same key and
the server does not order them twice.

## The till (`/pos`)

One full-screen page without the ERP menu for waiters and cashiers, on a phone, a tablet or the computer at the counter (`web/src/pages/pos`). Everyone
sees what their permissions allow: a waiter has tables and orders, a cashier also payment, bills and the cash drawer. `/restaurant/orders` leads here.

- **Tables** of all rooms, or one, as they stand in the plan, empty rows and columns closed up, coloured by what they need: free, not sent, seated, bill given, ready. Each shows what is still
  to pay and how long the guests have been there. Food to carry out is listed beside them and marked served with one tap. The filters (mine, ready, bill given, free) count over all rooms. A sound, switched on per device, says that food is ready or a guest asks.
- **Order**: dishes by section in colours, a search in both languages, the leaf for fasting dishes, add-ons and ready-made notes to tap.
- **Dishes not sent yet are kept in the browser tab** for 12 hours, also over a reload, with the key they are sent under. After a lost answer exactly the same is sent again.
  The same holds for a payment on its way.
- **Payment** fills the screen: method, number pad, the sums a guest is likely to hand over, change in large figures, several methods, some of the dishes, or equal shares. The green button says what is missing.
- **Bills** of the day with those that have no fiscal number yet counted and marked; print, fiscal number and refund on each.
- **Cash drawer**: opened and closed by counting the notes (200, 100, 50, 10, 5, 1 birr) and coins.

A takeaway or table that is paid before the food is ready leaves the till; the kitchen display goes on showing it, under "Ready to serve" when it is.

## Kitchen tickets

Each round gives every station one **ticket** with its dishes, add-ons and notes: the kitchen gets the food, the buna station the coffee. A ticket goes
New → Preparing → Ready → Served, may skip steps (a coffee straight to served) and go one step back after a wrong tap. Tickets are part of the
order, so they follow it to another table or into another order.

`GET /outlets/{id}/kitchen?stationId` and `PUT /orders/{id}/tickets/{ticketId}` (permission `restaurant.kitchen.work`, no prices shown). The waiter sees
which tables have something ready and marks it served (`POST .../tickets/{ticketId}/serve`, their own orders).

- A **cancelled dish** stays on the ticket, struck out. A ticket with everything cancelled stays until the station dismisses it, also after the
  order is gone. A dish cancelled after its ticket was begun is kept as prepared (`WasPrepared` on the line) and is waste.
- The **kitchen display** is a dark full-screen page of its own, `/kds` (`web/src/pages/kds`; `/restaurant/kitchen` leads there): tickets with running timers, the oldest first, a tab per station,
  everything still to cook added up per dish, and what is ready to serve. A dish tapped is struck out as done, on that screen only, and leaves the total still to cook. One tap moves a ticket on; the keys 1 to 9 move the first nine. The screen stays awake where the browser allows it (https).
- Tickets turn orange after 15 minutes and red after 30.
- Tickets of a station that was removed show at the default station.
- **Sound** and **automatic printing** are switched on per device. Tickets print 80 mm wide, as long as they need; one with a dish cancelled later prints again. The
  browser shows its print dialog each time unless Chrome is started with `--kiosk-printing`, which prints straight to the default printer. Paper is printed by the
  open kitchen screen, so keep it open on the device with the printer; one printing screen per station.

The screen asks for changes every 4 seconds instead of holding a SignalR connection: it recovers by itself when the network drops, and needs nothing
extra with several servers. It says so when there is no connection.

## Packaging

Each dish on a menu may have a **packaging** price. It is charged per portion on takeaway and delivery (half a kilo still takes one box), never at the table.
It bears VAT but no service charge, follows "prices include charges" like the dish, and shows on its own line. Takeaway and delivery pay the outlet's
service charge like the tables.

## Bills and payment

`POST /bills` takes payment for an order or for some of its dishes; `POST /bills/preview` shows what it would come to. When nothing is left to pay, the order
is **Paid** and its table is free. A guest who pays first still has tickets in the kitchen.

- **Splitting**: by dish and quantity (several bills), or one bill with several payments, also equally by the number of guests.
- **Payment**: cash (with change), card, Telebirr, CBE Birr, bank transfer, or on credit for a customer in Core. Payments must add up to the total.
  Telebirr, CBE Birr and transfers need their **transaction number**, accepted once in the whole company, so that one message does not pay two bills.
  Gebeta does not ask the bank or Telebirr whether the money came: the cashier checks that.
- **Discount**: a percentage or an amount of what the guest pays, with a reason (`restaurant.bills.discount`); 100% is a meal on the house. It lowers the
  net price, packaging, service charge and tax alike.
- **Buyer**: a customer, or a name and TIN typed in (10 digits).
- **Fiscal receipt**: the paper from Gebeta is in Amharic and English and says **not a tax invoice**. The receipt of the sales register machine is the tax
  invoice; its number is typed in with the payment or later on the Bills screen, which marks the bills still without one.
- **Refund** (`restaurant.bills.refund`): all or part, with a reason, from the drawer of whoever gives it. What was on credit comes off the customer's account, not out of the drawer.
- Money goes into the **own open shift** of the cashier, so each drawer has one person answering for it.
- The screen makes the bill's id: sending a payment again after a lost connection returns the same bill.
- A dish cancelled after the guest was given the bill is marked (`AfterBill`), because that is how money goes missing; the reports put it first.

Cashiers may cancel dishes, always with a reason that stays on the order. What is paid cannot be cancelled, only refunded.

Everything that touches an outlet's orders, shifts or floor takes a lock on the outlet first, so two waiters cannot seat guests at one table and a shift
cannot close while an order comes in. The order screen asks for changes every 8 seconds.

Roles: **Restaurant Manager** (everything), **Restaurant Cashier** (own shift, every order, cancelling, payment; no discounts or refunds), **Kitchen Staff** (tickets, sold out), **Waiter** (own orders).

## Limits

- The service charge applies to takeaway and delivery as well as tables.
- If two people edit the same floor plan or menu in pages opened at the same time, the last one to save wins (a removed table is noticed and refused).
- Fasting days cover the Orthodox calendar only; Ramadan hours are not handled.
- A closed shift cannot be opened again. A refund in a later shift corrects the sale; a wrong count is corrected with a journal in Accounting.
- Card and wallet money goes to its account at once; fees and the bank's settlement are booked in Accounting.
- One store per outlet: a bar with a store of its own needs its own outlet, or transfers between the stores in Stock.
- Each bill makes its own stock entry and journal.
- A waiter accepts a guest's request whole or refuses it; dishes can be cancelled on the order afterwards.
