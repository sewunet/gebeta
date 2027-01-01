---
title: Getting started
---
# Getting started

Build Gebeta, run it with the demonstration company, and sign in.

## What you need

- The **.NET 10 SDK** (`global.json` pins the version).
- **Node.js 20** or later, for the web app and the site.
- **Docker** with Compose, for PostgreSQL, RabbitMQ and Keycloak. Without Docker you can use a PostgreSQL 16 of your own.
- The EF Core tool, for migrations: `dotnet tool install --global dotnet-ef`.

## 1. Configure

```bash
cp deploy/.env.example deploy/.env      # then fill in the passwords
```

`deploy/.env` is never committed. It holds the database password, the Keycloak admin and the development user (`GEBETA_DEV_USER`, `GEBETA_DEV_PASSWORD`).

## 2. Start the infrastructure

```bash
docker compose -f deploy/docker-compose.yml up -d
```

This starts PostgreSQL, RabbitMQ, Keycloak (with the `gebeta` realm imported) and Seq for the logs.

## 3. Run the API

Give the API its connection string once, in user-secrets (kept outside the repository):

```bash
dotnet user-secrets set "ConnectionStrings:Main" "Host=localhost;Port=5434;Database=gebeta;Username=gebeta;Password=<POSTGRES_PASSWORD>" --project src/Gebeta.Api
dotnet run --project src/Gebeta.Api
```

In the Development environment the API applies every module's migrations at start-up. `GET /api/modules` lists the modules loaded. Elsewhere run `dotnet Gebeta.Api.dll --migrate` before starting it.

Usernames in `Security:BootstrapAdmins` get the System Manager role on their first sign-in.

## 4. Load the demonstration company

The demonstration company, *Abay Food Complex PLC*, has a year of invoices, stock, payroll, restaurants and the rest: see [Demo data](../../../docs/demo-data.md).

## 5. Run the web app

```bash
cd web && npm install && npm run dev      # http://localhost:5173
```

It signs in through Keycloak and sends `/api` to the API. `npm run dev` also builds the user manual into `web/public/manual`, which the help button opens.

## 6. The site and the manuals

```bash
node website/build.mjs                    # writes website/dist
python3 -m http.server 5180 --bind 127.0.0.1 -d website/dist
```

The manuals are at `/docs/`. Their sources are `website/manual/user/en`, `website/manual/user/am`, `website/manual/developer` and `docs/`.

## Next

- [Your first feature](first-feature.md)
- [Testing](testing.md)
- [Architecture](../../../docs/architecture.md)
