---
title: Developer manual
---
# Gebeta developer manual

For those who install, run and extend Gebeta. The user manual explains the screens; this manual explains how they are built.

Gebeta is a **modular monolith**: one ASP.NET Core application (.NET 10) with one PostgreSQL schema per module, a React and TypeScript web app, and RabbitMQ (or Kafka) between modules. Every module runs alone on Core; installing more modules adds what they do together.

## Where to start

| If you want to | Read |
|---|---|
| Build and run Gebeta on your machine | [Getting started](getting-started.md) |
| Add a feature, from the database to the screen | [Your first feature](first-feature.md) |
| Write and run the tests | [Testing](testing.md) |
| Understand the design | [Architecture](../../../docs/architecture.md), then the [decisions](../../../docs/adr/0001-modular-monolith.md) |
| Follow the rules of the code | [Conventions](../../../docs/conventions.md) and [Frontend](../../../docs/frontend.md) |
| Install it for a customer | [Deployment](../../../docs/deployment.md) |
| Move a company from ERPNext | [ERPNext coexistence](../../../docs/erpnext-integration.md) and [Data migration](../../../docs/data-migration.md) |
| Know what a module does | The pages under *Modules* in the menu, for example [Accounting](../../../docs/modules/accounting.md) |

## The pieces

| Part | Where | What it is |
|---|---|---|
| API host | `src/Gebeta.Api` | The one deployable: loads the modules chosen in configuration |
| Building blocks | `src/BuildingBlocks` | Shared kernel (money, dates, documents, results), application interfaces, the module system, messaging, persistence |
| Modules | `src/Modules/<Name>` | Domain, Application, Contracts, Presentation and Infrastructure projects each |
| Web app | `web/` | React 19, TanStack Router and Query, i18next (English and Amharic) |
| Product site and manuals | `website/` | Static pages; this manual is built from `website/manual` and `docs/` |
| Tests | `tests/` | One project per module, the API tests and the architecture tests |
| Deployment | `deploy/` | Docker Compose, Keycloak realm, `.env.example` |

## Rules that apply everywhere

- **Ethiopia first.** Ethiopian VAT, withholding, pension, the Labour Proclamation, the Ethiopian calendar and fiscal year, birr and Amharic are the defaults, not options ([ADR 0009](../../../docs/adr/0009-ethiopia-first.md), [Ethiopian business and law](../../../docs/ethiopia.md)).
- **Exact money.** `decimal` everywhere, never `double` ([ADR 0003](../../../docs/adr/0003-exact-decimal-money.md)).
- **Append-only ledgers.** Nothing posted is changed; a cancellation posts the reversal ([ADR 0004](../../../docs/adr/0004-append-only-ledgers.md)).
- **The document life cycle.** Every submittable document can be edited or deleted as a draft, submitted, cancelled, and amended with a new number.
- **Every text in two languages.** A screen text exists in `web/src/i18n/en.json` and `am.json`, and a test checks that they match.
