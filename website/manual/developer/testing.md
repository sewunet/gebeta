---
title: Testing
---
# Testing

Every change keeps the tests green, and every bug fix comes with a test that fails without the fix.

## The test projects

| Project | What it tests | Needs |
|---|---|---|
| `tests/Gebeta.<Module>.Tests` | The domain rules of one module: calculations, validations, state changes | Nothing |
| `tests/Gebeta.SharedKernel.Tests` | Money, rounding, the Ethiopian calendar, TIN | Nothing |
| `tests/Gebeta.ArchitectureTests` | That modules reference only each other's `Contracts`, and the layers inside a module | Nothing |
| `tests/Gebeta.Api.Tests` | The API end to end: a real host, a real database, signed-in users with roles | PostgreSQL |
| `web/src/**/*.test.ts(x)` | Screens and helpers, and that every text exists in English and Amharic | Node |

## Running them

```bash
dotnet test --solution Gebeta.slnx --max-parallel-test-modules 2
dotnet test tests/Gebeta.Payroll.Tests                    # one project
cd web && npm test                                        # the web tests
```

The API tests start PostgreSQL and RabbitMQ in Docker. Without Docker, point them at a PostgreSQL of your own with an empty database:

```bash
createdb -h localhost -p 55432 -U gebeta gebeta_test
GEBETA_TEST_DB="Host=localhost;Port=55432;Database=gebeta_test;Username=gebeta" dotnet test tests/Gebeta.Api.Tests
```

Use a fresh database for each full run: the tests create companies with fixed names, and a second run against the same database meets the first run's records.

Run one class with `-- --filter-class "*SugarEstateApiTests"`.

## Writing a test

- **Domain tests** build the entity, call the rule and assert the `Result`: the value, or the error and its message.
- **API tests** create their own company, set up what they need through the API, and check both what works and what is refused (a draft submitted twice, a user without the right, a document of another company).
- Fix the date with `TimeProvider` rather than reading the clock.
- Money in assertions is exact: `Assert.Equal(1_500.00m, line.Amount)`.

## Before a pull request

- `dotnet build` with no warnings (warnings are errors).
- All tests green, including the architecture tests.
- `cd web && npx tsc --noEmit -p . && npm test && npm run build`.
- New texts in both languages; new rights with their names.
