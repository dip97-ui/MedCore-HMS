# MedCore HMS

A multi-tenant hospital management platform: patient registration, appointments, electronic
medical records, prescriptions, laboratory, pharmacy and billing, for nine roles across many
hospital branches on one deployment.

Built as the Internmo back end traineeship project **PROJ-MEDC-260705**, following the project
PRD (`docs/prd.md`).

## Live demo

<https://medcore-hms-b32h.onrender.com> - the API and the Angular client in one container on
Render's free tier, with the demo dataset seeded on boot.

Sign in with `admin@sunrise.medcore.local` (hospital admin) or `doctor1.sunrise@medcore.local`
(doctor). Every seeded account uses the password `MedCore@2026`.

Two things are true of this deployment and not of the product:

- **The demo runs on SQLite, not SQL Server.** No free hosting tier gives SQL Server the memory it
  needs (2 GB minimum against a 512 MB free instance), so the hosted build sets
  `Database__Provider=Sqlite` and creates its schema from the model at startup. SQL Server remains
  the production target and the default: the migrations, the `docker compose` stack and the
  connection string all still point at it. The provider is one configuration key.
- **The free instance sleeps.** After fifteen minutes without a request it spins down, and the next
  request takes about fifty seconds to wake it. The seeded database is rebuilt on each cold start,
  so data a visitor enters does not survive.

The super admin account is attached to no hospital, and that is its scope: signing in as
`superadmin@medcore.local` shows the platform view - every hospital rolled up into one set of
figures, with a row per hospital - while a hospital admin sees only their own hospital.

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

## Build and run status

Everything below was verified on a clean checkout on 30 Dec 2026, with the .NET 10.0.405 SDK and
Node 22.24 / pnpm 12.31:

- `dotnet build MedCore.slnx` - 0 errors, 10 warnings (unread constructor parameters and two
  nullable/test warnings; none of them functional).
- `dotnet test` - 45 unit and 29 integration tests, 74 passed, 0 failed.
- `cd web && pnpm install && pnpm build` - the Angular 21 client compiles and bundles clean
  (258 kB initial, lazy chunk per page). `web/pnpm-workspace.yaml` approves the four packages that
  need build scripts under pnpm 12's `allowBuilds` key; without it `pnpm install` stops with
  `ERR_PNPM_IGNORED_BUILDS`.
- The API starts against a real SQL Server 2022, applies the migration, seeds the demo dataset and
  serves it: `GET /health` returns `Healthy`, `POST /api/auth/login` with
  `superadmin@medcore.local` returns an access token, `GET /api/auth/me` returns the profile and
  permission list, and `GET /api/hospitals` returns the seeded hospitals.

The initial migration had to be regenerated: as first committed, its `Invoices` table reached
`Hospitals` by two cascade paths, which SQL Server refuses with error 1785, so the schema could
never be created on a fresh database (SQLite, which the test suite uses, does not enforce it). The
model now sets `DeleteBehavior.Restrict` on every foreign key to `Hospital` - a tenant root is never
deleted by cascade - and `dotnet ef migrations add InitialCreate` was re-run to match.

## Documentation

- `docs/prd.md` – the project brief this was built against
- `docs/architecture.md` – components, request flow, tenancy, background jobs
- `docs/er-diagram.md` – entity relationships generated from the model
- `docs/decisions.md` – engineering decisions and stack substitutions
- `docs/api.md` – endpoint reference and error codes
