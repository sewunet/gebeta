# Institutions

One Gebeta installation can serve several institutions (tenants), such as SACCOs and microfinance
institutions. Each has its **own main database, files database and Keycloak realm**. Without any
configured institution nothing changes: one institution, from `ConnectionStrings:Main`.

## Set-up

```json
{
  "Institutions": {
    "alpha": { "Name": "Alpha SACCO", "Authority": "https://id.example.et/realms/alpha", "Hosts": "alpha.gebeta.et" },
    "beta": { "Name": "Beta MFI", "Authority": "https://id.example.et/realms/beta", "Suspended": false }
  }
}
```

Keep connection strings in secrets or environment variables, never in the repository:

```
ConnectionStrings__alpha=Host=db;Database=alpha;Username=alpha;Password=...
ConnectionStrings__beta=Host=db;Database=beta;Username=beta;Password=...
```

- The key is a letter followed by letters or digits. Do not change it: messages carry it.
- `ConnectionStrings:<key>_files` is optional; the default is the main database's name with `_files`.
- `Issuer` and `MetadataAddress` are optional, for when the API reaches Keycloak by an address other than the public one.
- `Hosts` (optional, comma-separated): web addresses that open this institution's sign-in straight away. Two institutions cannot share one.
- `ClientId` (optional): the web app's client in this realm; the default is the web app's `VITE_OIDC_CLIENT_ID` (`gebeta-web`).
- `Authentication:Audience` and `RequireHttpsMetadata` apply to every realm.
- Give each database a PostgreSQL user of its own that cannot connect to the others.
- `Security:BootstrapAdmins` applies in every institution: control who can create those usernames in each realm.

Create the databases with `dotnet Gebeta.Api.dll --migrate`. It takes the institutions one after the other
and stops at the first failure. Adding or suspending an institution needs a restart of the API.

## Signing in to the web app

Before signing in, the web app asks `GET /api/sign-in` which realm to use, and finds the institution in this order:

1. the code in the address, as in a link given to the staff: `https://erp.example.et/?institution=alpha`;
2. the institution chosen before in this browser (only its code is kept, never a token);
3. the web address, from `Hosts`.

When none fits, it asks for the institution's code. With `SignIn:ListInstitutions` set to `true` it also shows the active institutions' names
to choose from; that is off by default, so one SACCO's staff do not see the others. "Switch institution" in the user menu signs out and asks
again. With one institution `/api/sign-in` answers `{"multiple": false}` and the web app uses `VITE_OIDC_AUTHORITY`, as before.

Each realm needs the web app's client (`gebeta-web`, public, PKCE) with the web app's address among its redirect URIs (`/callback`) and web origins.
`/api/sign-in` is the one API path open before an institution is known. It gives an institution's name and its realm's address, which
Keycloak's own pages show anyway; a suspended or unknown code answers as unknown.

## Guest and letter-check pages

A table's QR code and a letter's QR code open pages for people without an account. With several institutions their address names the
institution before the code, and the API opens that institution's data:

| Page | One institution | Several institutions |
|---|---|---|
| A table's menu | `/t/{code}` | `/t/alpha/{code}` |
| The check of a letter | `/v/{code}` | `/v/alpha/{code}` |

The table cards and letters printed from then on carry it; so does the final PDF of a letter. A card or letter printed before carries
none: it still opens when the address it names is among the institution's `Hosts`, and otherwise answers that it is not found. Print new
cards when switching an installation that has tables or letters out.

Only these endpoints (marked `ForPublicPage()`) take the institution from the address (`?institution=`, sent by the web app), or else from
the web address. All they accept is the code, so naming another institution gives nothing but "not found". A suspended institution's
pages answer the same.

## A demo

`deploy/institutions-demo.sh` sets up a SACCO and an MFI on one installation, each with its databases, realm, user and demo data
([demo-data.md](demo-data.md#the-sacco-and-mfi-demo)).

## Rules

1. **No default.** With institutions configured, `Main` is ignored. Work with no known institution opens no database.
2. **The token decides.** The realm that signed the token gives the institution, never a header, address or form value. The one
   exception is a public page, which has no token: its address names the institution, and it accepts only a code.
3. **One scope, one institution.** `ICurrentInstitution` is set once per request, message or job, and cannot be changed.
4. **Modules never read a connection string.** They call `context.RequireInstitutions()` and take
   `ICurrentInstitution.Required.MainConnection` when the DbContext is made. A test checks this.
5. **Messages name their institution** (header `tenant`). Without a known one they go to the dead letters.
6. **Background work** loops over `IInstitutions.Active`, with `CreateInstitutionScope`; one failing does not stop the others.
7. **The start is refused** when two institutions share a database or a realm, or one has no connection string.

Suspending stops sign-in, the guest and letter-check pages, outbox sending and alerts. Messages already sent are still handled, so the books stay complete.

## Before switching an existing installation

Let the outbox and the queues empty first: messages sent earlier name no institution and would go to the dead letters.

## Not built yet

- An administration screen, per-institution limits, and backup and restore of one institution.
- Branches and their access rules.
