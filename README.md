# Gebeta ERP

**Gebeta** (ገበታ, "the table") is a modular ERP and HR system by **Abay Systems**, built with **.NET 10 (C#)** on the backend and **React + TypeScript** on the frontend.

It replaces, step by step, the current ERPNext/HRMS (Frappe) setup and its custom apps
(`customized_forcommon`, `cash_management`, `brand_theme`). Both systems run side by side
until each module is proven, see [Roadmap](docs/roadmap.md).

**Every module runs on its own** (on top of a small Core) and **adds features when plugged in**
next to other modules. For example, Payroll alone takes payment days by hand and exports its
journal; with HR it reads attendance and leave, and with Accounting its journal is posted to the
GL automatically. See [Plugin architecture](docs/plugin-architecture.md).

> Status: **all ten business modules are built** on the Core (Accounting, Stock, Purchasing, Sales,
> Manufacturing, Assets, Restaurant, HR, Payroll and Cash Management). Each one replaces
> its ERPNext part only after its figures are proven to match. Not built yet: a connection to sales register machines and to the
> e-invoicing system. Some tax and labour figures are still to be confirmed, marked **verify** in
> [Ethiopian business and law](docs/ethiopia.md). What comes next: [Roadmap](docs/roadmap.md).

**Built for Ethiopian businesses and law**: Ethiopian calendar and Hamle–Sene fiscal year, birr,
TIN, Ethiopian tax, pension and labour rules as dated configuration, English and Amharic. See
[Ethiopian business and law](docs/ethiopia.md).

## Screenshots

The screens show the made-up demonstration company ([Demo data](docs/demo-data.md)).

| Payroll: salary slips | Accounting: financial reports |
|---|---|
| ![Salary slips of a month](website/src/img/payroll-en.jpg) | ![Profit and loss](website/src/img/books-en.jpg) |
| **Restaurant: the till** | **Restaurant: the kitchen display** |
| ![Tables and orders on the till](website/src/img/till-en.jpg) | ![Tickets on the kitchen display](website/src/img/kitchen-en.jpg) |
| **The same screens in Amharic: salary slips** | **The till in Amharic** |
| ![Salary slips in Amharic](website/src/img/payroll-am.jpg) | ![The till in Amharic](website/src/img/till-am.jpg) |

### Product website

Built with `node website/build.mjs`; see [website](website/README.md). The same build makes the manuals, read on the web
at `/docs/`: the **user manual** in English and Amharic (`website/manual/user`), which the app's help button opens at the
page of the screen you are on, and the **developer manual** (`website/manual/developer` and everything in `docs/`).

| English | Amharic |
|---|---|
| ![Product website in English](docs/images/website-en.jpg) | ![Product website in Amharic](docs/images/website-am.jpg) |

## Documents

| Document | What it covers |
|---|---|
| [Architecture](docs/architecture.md) | Module boundaries, document lifecycle, request flow |
| [Ethiopian business and law](docs/ethiopia.md) | Calendar, fiscal year, tax, pension, labour law, language, data protection |
| [Plugin architecture](docs/plugin-architecture.md) | Every module runs alone; plugging modules together adds features |
| [Messaging](docs/messaging.md) | RabbitMQ topology, message envelope, outbox/inbox, retries, event catalogue |
| [Deployment](docs/deployment.md) | Docker images and containers, set-ups, environments, backups, upgrades |
| [Tech stack](docs/tech-stack.md) | Chosen libraries and tools, and why |
| [Conventions](docs/conventions.md) | Code, naming, money and dates, API and database rules |
| [Institutions](docs/institutions.md) | Several institutions on one installation, each with databases and sign-in of its own |
| [Platform](docs/platform.md) | Users, roles, permissions, companies, naming series, workflow, audit |
| [Frontend](docs/frontend.md) | React app structure, forms, lists, theming |
| [ERPNext coexistence](docs/erpnext-integration.md) | How the new system and ERPNext run together during the move |
| [Data migration](docs/data-migration.md) | Moving data from ERPNext and proving it matches |
| [Demo data](docs/demo-data.md) | Loading a demonstration Ethiopian company (flour and pasta factory) into a database |
| [Roadmap](docs/roadmap.md) | Phases, order of modules, exit criteria |
| [Custom features inventory](docs/custom-features-inventory.md) | Every custom doctype in the current system and where it goes |

### Modules

| Module | Document |
|---|---|
| Accounting | [docs/modules/accounting.md](docs/modules/accounting.md) |
| Stock | [docs/modules/stock.md](docs/modules/stock.md) |
| Purchasing | [docs/modules/buying.md](docs/modules/buying.md) |
| Sales | [docs/modules/selling.md](docs/modules/selling.md) |
| Manufacturing | [docs/modules/manufacturing.md](docs/modules/manufacturing.md) |
| Assets | [docs/modules/assets.md](docs/modules/assets.md) |
| Fleet | [docs/modules/fleet.md](docs/modules/fleet.md) |
| Sugar estate (cane fields, job cards, weighbridge) | [docs/modules/sugar.md](docs/modules/sugar.md) |
| Savings and Loans (SACCO and MFI members) | [docs/modules/savings-and-loans.md](docs/modules/savings-and-loans.md) |
| Restaurant | [docs/modules/restaurant.md](docs/modules/restaurant.md) |
| Documentation Office | [docs/modules/documents.md](docs/modules/documents.md) |
| Scanning from the browser (Gebeta Scan) | [docs/scanner.md](docs/scanner.md) |
| HR | [docs/modules/hr.md](docs/modules/hr.md) |
| Payroll | [docs/modules/payroll.md](docs/modules/payroll.md) |
| Cash Management | [docs/modules/cash-management.md](docs/modules/cash-management.md) |

### Decisions (ADR)

| # | Decision |
|---|---|
| [0001](docs/adr/0001-modular-monolith.md) | Modular monolith, not microservices |
| [0002](docs/adr/0002-dotnet-postgresql.md) | .NET 10 and PostgreSQL |
| [0003](docs/adr/0003-exact-decimal-money.md) | Exact decimals for all money and quantities |
| [0004](docs/adr/0004-append-only-ledgers.md) | Append-only ledgers, reversal on cancel |
| [0005](docs/adr/0005-incremental-replacement.md) | Replace ERPNext module by module |
| [0006](docs/adr/0006-independent-pluggable-modules.md) | Independent, pluggable modules |
| [0007](docs/adr/0007-rabbitmq-and-docker.md) | RabbitMQ for all module events, Docker for every environment |
| [0008](docs/adr/0008-clean-architecture.md) | Clean architecture inside every module |
| [0009](docs/adr/0009-ethiopia-first.md) | Ethiopia first: Ethiopian rules are the defaults |
| [0010](docs/adr/0010-files-database.md) | Attachments in a database of their own |

## Repository layout

```
gebeta/
├─ src/
│  ├─ Gebeta.Api/                # ASP.NET Core host (one deployable)
│  ├─ BuildingBlocks/
│  │  ├─ Gebeta.SharedKernel/    # Money, Quantity, DocumentBase, Result, Ethiopian calendar, TIN
│  │  ├─ Gebeta.Application/     # command / query / handler interfaces
│  │  ├─ Gebeta.Modularity/      # plugin system: modules, capabilities, fallbacks
│  │  ├─ Gebeta.Messaging/       # outbox and inbox over RabbitMQ or Kafka
│  │  └─ Gebeta.Persistence/     # shared PostgreSQL and EF Core code
│  ├─ Gebeta.Composition/        # puts the modules together for the host
│  ├─ Modules/
│  │  ├─ Core/                   # Platform: the only required module (Domain, Application,
│  │  │                          #   Presentation, Infrastructure, Contracts)
│  │  ├─ Accounting/
│  │  ├─ Stock/
│  │  ├─ Buying/
│  │  ├─ Selling/
│  │  ├─ Manufacturing/
│  │  ├─ Assets/
│  │  ├─ Restaurant/
│  │  ├─ Documents/
│  │  ├─ Hr/
│  │  ├─ Payroll/
│  │  └─ Cash/
│  └─ Tools/
│     ├─ Gebeta.Migration/       # ERPNext → Gebeta data migration tool
│     └─ Gebeta.Demo/            # loads the demonstration company
├─ web/                          # React + TypeScript (Vite)
├─ website/                      # product website (static)
├─ tests/
├─ deploy/                       # docker-compose.yml, .env.example, Dockerfiles
└─ docs/
```

Each module has `Domain`, `Application`, `Presentation`, `Infrastructure` and `Contracts`
projects ([ADR 0008](docs/adr/0008-clean-architecture.md)).

## Build and test

Requires the .NET 10 SDK (`global.json` pins the version).

```bash
dotnet build Gebeta.slnx
dotnet test --solution Gebeta.slnx --max-parallel-test-modules 2   # container tests start PostgreSQL/RabbitMQ in Docker
dotnet run --project src/Gebeta.Api      # http://localhost:5080/api/modules
```

The API needs PostgreSQL. Start the infrastructure (`docker compose -f deploy/docker-compose.yml up -d`)
and store the connection string once in .NET user-secrets (kept outside the repository):

```bash
dotnet user-secrets set "ConnectionStrings:Main" "Host=localhost;Port=5434;Database=gebeta;Username=gebeta;Password=<POSTGRES_PASSWORD from deploy/.env>" --project src/Gebeta.Api
```

Every endpoint except `/health/*` and `/openapi` needs a Keycloak access token for realm `gebeta`
with audience `gebeta-api`. Users are created in Gebeta on their first sign-in; usernames listed in
`Security:BootstrapAdmins` (user-secrets) get the System Manager role. For local testing, the
development-only client `gebeta-dev-cli` allows a password sign-in with the user in `deploy/.env`:

```bash
curl -s -X POST http://localhost:8180/realms/gebeta/protocol/openid-connect/token -d grant_type=password -d client_id=gebeta-dev-cli -d username=gebeta.admin -d "password=<GEBETA_DEV_PASSWORD from deploy/.env>"
```

Permissions look like `core.companies.create`; roles hold permissions or wildcards (`core.*`, `*`).
A company makes its own roles under Company → Roles: view, create, edit, and delete or cancel for each kind of record.
System roles (System Manager, Core Administrator, Core Viewer) are created by the migration.
Users see only the companies assigned to them (`PUT /api/core/users/{id}/companies/{companyId}`),
unless a role grants `core.companies.access-all`; other modules filter their records the same way
through `ICompanyAccess`.

In Development the API applies every module's migrations at start-up.

Web app (React, http://localhost:5173, signs in through Keycloak and proxies `/api` to the API on 5090):

```bash
cd web && npm install && npm run dev
```

`npm test` runs the web tests; `npm run build` type-checks and builds `web/dist`.

Run the API in Docker too (port 5090):

```bash
dotnet publish src/Gebeta.Api -c Release -o artifacts/publish
docker build -f deploy/Dockerfile.local -t abay/gebeta-server:dev .
docker compose -f deploy/docker-compose.yml --profile app up -d
``` Elsewhere run
`dotnet Gebeta.Api.dll --migrate` (the migrate container) before starting the API.
New migration for a module: `dotnet ef migrations add <Name> --project src/Modules/Core/Gebeta.Core.Infrastructure --startup-project src/Gebeta.Api --context CoreDbContext --output-dir Persistence/Migrations`.
