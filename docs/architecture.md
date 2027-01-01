# Architecture

## 1. Shape: a modular monolith

One ASP.NET Core application (one Docker image), one PostgreSQL database, split into strict
modules that talk to each other only through RabbitMQ events.

```
              React app (web/)
                    │  HTTPS, JSON (OpenAPI)
                    ▼
          ┌──────────────────────────┐
          │       Gebeta.Api         │  auth, routing, OpenAPI
          ├──────────────────────────┤
          │ Platform │ Accounting │ Stock │ Manufacturing │ Hr │ Payroll │ CashMgmt │
          ├──────────────────────────┤
          │ SharedKernel (Money, DocumentBase, events)                       │
          └──────────────────────────┘
                    │
     PostgreSQL (one schema per module)   RabbitMQ or Kafka (events)
                         all running as Docker containers (docs/deployment.md)
```

Planned, not built yet: Redis (cache, locks), Hangfire (background jobs) and SignalR (pushing to the browser); today
background work runs in hosted services and locks are PostgreSQL row locks ([tech-stack.md](tech-stack.md)).

**Every business module runs on its own and adds features when plugged in next to others.**
The full design is in [plugin-architecture.md](plugin-architecture.md) ([ADR 0006](adr/0006-independent-pluggable-modules.md)).
The default deployment is one host with the chosen modules ([ADR 0001](adr/0001-modular-monolith.md));
the same modules can also run as separate services.

## 2. Module rules

1. **Core (Platform) is the only required module.** Any business module can be installed alone
   on top of Core, or with any combination of other modules.
2. **Each module owns its tables**, in its own PostgreSQL schema (`accounting.*`, `stock.*`, ...).
3. A module never reads or writes another module's tables, and never references another module's
   code. It connects only through:
   - **integration events** (outbox/inbox), for "something happened" (for example `SalarySlipSubmitted`);
   - **capabilities** defined in Core, each with a fallback inside the asking module
     (for example `IPaymentDaysProvider`: HR when installed, manual entry otherwise);
   - **extension tables** keyed by another record's id (Payroll's `employee_profile`);
   - **UI slots** in the React shell (Payroll adds a Salary tab to the Employee form).
4. Dependencies:

```
          Core (Platform + shared Contracts)
        ▲     ▲      ▲       ▲       ▲       ▲
       HR  Payroll  Cash  Accounting Stock  Manufacturing     ← no arrows between modules
        └──────── integration events and capabilities ────────┘
```

5. Architecture tests (NetArchTest) fail the build if a module references another module's
   code (only `*.Contracts` packages are allowed).

### Project layout per module (clean architecture, [ADR 0008](adr/0008-clean-architecture.md))

```
Modules/Payroll/
├─ Gebeta.Payroll.Domain/          # entities, value objects, rules, repository interfaces. No EF, no HTTP.
├─ Gebeta.Payroll.Application/     # commands, queries, handlers, unit-of-work interface
├─ Gebeta.Payroll.Presentation/    # HTTP endpoints
├─ Gebeta.Payroll.Infrastructure/  # EF Core, repositories, event handlers, PayrollModule (composition root)
└─ Gebeta.Payroll.Contracts/       # DTOs, integration events, capability interfaces (no dependencies)
```

Dependencies point inwards (Presentation → Application → Domain → SharedKernel) and are checked by
`tests/Gebeta.ArchitectureTests` on every build.

The list of modules lives in one place, `src/Gebeta.Composition` (`ModuleCatalogue.All()`). The API
and the tools under `src/Tools` (the ERPNext migration) load the same modules from it, so a tool
can never run with a different set of rules than the API.

## 3. Documents and their lifecycle

Most business records are **documents** with the same lifecycle that ERPNext users know:

```
 Draft ──submit──► Submitted ──cancel──► Cancelled
   │                                         │
   ├──edit (draft only, keeps its number)    └──amend──► new Draft with the NEXT number,
   └──delete (draft only)                                 "replaces X"; X shows "replaced by Y"
```

The life cycle on every submittable document (in place step by step; see the roadmap):

- **Edit a draft**: `PUT /…/{id}` takes the same body as creating one. The handler builds the
  document again through the same checks as a new one, and `IUnitOfWork.ReplaceDraft` copies its
  values onto the saved draft, keeping its id (attachments, links), number, author and what it
  amends. The change history then shows each field that changed.
- **Delete a draft**: `DELETE /…/{id}` (`IUnitOfWork.DeleteDraft`). A draft posted nothing; its
  number is not given again, so a gap in a series is a deleted draft (its history says so).
- **Cancel** a submitted document where the business allows it; where it does not (a payroll run
  already paid, a batch already sold), the refusal says why.
- **Amend** a cancelled document: the create command takes `amendedFromId`. The corrected one gets
  the next number in its series, never a suffix such as ERPNext's `-1`, because Ethiopian tax
  invoices and vouchers must run in one unbroken series. A cancelled document is amended once;
  `AmendmentOfAsync` finds its replacement, and the DTOs carry `amendedFrom…` and `amendedBy…`.
- Editing, deleting and amending need the document's **create** right: whoever may write it.
- On the web, `app/Lifecycle.tsx` draws the buttons and links, and the form takes `?edit=` and
  `?amend=` besides `?copy=` (`lib/lifecycle.ts`).

`DocumentBase` (SharedKernel) gives every document:

| Field | Meaning |
|---|---|
| `Id` (UUID v7) | Internal key |
| `Name` | Human number from a naming series, e.g. `PCR-2026-00012` |
| `CompanyId` | Every transaction belongs to one company |
| `Status` / `DocStatus` | Draft, Submitted, Cancelled (plus a business status, e.g. Pending, Paid) |
| `PostingDate` | Accounting date, checked against closed periods |
| `AmendedFromId` | The cancelled document this one replaces |
| `Version` | Optimistic concurrency (PostgreSQL `xmin`) |
| `CreatedBy/At`, `ModifiedBy/At` | Audit |

Rules:
- Submitted documents are **immutable**, except for fields marked "allow on submit".
- `Submit` and `Cancel` run inside **one database transaction**, together with every posting to
  the module's **own** ledgers (stock ledger, cashier ledger, leave ledger, GL inside Accounting).
- Effects in **other** modules (for example the GL journal of a salary slip) follow through
  integration events, with a visible status (Pending, Posted, Failed) and retries.
- Cancel never deletes ledger rows; it writes reversal rows ([ADR 0004](adr/0004-append-only-ledgers.md)).

## 4. Request flow

```
HTTP endpoint
  → authorization (role + record permission, see platform.md)
  → command handler (Application)
      → load aggregate (Domain), run rules
      → post to the module's own ledgers (same transaction)
      → save; outbox stores integration events (e.g. JournalRequested)
  → commit
  → outbox dispatcher publishes events to RabbitMQ (docs/messaging.md)
  → other installed modules handle them through their inbox (idempotent)
```

- **Outbox pattern**: events are saved in the same transaction as the data and dispatched after
  commit, so an event is never lost and never sent for a rolled-back change.
- Slow work (stock reposting, payroll runs, revaluation, report exports) runs as **background
  jobs** with per-key locks (for example one reposting job per item + warehouse).

## 5. Multi-company and branches

- Every transaction and ledger row has `CompanyId`. Branches (`branch_office` in the current
  system) and cost centres are dimensions on ledger rows.
- Users get access per company (and optionally per branch) through Platform permissions.
- One database for all companies. Separate databases per customer only if Abay Systems later sells it as SaaS.

## 6. Reporting

- Transactional reads go through EF Core.
- Heavy reports (trial balance, stock balance, payroll register) are EF Core queries today, with EF Core's raw SQL
  where needed. Planned: **Dapper over SQL views** and, where needed, materialized views refreshed by jobs.
- Exports: CSV today, and PDF letters with PDFsharp; other print formats print from the browser. Planned: Excel
  (ClosedXML) and PDF (QuestPDF).

## 7. Cross-cutting

| Concern | Approach |
|---|---|
| Auth | OIDC (Keycloak), JWT access tokens, refresh in the React app |
| Realtime | Planned: SignalR hubs for notifications and job progress (not built; nothing pushes to the browser yet) |
| Files | A second PostgreSQL database ([ADR 0010](adr/0010-files-database.md)) |
| Logging | Built-in `ILogger` to the console today. Planned: Serilog → Seq or Grafana Loki; OpenTelemetry traces |
| Config | appsettings + environment variables; secrets never in git |
| Localisation | English and Amharic UI strings; Ethiopian calendar display option |

## 8. Engineering review (step 34) and known technical debt

A review of steps 25–34 with a senior engineer's eye led to these changes:

| Finding | Fix |
|---|---|
| Stock posting, cancelling and reposting loaded the **whole history** of each item and warehouse to find one state, so every posting got slower as history grew. | Bounded, indexed queries: the last row at or before a point, and the rows after it (`IStockRepository.LastAtOrBeforeAsync`, `RowsAfterAsync`, `TransferInAsync`). Cost now follows what changed, not the item's age. |
| Reposting looked up the entry once per changed transfer row. | The transfer-in row is found directly by entry and line. |
| Each API test class started its own PostgreSQL container and server (~20); the suite took over ten minutes. | One assembly fixture for all API tests (`AssemblyInfo.cs`); tests isolate by company. The whole suite runs in about 2.5 minutes. |
| Sharing the server exposed a **real bug**: a new user's parallel first requests (the web app loads several at once) could insert the user twice and fail. | `IUserRepository.AddOrGetExistingAsync` handles the unique-key race and returns the winner; regression test with eight parallel first requests. |
| Accounting had four copies of "post a journal another module asked for". | One `ModuleJournalPoster` (idempotent by source, chart ensured, codes mapped, numbered and posted); consumers are a few lines each. |
| Selling was generated from Buying, duplicating the order-progress rules. | `OrderProgress` in SharedKernel holds the rules both use. Module plumbing (contracts, schema, endpoints) stays per module on purpose: each module owns its data and API. |
| Screens imported other screens' page files for data hooks. | Data hooks live in `web/src/lib/queries.ts`; only the router imports pages (lazily). |
| No CI. | `.github/workflows/ci.yml`: build with warnings as errors, pending-migration check per module, all tests, web type check, build and unit tests. |

**Debt kept deliberately, and what would trigger paying it:**
- *Reposting runs inline* in the posting transaction. Fine while a backdated entry touches hundreds of rows; move to a background job with a reposting page (as designed in docs/modules/stock.md) when an item's later history reaches tens of thousands of rows or postings start waiting on locks.
- *Account codes are conventions* shared by modules (1300, 2150, 5000, 5100…). Fine for the template chart; build the account-mapping screen (docs/modules/accounting.md) before a customer with its own chart goes live.
- *Order fulfilment is computed on read* by asking Stock and Accounting. Fine for lists of hundreds of orders per period; add a read model fed by events if order lists grow into thousands per page view.
- *The advisory lock key* for stock postings is a 64-bit hash of item and warehouse; a collision only serialises two unrelated postings, it never corrupts data.

### Stock ledger order (step 42)

The stock ledger's `sequence` gives the posting order within a day, and readers take the last row
of an item and warehouse as its stock. The database used to number new rows as it received them,
but EF Core sends the inserts of one save sorted by primary key (a GUID), not in the order the code
added them. `StockDbContext.SaveChangesAsync` now takes the numbers from the column's own sequence,
in one round trip, and gives them to the rows in the order they were added; the column is identity
"by default" so explicit numbers are allowed.

The same pitfall applies anywhere the order of rows written in one save matters. Do not rely on an
identity column for it; give the order explicitly.

Rows written before the fix keep their old numbers. That only affects test data on development
databases.

### Invited users (step 44)

A user can exist in Gebeta before their first sign-in (`User.Invite`, `POST /api/core/users`), with
roles and companies set up ahead; `external_id` stays empty until then. On the first sign-in,
`UserContext` links the invitation only when both username and email match the token. Otherwise the
person gets no access, and the invitation stays for the right person. The realm must keep
self-registration off (`registrationAllowed: false`, `duplicateEmailsAllowed: false`), as the
shipped realm does.

### Test data in the shared database (debt)

The API tests share one database for speed, so companies, abbreviations and TINs must be unique
across all tests. Three collisions so far (a company name, a generated abbreviation, "INV") each
cost a red full run while the tests passed alone. `tests/Gebeta.Api.Tests/TestData.cs` now hands
out unique companies (`admin.NewCompanyAsync("…", Ct)`), abbreviations and TINs in ranges no
hand-written test uses. New tests use it; older tests move over when they are next touched.

### Users and roles screens (step 45)

Users: list, invite, add or take away roles and companies, deactivate or activate (nobody can
deactivate themselves). A user's page also shows **What they can do**: all their roles together.

### A right for each action on each kind of record

A permission is `module.resource.action`: what may be done (`read`, `create`, `edit`, `delete` or `cancel`, and
steps of its own such as `submit`, `approve`, `pay`) to one kind of record. There is no `manage` that means
several of them. Posted documents are cancelled, never deleted, so they have `cancel` where other records have
`delete`. Steps that move a record on without a right of their own (closing a letter of credit, awarding a tender)
belong to `edit`.

- **Declaring.** A module's permission names are constants in its `…Permissions` classes, which the module lists in
  `IErpModule.PermissionNames`. Together they are the catalogue (`IPermissionCatalogue`,
  `GET /api/core/permissions`). A test fails when an address asks for a right that is not in it, when one in it is
  not used, and when one has no name in English or Amharic (`rights` in the web texts).
- **Asking.** `RequirePermission(x)`; `RequirePermission(x, y)` when either is enough (a list both the new and the edit
  form need); `RequirePermissionByAction(x, ("cancel", y))` when the address names the step. In the web,
  `rightsOn(me, "core.items")` gives `create`, `edit`, `delete`, `submit`, `cancel`, `approve`, and each button asks
  for its own.
- **Roles.** Gebeta's own roles change with releases, so they cannot be edited; a company copies one or starts an
  empty one (`POST`, `PUT`, `DELETE /api/core/roles`). The editor is a grid: kinds of record down, View, Create, Edit,
  Delete or cancel and other rights across. "Everything in an area" stores the wildcard (`stock.*`), which also covers
  what later versions add. A role someone holds, or an alert tells, cannot be deleted; a new name reaches the alerts.
  The history says which rights were added and taken away.
- **Not a way to everything.** Only someone with full access (`*`) may give, take away, make or change a role that has it, or
  deactivate someone who holds one. Nobody else may give themselves a role or change a role they hold. Someone who keeps roles
  and users can still give others any other right, so those two stay with trusted people.
- **Roles saved before the split** are converted once by the migration `RightsPerAction`: each old right becomes
  exactly the new ones it covered.

### Employee self-service (step 46)

A user can be linked to the employee they are (`User.EmployeeId`, one user per employee). Core
provides `ICurrentEmployee`, like `ICompanyAccess`. Self-service endpoints (`/api/payroll/my/...`,
`/api/hr/my/...`) never take an employee id from the request: they ask `ICurrentEmployee`, so
nobody can see or act for someone else. Another person's slip, and an unsubmitted one, answer 404.
The **Employee** system role carries the self-service permissions (`payroll.self.read`,
`hr.self.read`, `hr.self.apply`); `payroll.*` and `hr.*` include them.

Payslips print from the browser (Print → Save as PDF); there is no server-side PDF yet. Add one
when payslips must be emailed in bulk.

