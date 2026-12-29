# MedCore HMS

A multi-tenant hospital management platform: patient registration, appointments, electronic
medical records, prescriptions, laboratory, pharmacy and billing, for nine roles across many
hospital branches on one deployment.

Built as the Internmo back end traineeship project **PROJ-MEDC-260705**, following the project
PRD (`docs/prd.md`).

## Stack

| Layer | Technology |
| --- | --- |
| API | .NET 10 / ASP.NET Core Web API, controllers, FluentValidation, Swagger |
| Data | SQL Server 2022 via EF Core 10 (code-first migrations), repository pattern |
| Realtime | SignalR hub for in-app notifications |
| Frontend | Angular 21 (standalone components, typed reactive forms) |
| Infrastructure | Docker Compose (SQL Server + API + Nginx), GitHub Actions CI |

> The PRD's approved stack lists NestJS/Prisma/PostgreSQL. The project owner asked for .NET 10,
> SQL Server, EF Core with the repository pattern, and Angular, so the equivalents above were used
> and the domain design from the PRD was kept. `docs/decisions.md` records each substitution and
> the reasoning.

## Layout

```
src/MedCore.Domain          entities, enums, business rules (no framework dependencies)
src/MedCore.Application     DTOs, repository interfaces, use-case services, permission matrix
src/MedCore.Infrastructure  EF Core context, configurations, repositories, migrations, adapters
src/MedCore.Api             controllers, auth, middleware, SignalR hub, background workers, seed
tests/MedCore.UnitTests     domain rules and service logic
tests/MedCore.IntegrationTests  API level tests over a real HTTP pipeline
web/                        Angular 21 client
docs/                       PRD, architecture, ER diagram, decisions, API notes
```

The dependency rule is one-way: `Api -> Infrastructure -> Application -> Domain`. Controllers never
touch `DbContext`; services depend on repository interfaces and are unit-testable without a database.

## Running it

### Docker (everything)

```bash
cp .env.example .env
docker compose up -d --build
```

The API comes up on <http://localhost:8080> with Swagger at <http://localhost:8080/api/docs>.
On a fresh volume the seeder applies the EF migration and then fills the demo dataset
(`Seed__Enabled=true`). The Angular client is built separately (`cd web && pnpm install && pnpm build`);
the Nginx edge in this stack proxies the API and the notification hub.

### Locally

```bash
dotnet restore
dotnet run --project src/MedCore.Api          # needs SQL Server on localhost,1433
dotnet test                                    # unit + integration tests
```

Connection string and secrets come from `appsettings.json` / environment variables. Nothing
sensitive is committed: `appsettings.json` carries development-only defaults that production
overrides through environment variables.

## Demo accounts

Seeded by `Seed:Enabled=true`. Password for every account: `MedCore@2026`.

| Role | Email |
| --- | --- |
| Super Admin | superadmin@medcore.local |
| Hospital Admin (Sunrise) | admin@sunrise.medcore.local |
| Hospital Admin (Kaveri) | admin@kaveri.medcore.local |
| Doctor | doctor1.sunrise@medcore.local … doctor4.sunrise@medcore.local |
| Receptionist | reception.sunrise@medcore.local |
| Lab Technician | lab.sunrise@medcore.local |
| Pharmacist | pharmacy.sunrise@medcore.local |

The seed creates two hospitals, eight doctors across five departments, thirty patients, two weeks
of appointment history, a laboratory catalogue and pharmacy stock with batches.

## API

Base path `/api`, JSON envelope on every response:

```json
{ "success": true, "data": { }, "message": "OK" }
{ "success": false, "error": { "code": "SLOT_UNAVAILABLE", "message": "That slot was just taken." } }
```

Paged endpoints add `meta: { page, limit, total, totalPages }`. Full surface: Swagger at `/api/docs`.

Authentication is a 15 minute access token plus a 7 day refresh token in an `HttpOnly`,
`SameSite=Strict` cookie. Refresh tokens are stored hashed and rotate on every use; replaying a
rotated token revokes the whole device family.

## Tenancy

Every hospital-scoped table carries `HospitalId`. EF Core global query filters restrict reads to
the caller's tenant, resolved from the JWT by middleware; only the platform super admin bypasses
them. On top of that, each service re-checks ownership for the narrower rules (a doctor may only
open their own appointments, a patient only their own records), and the test suite asserts the
cross-tenant cases.

## Tests

```bash
dotnet test                                  # everything
dotnet test tests/MedCore.UnitTests          # domain and service logic, no database
dotnet test tests/MedCore.IntegrationTests   # HTTP pipeline over SQLite in memory
```

The integration suite runs the real pipeline: real controllers, real services, real EF Core model
and real SQL, against an in-memory SQLite database. The production provider is SQL Server; the
suite exists to prove behaviour, and `docs/decisions.md` explains why SQLite stands in for it in CI.

## Web app build status

The backend is verified in this repository: `dotnet build` and `dotnet test` run clean, 45 unit and
29 integration tests green. The Angular app in `web/` is **not verified to compile in the environment
it was written in**, and this is stated plainly rather than glossed over.

What that means: `web/` was written against Angular 21 and reviewed by hand, but `ng build` could not
be completed here because the package installation in the authoring sandbox is unreliable - the local
pnpm store kept handing back partially written packages (`@angular/compiler-cli` with no
`package.json`, `@angular/common` with no `fesm2022`, a mismatched `entities` build under
`parse5-html-rewriting-stream`), so the compiler never got a clean dependency graph to type-check
against. The last run before the environment was abandoned produced real TypeScript errors in the app,
which were fixed: `auth.interceptor.ts` returned a `Promise` chain from `catchError` where an
`Observable` was required, and `pharmacy.page.ts` used `AuthService` without importing it.

Anyone with a working Node 22 install can settle it in one step:

```bash
cd web
pnpm install
pnpm build          # ng build
```

If that reports errors, they are app-code errors, not environment errors, and should be fixed before
the frontend is claimed as working.

## Documentation

- `docs/prd.md` – the project brief this was built against
- `docs/architecture.md` – components, request flow, tenancy, background jobs
- `docs/er-diagram.md` – entity relationships generated from the model
- `docs/decisions.md` – engineering decisions and stack substitutions
- `docs/api.md` – endpoint reference and error codes
