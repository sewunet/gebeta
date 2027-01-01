# Tech stack

**Status** says what the code uses today (checked 2027-01-01 against the project files, packages and
`deploy/`). **In use**: built and running. **Planned**: chosen but not built yet; the cell says what does the job
meanwhile.

## Backend

| Need | Choice | Status | Notes |
|---|---|---|---|
| Runtime | **.NET 10 (LTS)**, C# | In use | Supported until late 2028. Upgrade to the next LTS when it ships. |
| Web API | ASP.NET Core (Minimal APIs grouped per module) | In use | OpenAPI document generated at build (`Microsoft.AspNetCore.OpenApi`) |
| ORM | **EF Core** (Npgsql provider) | In use | Writes and normal reads; snake_case names through `EFCore.NamingConventions` |
| Raw SQL / reports | **Dapper** | Planned | Today reports are EF Core queries, with EF Core's raw SQL (`FromSqlInterpolated`, `SqlQuery`) where needed |
| Database | **PostgreSQL 18** | In use | `numeric` for money, schemas per module, row-level locking (`postgres:18.3`) |
| Migrations | EF Core migrations, one history table per module | In use | Run by the server image with `--migrate` (the `migrate` container) |
| Validation | FluentValidation | Planned | Today checks live in the domain and use cases and return `Result` (`Gebeta.SharedKernel`) |
| Command handling | Plain handler interfaces in SharedKernel | In use | `ICommandHandler`, `IQueryHandler`; avoids a licensed mediator library |
| Event bus | **RabbitMQ 4** (quorum queues) | In use | All events between modules, see [messaging.md](messaging.md). **Kafka** can replace it per installation (`Messaging:Transport`) |
| Messaging library | **RabbitMQ.Client** 7 + Gebeta's outbox/inbox (`Gebeta.Messaging`) | In use | Per-module outbox and inbox in PostgreSQL, publisher confirms, retries, dead letters; `Confluent.Kafka` for the Kafka transport |
| Background jobs | **Hangfire** (PostgreSQL storage) | Planned | Today hosted services run the outbox dispatcher, alerts and microfinance reminders |
| Cache / locks | Redis (StackExchange.Redis) | Planned | The Redis container runs in `deploy/`, but no code uses it; locks are PostgreSQL row locks (`SELECT … FOR UPDATE`) |
| Auth | **Keycloak 26** (OIDC) with the Gebeta login theme | In use | JWT bearer tokens from Keycloak (`26.5.6`). SSO, MFA, LDAP/AD if needed. OpenIddict is the self-hosted alternative (not used). |
| Realtime | SignalR | Planned | Not used yet; nothing pushes to the browser |
| Formula engine (payroll) | Gebeta's own parser (`Gebeta.Payroll.Domain.Formulas`) | In use | ERPNext/Python formula syntax, exact decimals, whitelisted names and functions; no `eval`, no reflection |
| PDF | QuestPDF | Planned | Today letters are made with **PDFsharp** (`Gebeta.Documents`); payslips, invoices and other print formats print from the browser (`web/src/app/print.tsx`) |
| Excel | ClosedXML | Planned | Today import and export are CSV (`Gebeta.Modularity/CsvFile.cs`, `web/src/lib/csv.ts`) |
| Logging / tracing | Serilog, OpenTelemetry | Planned | Today the built-in `ILogger` logs to the console; `deploy/` already names Seq as a Serilog sink for when Serilog is added; no tracing |
| Tests | xUnit, FluentAssertions, **Testcontainers** (real PostgreSQL), NetArchTest | In use, in part | xUnit v3 and Testcontainers (PostgreSQL, RabbitMQ, Kafka) in use; architecture rules are plain xUnit tests (`Gebeta.ArchitectureTests`) instead of NetArchTest; FluentAssertions not used. Without Docker, the API tests run on any empty PostgreSQL database named by `GEBETA_TEST_DB` (a connection string; recreate it before each run) |

Also in use: **QRCoder** (QR codes), **NAPS2** (`src/Tools/Gebeta.Scanner`, document scanning) and
**MySqlConnector** (`src/Tools/Gebeta.Migration`, reading an ERPNext database during cut-over).

## Frontend

| Need | Choice | Status | Notes |
|---|---|---|---|
| Language | **TypeScript** (strict) | In use | |
| Build | Vite | In use | |
| UI | React 19 | In use | |
| Server state | TanStack Query | In use | Shared hooks in `web/src/lib/queries.ts` |
| Routing | TanStack Router (typed routes) | In use | Lazy routes (`web/src/app/router.tsx`) |
| Forms | React Hook Form + Zod | Planned | Today plain forms: rules on the fields, reported by `FormCheck` (see [frontend.md](frontend.md#rules)) |
| Tables | TanStack Table (virtualised lists) | Planned | Today Gebeta's own tables: search, paging and sorting in `ListReport` (`useTableTools`, `web/src/ui/fiori.tsx`) and `ui/Paged.tsx` |
| Components | shadcn/ui on Radix + Tailwind CSS | Planned | Today Gebeta's own building blocks (`web/src/ui/fiori.tsx`) and plain CSS with tokens (`web/src/app.css`); icons from `lucide-react` |
| API client | Generated from the backend OpenAPI document (orval) | Planned | Today hand-typed DTOs in `web/src/lib/types.ts` |
| Charts | Apache ECharts | Planned | No charts library yet |
| i18n | i18next (English, Amharic) | In use | `web/src/i18n/en.json`, `am.json` |
| Tests | Vitest, Testing Library, Playwright for end-to-end | In use, in part | Vitest in use; Testing Library and Playwright not set up |

Also in use: **oidc-client-ts** (sign-in), **Leaflet** (fleet map), **pdf.js** (`pdfjs-dist`, the PDF viewer) and
**qrcode-generator**.

## Infrastructure

| Need | Choice | Status | Notes |
|---|---|---|---|
| Containers | **Docker** for every environment; `deploy/docker-compose.yml` (see [deployment.md](deployment.md)) | In use | |
| Local dev | Docker Compose: PostgreSQL, RabbitMQ, Redis, Keycloak, Seq; app runs from the IDE | In use | The compose file also has Kafka and Traccar |
| CI | GitHub Actions (build, test, architecture tests, migration check) | In use | `.github/workflows/ci.yml`: build, pending model changes, `dotnet test` (architecture tests included), web type check, build and unit tests |
| Deploy | Images `abay/gebeta-server`, `abay/gebeta-web`, `abay/gebeta-migrate`; Docker Compose for single servers, Kubernetes for large set-ups | In use, in part | `abay/gebeta-server` and `abay/gebeta-web` in use; migrations run from the server image (`--migrate`), so there is no separate migrate image; Docker Compose in use, no Kubernetes manifests yet |
| Backups | PostgreSQL WAL archiving + nightly base backups (pgBackRest) | Planned | Described in [deployment.md](deployment.md#data-and-backups); not set up in `deploy/` yet |

## What we deliberately do not use

- **Microservices**, see [ADR 0001](adr/0001-modular-monolith.md).
- **`double`/`float` for money or quantity**, see [ADR 0003](adr/0003-exact-decimal-money.md).
- **Generic "DocType engine" built from metadata at runtime** (like Frappe). Modules are written as
  typed C# code. Custom fields for customers are supported through a JSONB `custom` column per
  document (see [Platform](platform.md#custom-fields)), not by changing tables at runtime.
