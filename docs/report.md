# MedCore HMS - project report

A multi-tenant hospital management system covering the day-to-day of a hospital:
patients, doctors and departments, appointments, medical records, prescriptions,
pharmacy stock, laboratory orders and billing. It is an ASP.NET Core (.NET 10)
API over SQL Server with an Angular 21 front end.

The brief is `docs/prd.md`, the engineering decisions are `docs/decisions.md`, the
schema is `docs/er-diagram.md`, the endpoints are `docs/api.md`, and the tests are
the `tests/` projects.

## What is in the repository

98 C# files, about 15,800 lines, in a four-project solution plus two test
projects and a web client.

| Project | Contents |
| --- | --- |
| `MedCore.Domain` | Entities and the rules that belong to them: appointment status transitions, invoice totals, stock arithmetic, slot generation |
| `MedCore.Application` | Fourteen services, DTOs, repository and unit-of-work contracts, the permission matrix, paging |
| `MedCore.Infrastructure` | EF Core model, tenant query filters, repositories, the SQL Server migration, JWT and password hashing, demo seeder |
| `MedCore.Api` | 13 controllers exposing 75 endpoints, authentication pipeline, permission policies, SignalR hub, rate limiting, exception middleware, two background workers |
| `MedCore.UnitTests` | 45 tests over domain and service rules |
| `MedCore.IntegrationTests` | 29 tests driving the real HTTP pipeline |

Around it: a Docker Compose stack (SQL Server 2022, the API, and an Nginx
reverse proxy with security headers, an edge rate limit and the WebSocket upgrade
the hub needs), a Dockerfile, a GitHub Actions workflow that restores, builds,
tests with coverage collection and builds the image, and a seeder that fills a
hospital with departments, doctors, patients, appointments and invoices so the
application is usable the moment it starts.

## Stack: what the brief asked for and what was built

The brief specified NestJS, Prisma, PostgreSQL and Next.js. The project owner
changed that before any code was written. The substitutions are recorded in
`docs/decisions.md`; they shape everything else, so they are repeated here.

| Brief | Built | Why |
| --- | --- | --- |
| NestJS | ASP.NET Core 10 | Owner's stack choice; strong typing end to end and a mature EF Core story |
| Prisma | EF Core, code-first migrations | The same migration discipline, with the model living where the domain rules are |
| PostgreSQL | SQL Server 2022 | Owner's environment; tenancy expressed as global query filters |
| Next.js | Angular 21, standalone components | Owner's choice; typed reactive forms and route guards fit an admin console |
| Services calling the database directly | Repository pattern | Controllers and services never see `DbContext`; every read and write goes through an interface |

The repository pattern is enforced by the project layout rather than by
convention: `MedCore.Application` does not reference EF Core at all, and the
repositories are the only types in `MedCore.Infrastructure` that touch
`DbContext`. That is also what let the integration suite run the whole service
layer against SQLite without changing a service.

## Architecture

Every request passes through the same pipeline: exception middleware, Swagger,
CORS, rate limiter, authentication, authorization, tenant middleware,
controllers. Controllers are deliberately thin. They take the caller's hospital
from the token, call one service method, and wrap the result in the response
envelope. Business rules live in the entities and the services, so the same rule
holds whether the call arrives over HTTP, from a background worker, or from a
test.

**Tenancy.** `Hospital` is the tenant. Every clinical row carries `HospitalId`,
and every entity implementing the tenant interface gets a global query filter in
`MedCoreDbContext`. The filter's value comes from `TenantMiddleware`, which reads
the `hospital_id` claim; a `SuperAdmin` sets the bypass flag instead. The
consequence worth stating: a service that forgets to filter still cannot return
another hospital's patient, because the query never sees those rows. The
integration suite proves this with a test that signs in at one hospital and asks
for another hospital's data.

**Audit.** `MedCoreDbContext.SaveChanges` builds audit entries from the entities
that changed and writes them in the same transaction. Services do not write audit
rows, so they cannot forget to, and a change and its audit record cannot diverge.

**Realtime.** A SignalR hub at `/hubs/notifications` puts each connection in a
room for its user and, when the token carries one, for its hospital. A booking
taken at reception reaches the doctor's screen without polling.

**Background work.** Two hosted services run. The appointment reminder sends the
24-hour and 1-hour reminders the brief asks for, on a short cadence over a narrow
window, so a restart does not double-send and a missed cycle is picked up on the
next pass. The pharmacy job quarantines expired stock nightly and warns the
pharmacist and the administrator about anything expiring within 30 days. Both go
through the same repositories as the API.

**Money.** Amounts are `decimal` end to end, never `double`. Invoice line items
copy the description and unit price at the moment of billing, so a later
catalogue price change cannot rewrite an issued bill. An issued invoice's items
are immutable; the service refuses to add to it.

## How a patient moves through the system

This is the path the integration tests walk, and the path the client is built
around.

1. **Registration.** A patient account is created through `/api/auth/register`
   and verified by email. Staff at a hospital register the patient record itself
   (`POST /api/hospitals/{id}/patients`), which assigns a medical record number
   and links the user account when there is one.
2. **Booking.** `POST /api/appointments` books a slot. The service generates
   slots from the doctor's availability windows minus appointments already taken,
   and rejects a double booking of the same doctor and time with a 409 rather
   than silently overwriting.
3. **Arrival and consultation.** Status moves through scheduled, checked in,
   completed, with cancelled and no-show as the exits. The transitions are
   validated in the domain, so an appointment cannot go from cancelled to
   completed.
4. **Encounter.** Completing a consultation creates a medical record
   (complaint, symptoms, diagnosis with ICD-10 codes, treatment plan, follow-up
   date) and a vitals row. Records can be amended, and the amendment is audited.
5. **Prescription and dispensing.** A prescription is written against the
   encounter. Dispensing walks the medicine's batches in expiry order, refuses
   when the total on hand is short, and decrements stock as it goes.
6. **Laboratory.** Tests are ordered from the record. The order moves through
   sample collected, resulted, ready, approved. Recording a result and releasing
   it are separate permissions, which is the point of the split.
7. **Billing.** An invoice is created as a draft, line items are added, it is
   issued, and payments are recorded against the balance until it is paid. The
   invoice number is generated by the service, not the client.

## Data model

Thirty tables. The shape is driven by two decisions: a record belongs to a
consultation, not to a patient directly, because a record without an encounter
has no author and no billing anchor; and shared catalogues (lab tests, medicines)
carry a nullable `HospitalId`, where null means available to every hospital.
`docs/er-diagram.md` has the full diagram and the notes on how each relationship
earns its place.

## API conventions

Every response is wrapped: `{ success, data, message, meta }` on the way out, and
`{ success: false, error: { code, message, details } }` on the way back. Status
codes are meaningful: 400 for a rejected business rule, 401 for a bad token, 403
for a missing permission, 404 for a row that does not exist in the caller's
tenant, 409 for a conflict such as a duplicate slot or a short stock position,
422 for field-level validation, 429 for rate limiting.

Paged endpoints take `page` and `pageSize` and return `items`, `page`,
`pageSize`, `total`, `totalPages`. `docs/api.md` lists all 75 endpoints with the
permission each one needs.

## Security

Authentication is JWT bearer with a short-lived access token and a rotating
refresh token. Refresh tokens are stored hashed and keyed by device, so signing
out of one device leaves the others alone and a database leak does not hand out
sessions. Phone verification uses the same pattern: the OTP is stored as a hash
with an expiry and a consumed flag.

Authorization is a permission matrix, not role checks scattered through
controllers. Twenty-one permissions (`patients:write`, `lab:approve`,
`payments:write` and the rest) are mapped to roles in one place, and endpoints
declare the permission they need. Failed logins increment a counter and lock the
account for a period; the password hasher is ASP.NET Core's `PasswordHasher`.

Rate limiting is per client IP: 100 requests per 15 minutes on the auth
endpoints, 1000 per minute globally.

## The client

Nine screens as standalone components with lazy routes: sign in, dashboard,
patients, patient detail, appointments, encounter, invoices, pharmacy, lab. A
shell component holds the navigation, filtered by the permissions in the session.
An HTTP interceptor attaches the bearer token, refreshes once on a 401 and sends
the user back to sign in when the session is genuinely gone. A route guard keeps
signed-out users out.

Every screen loads real data from the API, has a loading state, an error state
and an empty state, and hides the actions the signed-in user has no permission
for. There are no dead buttons: a control that cannot do anything in the current
state is not rendered.

**This part is not verified to compile.** The backend builds and its tests pass;
the client was written and reviewed but `ng build` never completed in the
environment it was written in, because package installation there kept producing
partially written packages. Two real TypeScript errors surfaced before the
environment failed - the interceptor returned a Promise chain where Angular needs
an Observable, and the pharmacy page used `AuthService` without importing it -
and both are fixed, but that is not the same as a green build. `README.md` says
this in the same words, with the exact failure chain and the command that settles
it on a working machine.

## Quality: what the tests are for

The unit suite covers the rules where a mistake would be clinically or
financially visible: appointment status transitions, slot generation from
availability minus bookings, invoice totals and payment application, dispensing
arithmetic against batch expiry, and the permission mapping.

The integration suite drives the real pipeline - real controllers, real services,
real EF Core model, real SQL - against an in-memory SQLite database. It covers
authentication, booking, the clinical flow from appointment to record to
prescription to lab order, billing, role-based access and tenant isolation. The
last recorded run was 45 unit and 29 integration tests, all passing.

Four defects the tests caught are worth naming, because each would have shipped
silently:

1. **JWT claim mapping.** ASP.NET Core's default inbound claim mapping rewrote
   the `role` and `hospital_id` claims. Authentication succeeded while
   authorization and tenancy failed. Fixed with `MapInboundClaims = false`.
2. **Provider-specific translation.** The model stored enums as strings and
   compared `DateTimeOffset`, which EF Core cannot translate on SQLite. Fixed by
   storing enums as integers and converting `DateTimeOffset` to UTC `DateTime`,
   which also removed a class of timezone bugs on SQL Server.
3. **Graph update.** `DbSet.Update` on a graph marked existing children as
   `Modified`, so EF Core issued UPDATEs for rows that did not exist yet. Fixed
   by marking only the aggregate root as modified and adding children through
   their own repository.
4. **Lab approval permission.** The approve endpoint checked the record
   permission instead of the approve permission, which let a technician release
   their own results. The test asserted the 403 and failed, which is how it was
   found.

## Operations

`docker compose up --build` brings up SQL Server, the API and the Nginx edge,
with named volumes for the database and uploads and a health check on `/health`.
The seeder applies the EF migration before it writes anything, so a fresh volume
works without a separate deploy step, and it fills the demo dataset when
`Seed__Enabled=true`. CI runs the same build and test commands on every push to
`main` and on every pull request, collects coverage and builds the image, so a
break shows up on the repository page.

One caveat on that migration step: it was added after this sandbox lost its .NET
SDK, so it is reviewed but not compiled here. It is one guarded call
(`Database.MigrateAsync()` behind a SQL Server check) inside the seeder, and the
first `dotnet build` on a machine with the SDK will confirm it.

## What is not done, stated plainly

- **The Angular client is not verified to compile.** See above. This is the one
  open item that is a defect rather than a gap.
- **Coverage is not measured here.** CI collects it on every run, but no number
  is quoted in this report because none was measured in this environment.
- **Nothing is deployed.** There is no live demo URL; the Compose stack runs the
  whole thing locally.
- **No walkthrough video.** The brief asks for one and it is not in the
  repository.

## Running it

```bash
docker compose up --build          # SQL Server, API and the web container
dotnet test                        # 45 unit and 29 integration tests
```

Demo accounts and the Swagger address are in `README.md`.

## What I would do next

1. Get the Angular build green on a clean machine and fix whatever it reports.
2. Measure coverage and raise it where it is thin, most likely the workers and
   the analytics queries.
3. Add server-side search for patient lookup, and filtering on the endpoints that
   still return a full list.
4. Move notification fan-out to an outbox so a failed push cannot lose an event.
5. Add browser-driven end-to-end tests against the Compose stack, which would
   have caught the interceptor bug that the type checker eventually found.
