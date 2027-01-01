---
title: Your first feature
---
# Your first feature

A feature in Gebeta goes through the same layers every time. This page follows one record, a submittable document, from the domain to the screen. Read [Architecture](../../../docs/architecture.md) and [Conventions](../../../docs/conventions.md) alongside.

## The layers of a module

Each module under `src/Modules/<Name>` has five projects ([ADR 0008](../../../docs/adr/0008-clean-architecture.md)):

| Project | Holds | May use |
|---|---|---|
| `Domain` | Entities, value objects and the rules | SharedKernel only: no EF, no HTTP |
| `Application` | Commands, queries and their handlers, mapping to DTOs | Domain, Contracts, Application building block |
| `Contracts` | DTOs, permissions and events other modules may see | Nothing of the module |
| `Infrastructure` | EF Core `DbContext`, configurations, migrations, repositories, the module's registration | Everything above |
| `Presentation` | Minimal API endpoints | Application, Contracts |

A module never references another module's projects except its `Contracts`. The architecture tests fail the build if it does. Modules talk through **events** ([Messaging](../../../docs/messaging.md)) and **capabilities** (an interface in Contracts that another module may implement; see [Plugin architecture](../../../docs/plugin-architecture.md)).

## 1. The domain

A document derives from `DocumentBase` (SharedKernel). It has a number, a company, a posting date and a status (draft, submitted, cancelled), and an `AmendedFromId`. Put the rules in the entity:

- creating returns a `Result<T>`: a validation error rather than an exception;
- `Submit()` and `Cancel()` check the status, then do what the document means;
- money is `decimal`, rounded with `Rounding.ToCurrency`; dates are `DateOnly`.

Unit-test the rules in `tests/Gebeta.<Module>.Tests` before going further.

## 2. Persistence

In `Infrastructure/Persistence`:

1. Add a `DbSet` and a configuration: snake_case names come from the convention; use `numeric(21,6)` for money; a row version for concurrency.
2. Add a migration:

```bash
dotnet build src/Gebeta.Api
dotnet ef migrations add AddMyDocument -p src/Modules/<Name>/Gebeta.<Name>.Infrastructure -s src/Gebeta.Api -c <Name>DbContext -o Persistence/Migrations --no-build
```

3. Read the migration. A new column that is not null needs a sensible default for the rows already there.

## 3. Commands, queries and permissions

- Add the permissions to the module's `Contracts` (`<module>.<area>.read|create|submit|cancel`) and register them, so roles can hold them.
- One handler per command or query, in `Application`. A handler loads, calls the domain, saves through the unit of work, and maps to a DTO. Check company access with `ICompanyAccess`.
- A document's number comes from its naming series, for example `ABC-.FY.-.#####`. A deleted draft's number is not given again.
- To post to the books, raise an event such as `JournalRequested`; Accounting posts it if it is installed. Never reference Accounting.

## 4. Endpoints

In `Presentation`, map the routes: `GET` list and one, `POST` create, `PUT` update a draft, `DELETE` a draft, and `POST .../{id}/submit` and `.../cancel`, each requiring its permission. Results become Problem Details (`ResultHttpExtensions`): validation is 400, not found 404, a conflict 409.

## 5. The screen

In `web/src/pages/<module>/`:

1. A **list** (`ListReport` with a `FilterBar`), a **form** and an **object page** (`ObjectPage` with sections and `quickActions`), from `ui/fiori`. See [Frontend](../../../docs/frontend.md).
2. Use `lib/lifecycle` for the draft, submit, cancel and amend actions (`LifecycleActions`, `submitOrKeepDraft`).
3. Add the routes to `app/router.tsx`, the tile to `app/apps.ts` with its permission, and the record page to `app/recordPages.ts` so the search and notifications can open it.
4. Every text goes in `web/src/i18n/en.json` **and** `am.json`. Rights need their names too (`rights.of.<module>.<area>`).

## 6. Tests and documents

- An API test in `tests/Gebeta.Api.Tests` for the whole flow: create, submit, the refusals, cancel and amend. See [Testing](testing.md).
- Describe the feature in `docs/modules/<module>.md`, and update `docs/roadmap.md`.
- If users will see it, describe it in the user manual (`website/manual/user/en` and `am`). The list of screens on each page comes from `apps.ts` by itself.
