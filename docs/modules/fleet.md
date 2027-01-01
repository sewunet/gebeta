# Fleet module

> **Built so far** (step 139, `src/Modules/Fleet`, schema `fleet`): vehicles and their papers, drivers and their
> licences, fuel fills, services and repairs, trips (movement orders) with approval, what is due for renewal or service,
> and what each vehicle costs. Runs on Core alone. With Accounting installed, fuel and services paid in cash are posted
> through `FleetJournalRequested` (source `Fleet`, once per source), and a cancelled one is reversed through
> `FleetJournalCancelled`. GPS tracking comes from a [Traccar](https://www.traccar.org) server (see "GPS tracking").

## Vehicles

`/api/fleet/vehicles` holds, for each vehicle:

- the plate number, unique within the company. It is kept as written on the plate: upper case, single spaces and no
  spaces around the dash, so `3 - a12345  aa` becomes `3-A12345 AA`;
- make, model, year, kind (car, pickup, station wagon, minibus, bus, truck, tanker, motorcycle, machinery) and fuel
  (diesel, benzine, electric);
- tank capacity, chassis, engine and libre numbers, department and usual driver;
- the asset number in Fixed assets. The vehicle's cost and depreciation stay in Assets; Fleet does not depend on that
  module.

The vehicle keeps the **highest reading** recorded by a fill, a service or a returned trip. A backdated record never
winds it back.

A vehicle is in service, out of service (no trips are approved) or retired (nothing new is recorded on it). A vehicle
cannot be taken out of service while it is out on a trip. Attachments (the libre and insurance scans) are guarded by
`fleet.vehicles.read` and `fleet.vehicles.edit`.

**Papers** (`POST /vehicles/{id}/documents`) each have a kind, a reference, an issuer, an issue date, an expiry date and
a cost. The kinds are:

- the annual technical inspection (*bolo*);
- third-party insurance, compulsory under Proclamation 799/2013;
- comprehensive insurance;
- an operating licence (freight and passenger transport);
- other papers.

A renewal is recorded as a new paper. The latest paper of each kind is the current one, and the one it replaced stays
on the list as renewed. A paper recorded by mistake can be removed.

## Drivers

`/api/fleet/drivers` holds each driver's name, phone, licence number (unique within the company and kept in upper
case), grade and licence expiry. A driver can be linked to an employee, checked through Core's employee directory, with
at most one driver per employee; a hired driver does not need to be an employee.

The grade is free text, such as *Automobile*, *Public 1* or *Dry cargo 2*. The grades of the 2023 licensing directive
are **to be verified** before they become a fixed list.

A driver whose licence has expired, or who no longer drives, cannot be sent on a trip.

## Fuel

`/api/fleet/fuel` records each fill (`FUE-<FY>-#####`): vehicle, driver, date, litres (to three decimals), amount,
odometer reading, full tank or not, station and receipt or coupon number. The price per litre is worked out from the
amount and the litres. Each fill also shows the kilometres since the previous submitted fill and the kilometres per
litre between full tanks.

When a fill is submitted, two checks catch mistakes and misuse of fuel:

- a fill more than 5% over the tank capacity is refused (`fleet.over_tank`);
- readings must rise with the dates. A fill below an earlier reading (`fleet.reading_back`), or above a later one
  (`fleet.reading_ahead`), is refused.

Each fill is either:

- **Paid now** (cash or bank). On submit it posts a debit to the fuel account (**6460 Vehicle Fuel and Lubricants**, new
  in the Ethiopian chart and added to existing charts by `ChartSetup`) and a credit to the account paid from (1110 cash
  on hand by default, or any 11xx bank account). VAT on fuel bought with a VAT receipt is claimed through a purchase
  invoice, not here.
- **On account** (a station account or fuel coupons). Nothing is posted: the supplier's invoice, with its VAT and
  withholding, books the cost, so it is never counted twice. The fill still counts for consumption and cost per
  vehicle.

## Services and repairs

`/api/fleet/services` records each service or repair (`VSR-<FY>-#####`): service, repair, tyres, battery, body work or
other. Each record has a garage, a reading, the work done, parts and labour, and the next service by kilometres or by
date. Payment works as for fuel; the default expense account is 6500 Repairs and Maintenance.

Submitting a service records its reading. If it is the latest service, it also sets when the vehicle is next due.
Cancelling it sets the next service again from the latest service that remains.

## Trips

`/api/fleet/trips` records movement orders (`TRP-<FY>-#####`). A trip is requested with a vehicle, a driver, a
departure date, an expected return, a purpose, a route and passengers or load, and saved as a draft. Approving it
(`fleet.trips.approve`) sends the vehicle out. The approval needs:

- a vehicle that is in service;
- a driver whose licence is valid on the day of departure;
- no other open trip for the vehicle. A filtered unique index in the database enforces this; a second approval gets
  409.

Approval records who approved the trip. On return (`/complete`) the trip takes the readings out and back, and the
vehicle takes the reading back. A trip that is out past its expected return is overdue. A completed trip cannot be
cancelled.

## Document life cycle

Fuel fills, services and trips follow the document life cycle:

- a draft can be edited (it keeps its number) or deleted;
- a submitted record can be cancelled, which reverses its journal;
- a cancelled record can be amended into a new record with a new number that shows what it replaces.

## Due and costs

- `GET /due?companyId&days=30` lists papers and licences that expire within the period or have expired, and services
  due by date or within 1,000 km. Overdue items come first. The alert condition `fleet.renewals-due` (threshold in days,
  1 to 120) sends the same list to the inbox.
- `GET /costs?companyId&from&to` gives, for each vehicle, its fuel (paid now or on account), its services, its distance
  (lowest to highest reading recorded in the period), its kilometres per litre, its cost per kilometre and its number
  of trips.

## GPS tracking

Gebeta gets GPS data from **Traccar**, an open-source GPS server. Gebeta does not talk to the trackers itself:

- Traccar receives positions from the trackers over their own protocols. It supports hundreds of tracker models: the
  common low-cost GT06 and H02 trackers, Teltonika, and the Traccar Client phone app, which turns a driver's phone into
  the tracker.
- Gebeta reads from Traccar's REST API and never writes to it.
- Trackers, geofences, overspeed alerts and history replay are set up in Traccar's own pages.

One Traccar server serves the whole installation.

**Setting up the server.** The deploy has a `gps` profile:

```
docker compose -f deploy/docker-compose.yml --profile gps up -d
```

This starts Traccar with its own `traccar` database on Gebeta's PostgreSQL. It opens the web port (8082) and the
device ports for the Traccar Client app (5055), GT06 (5023), H02 (5013) and Teltonika (5027). Then:

1. In Traccar, register the first user (the administrator).
2. Create an API token (Settings, Preferences, Token).
3. Set `TRACCAR_URL=http://traccar:8082`, `TRACCAR_TOKEN` and `TRACCAR_PUBLIC_URL` in `deploy/.env`.
4. Add the trackers from each vehicle's page in Gebeta (**Add a new tracker**), or in Traccar by their IMEI.

**Gebeta GPS.** The GPS server's own pages show as **Gebeta GPS**, not Traccar. That covers the login page, the menu,
the browser tab, the installed-app icon, and the map, which opens on Addis Ababa. Two things do this:

- `deploy/traccar/override` holds the logos, favicon and app icons. It is mounted as Traccar's override folder, which
  serves its files in place of Traccar's own.
- `gebeta-gps.css` gives every menu Gebeta's look (the Horizon system of `web/src/app.css`). That covers the Settings and
  Reports side menus, the vehicle panel on the map, the bottom menu (Map, Reports, Settings, Account), the bars, buttons,
  fields, cards and the login page.
- `gebeta-gps.js` puts a **Gebeta GPS** brand row at the top of every menu, on a computer and on a phone, with a link back
  to Gebeta (`GebetaUrl`, from `GEBETA_PUBLIC_URL` in Docker; no link when it is empty).
- Each time Gebeta starts, it sets the name, description, colours (Gebeta's blue and slate) and logos in Traccar's server
  settings. It also writes `customHead`, which loads the stylesheet and script on every page. The version tag on those
  files is taken from their content, so browsers fetch them again after they change. Gebeta changes only what differs,
  and sets the opening map only while no administrator has set one.

Gebeta sets a logo, the stylesheet and the script only if the server serves those files, so a Traccar without the
folder keeps its own look rather than broken images. The settings are `Fleet:Traccar:Brand`: `Enabled`, `Title`,
`Description`, `ColorPrimary`, `ColorSecondary`, `Logo`, `LogoInverted`, `Stylesheet`, `Script`, `GebetaUrl`,
`Latitude`, `Longitude` and `Zoom`.

The stylesheet aims at Material UI's class names and at the component names in Traccar's own class names (`-sidebar`,
`-header`, `-desktopDrawer`). A new Traccar release can rename those, so pin `TRACCAR_VERSION`, and check the menus
before moving to a new release. The menu items keep Traccar's own words (Preferences, Geofences, Replay), in the
language each user picks. In Docker, `GPS_BRAND` and
`GPS_BRAND_TITLE` set the first two. Branding needs Gebeta's GPS user to be a Traccar administrator. If it is not, or
the server is not answering, the log says so and Gebeta starts as usual.

Traccar is open source under the Apache License 2.0. The image is used unchanged, and only its settings and override
files are Gebeta's. The rebranded server must not be offered as "Traccar", which is the Traccar project's name.

Outside Docker the settings are `Fleet:Traccar:BaseUrl`, `Token` (or `Email` and `Password`), `WebUrl` and
`TimeoutSeconds`. With no `BaseUrl`, Fleet runs without GPS and the GPS parts of the screens are hidden.

**Fitting a tracker** (`PUT /vehicles/{id}/tracker`, `fleet.vehicles.edit`). The vehicle is linked to a tracker known to
the server. A tracker goes in one vehicle only: a unique index enforces this, and the API answers 409 if the tracker is
taken. The tracker list (`GET /tracking/devices`) shows which trackers are free. A tracker in another company's vehicle
shows as taken, without that company's plate. Retiring a vehicle frees its tracker.

**Adding a new tracker** (`POST /vehicles/{id}/tracker` with `uniqueId`, `phone` and `model`, `fleet.vehicles.edit`).
A tracker that is not yet on the GPS server is added from the vehicle page with **Add a new tracker**, with no need to
open Traccar:

- `uniqueId` is what the tracker reports itself as, usually the 15-digit IMEI on its label. Spaces copied from the
  label are taken out.
- Gebeta adds the device to Traccar, named after the vehicle (plate, make, model) with the icon for its kind, and the
  SIM number and model.
- It then fits the tracker to the vehicle.
- If Traccar already has a tracker with that identifier, it is fitted as it is, not added twice. The API answers 409
  if another vehicle has it.

The installer still sets the tracker to send to the GPS server's address and its protocol's port, usually by SMS or
with the maker's tool. The vehicle shows on the map once the tracker reports.

Gebeta's GPS user (`Fleet:Traccar:Email` or `Token`) needs the right to add devices in Traccar: an administrator, or a
user with a device limit that is not read-only. When Traccar refuses, the message says why: no right to add devices,
or a tracker with that identifier that this user cannot see.

**Live map** (`GET /tracking/positions`, `fleet.tracking.read`). Shows each tracked vehicle of the company, and only that
company:

- its latest position, speed (Traccar's knots shown as km/h) and address;
- ignition, and whether the tracker is reporting;
- the kilometres it counts;
- the trip it is out on, with its driver.

The page refreshes every 30 seconds. Vehicles are coloured as moving, engine on but standing, parked, or not reporting.
Live location shows where drivers are, so it has a permission of its own: Fleet Manager has it and Fleet Clerk does not.

**Kilometres from the tracker** (`POST /vehicles/{id}/gps-reading`). Takes the tracker's count as the vehicle's reading.
That count is the vehicle's own odometer when the tracker reads the CAN bus or OBD; otherwise it is the distance Traccar
adds up. A tracker counts from zero when it is fitted, so set its total distance to the odometer in Traccar (device,
accumulators) once. A count below the recorded reading is refused rather than winding the reading back.

**Trips** (`GET /trips/{id}/gps`). For an approved trip, Traccar's summary gives:

- the distance driven;
- the top and average speed;
- the readings at the start and the end;
- the engine hours;
- the route on a map, thinned out to at most 2,000 points.

The period runs from the start of the departure day to the end of the return day, or until now while the trip is out,
in Addis Ababa time. When the return is recorded, the readings out and back are filled in from the tracker for the
fleet manager to check against the odometer.

If Traccar cannot be reached, or refuses the token, the GPS endpoints answer 503 and the rest of Fleet keeps working.

**Map tiles.** Maps use OpenStreetMap's tiles, which suit light use. A busy installation sets `VITE_MAP_TILE_URL` (and
`VITE_MAP_ATTRIBUTION`) when building the web app, to point at its own tile server or a paid provider.

**To be verified.** Before trackers are bought, check:

- what clearance importing GPS trackers needs in Ethiopia;
- which mobile operator's data SIMs to use (Ethio Telecom or Safaricom Ethiopia).

**Fuel against GPS** (`GET /tracking/fuel-check?companyId&from&to`, needs `fleet.tracking.read` or `fleet.fuel.read`).
For each tracked vehicle over a period of at most 92 days, it compares:

- the kilometres between its first and last submitted fill, by the readings written on the fills;
- the kilometres Traccar counted between the same fills (Addis Ababa time);
- the litres put in after the first fill, as km per litre by readings and by GPS, and litres per 100 km by GPS.

When readings and GPS are more than 10% apart, the vehicle is shown first as **Look into it**. Common causes are:

- a reading written wrong;
- an odometer changed or disconnected;
- fuel that went into another tank.

A vehicle with fewer than two fills, or under 100 km of GPS, is shown but not judged.

The tracker is asked from the first fill to the last at the **times on the pump receipts**, when both fills have one
(the fill's optional *time*). Without them it counts the whole first and last day. That adds whatever was driven that
morning before filling and that evening after, so over a short period with few fills it can flag a vehicle that is in
order. The report marks such rows *whole days*.

**Speeding and alarms** (`GET /tracking/events?companyId&from&to`). Lists what Traccar recorded for the company's
tracked vehicles over at most 92 days, newest first:

- overspeed, with the speed and the limit;
- alarms the tracker raised: SOS, power cut, tampering, accident, hard braking and others;
- geofences entered and left.

Each event carries the driver and the trip the vehicle was on that day.

Overspeed needs a speed limit on the device or its group in Traccar. Geofences are drawn in Traccar's own pages, and
Gebeta reads their names.

**Use outside approved trips** (`GET /tracking/outside-use?companyId&from&to`). Lists drives from Traccar's trips
report that had no approved trip of the vehicle that day and were outside work:

- before the working day starts, after it ends, or running into the next day (*outside hours*);
- on a Sunday, on one of the company's holidays (from the holiday calendar), or on a Saturday where Saturday is not
  worked.

A trip covers its days from its departure to its return, or to today while it is out. Drives shorter than the minimum
are left out, such as moving the vehicle in the compound or to the pump next door. Each drive shows where it started
and ended, and the vehicle's usual driver, who is asked first.

**Working hours** (`GET` and `PUT /settings`). The working hours are set per company: the start and end of the day
(06:00 to 20:00 by default), whether Saturday is worked (yes by default), and the shortest drive shown (2 km). Reading
them needs `fleet.vehicles.read`; changing them needs `fleet.vehicles.edit`.

**Driver scorecard** (`GET /driver-scores?companyId&from&to`, `fleet.reports.read` or `fleet.tracking.read`). For each
driver over at most 92 days it shows:

- trips, and the kilometres of the completed ones, by their readings;
- overspeed and the top speed;
- harsh braking, acceleration and cornering, from trackers that report them;
- other alarms;
- drives outside work in the vehicle they usually drive;
- their accidents and fines.

An event on a trip counts for the trip's driver; one off any trip counts for the vehicle's usual driver. The score is
100 less 10 for each overspeed or harsh driving event per 1,000 km, never below 0. It needs at least 100 km. Without a
GPS server the scorecard shows trips, accidents and fines only.

**Alerts.** Three alert conditions read Traccar for the morning alert run:

- **`fleet.gps-events`**: overspeed and alarms over the last *n* hours (default 24). SOS, accident, tampering, power
  cut and tracker removed are critical.
- **`fleet.tracker-silent`**: active vehicles whose tracker has not reported for *n* hours (default 24). A tracker
  unplugged or covered is also how fuel and trips go unseen. The same silence is told once; it is told again only after
  the tracker has reported and then gone quiet again.

- **`fleet.outside-use`**: drives outside work with no approved trip over the last *n* hours (default 24), one item per
  drive.

If Traccar cannot be reached, each condition gives one critical item that day, saying so.

The alert run is daily. For an alarm the fleet manager must hear of at once, set up Traccar's own notifications as well
(SMS, e-mail or Telegram, under Settings, Notifications).

## Accidents and fines

An **incident** (`/incidents`, numbered `INC-FY-#####`) is one of: an accident, a traffic fine, a theft, damage found on
the vehicle, or other. It records:

- the vehicle and the driver;
- when and where it happened, and what happened;
- the traffic police report number, or for a fine the penalty receipt number;
- the other party and whether anyone was injured;
- the fine, or the repair cost;
- the insurance claim: insurer, claim number, status (none, lodged, approved, rejected, settled), the amount claimed, and
  what the insurer paid;
- what the driver pays back.

Its **cost to the company** is the fine and the repair, less what the insurer and the driver pay.

The rules:

- A fine has its amount. Only a fine has a fine amount, so a fine that came with an accident is its own incident.
- A claim needs its number and insurer.
- A settled claim needs the amount paid, which may be 0.
- The driver pays back at most the fine and repair, and a driver must be named for it.
- An incident is recorded on or after the day it happened.
- An incident is changed while open. It is closed once nothing is pending: a lodged or approved claim is first recorded
  as settled or rejected.
- A closed incident is reopened to change it. An open one can be deleted.

The incident records amounts; it posts nothing. The repair is paid through the garage's invoice, and a fine through a
cash payment. What the driver pays back is deducted through payroll or taken at the cashier. A fine is not deductible
for profit tax, so book it to an account the tax computation adds back.

Insurers ask for the traffic police accident report before they pay a claim, and policies set the days within which
an accident must be notified.

## Fuel quota

A vehicle can have a **monthly fuel quota** in litres, such as a manager's allowance or a pool car's budget. The fuel
quota report (`GET /fuel-quota?companyId&on`, `fleet.fuel.read` or `fleet.reports.read`) shows, for the Ethiopian
month containing `on`, each vehicle's litres and amount drawn against its quota, what is left, and the percentage
used. Vehicles over their quota are shown first. A fill over the quota is still recorded.

## Permissions and roles

The permissions are:

- `fleet.vehicles.read`, `create` and `edit`;
- `fleet.drivers.read`, `create` and `edit`;
- `fleet.fuel.read`, `create`, `submit` and `cancel`;
- `fleet.services.read`, `create`, `submit` and `cancel`;
- `fleet.trips.read`, `create`, `approve`, `edit` and `cancel`;
- `fleet.incidents.read`, `create` and `edit` (creating also deletes an open incident; editing also closes and reopens);
- `fleet.tracking.read` (live map, trip routes, speeding and alarms, use outside trips);
- `fleet.reports.read` (due, costs, driver scorecard, fuel quota).

There are two system roles:

- **Fleet Manager** has every fleet permission.
- **Fleet Clerk** requests trips, records returns, and enters fuel and repairs as drafts for the manager to submit. The
  clerk also records accidents and fines, which the manager follows up and closes.

## Web

The menu has a **Fleet** group: vehicles, live map, speeding and alarms, fuel against GPS, use outside approved trips,
driver scorecard, fuel quota, accidents and fines, trips, fuel, services and repairs, drivers, due for renewal, and vehicle
costs. The vehicle page shows its papers, its tracker and position, its fuel, its services and its trips; the trip page
shows its route.
