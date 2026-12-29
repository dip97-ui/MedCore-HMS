# Engineering decisions

## Stack substitutions

The PRD's approved stack is NestJS + Prisma + PostgreSQL + Next.js. The project owner asked for
.NET 10, SQL Server, EF Core with the repository pattern, and Angular 21, applied to both of his
Internmo projects. The domain design, the module boundaries, the API contract, the roles and the
security checklist all follow the PRD; only the runtime stack changed.

| PRD | Used | Why |
| --- | --- | --- |
| NestJS | ASP.NET Core 10 Web API | Owner's stack. Same layered shape: controllers -> services -> repositories. |
| Prisma | EF Core 10, code-first migrations | Owner asked for SQL Server; EF Core is its first-class ORM. |
| PostgreSQL 16 | SQL Server 2022 | Owner's instruction. |
| Socket.IO | SignalR | The .NET equivalent; same hub/room model. |
| BullMQ | Hosted background services | Reminder and expiry jobs need no external broker at this scale; adding Redis-backed queues later only touches the two worker classes. |
| Redis for refresh tokens | SQL Server `RefreshTokens` table | Tokens are hashed and rotated with family revocation either way, and a relational row survives a cache flush. Redis stays available for the distributed cache when `Redis:Configuration` is set. |
| Puppeteer for PDFs | PDF written directly with base-14 fonts | No headless Chrome in the container, no native dependency, deterministic output, and the layout is fully ours. |
| Next.js frontend | Angular 21 | Owner's instruction. |

## Repository pattern

`IRepository<TEntity>` exposes reads as `IQueryable` plus explicit write methods; each aggregate has
its own interface with the queries that aggregate actually needs. Services depend on those
interfaces, never on `DbContext`. Transactions are expressed through `IUnitOfWork`, so no EF type
leaks upward. Controllers depend only on services.

## Multi-tenancy

Shared database, shared schema, row-level isolation: `HospitalId` on every tenant table, enforced by
an EF Core global query filter built at model time from the context's `TenantId`, which the tenant
middleware sets from the JWT. The filter is inert before a tenant is resolved (sign-in, platform
admin), and authorization covers those paths. Services add the narrower ownership checks on top
(doctor -> own appointments, patient -> own records).

## Double booking

`Appointments.SlotKey` is `doctorId:startUtc` while the slot is held, and `NULL` once cancelled. A
filtered unique index (`WHERE SlotKey IS NOT NULL`) makes the database the arbiter: two concurrent
inserts for one slot produce exactly one row, and the API answers `SLOT_UNAVAILABLE` to the loser.
Booking also runs in a `Serializable` transaction and checks patient overlap, so a patient cannot
hold two appointments at the same time across doctors.

## Money

Stored as `decimal(18,2)`, never floating point. Invoice totals are recomputed from line items on
every mutation, so the header can never disagree with the body.

## Soft deletes

Patients, doctors, appointments, hospitals and departments carry `DeletedAt`; nothing that carries
clinical meaning is physically deleted. Medical records have no delete path at all.

## Tests run on SQLite

SQL Server cannot run inside the CI container used for this build, so the integration suite swaps
the provider for SQLite in memory and runs the real pipeline: real controllers, real services, real
EF model, real SQL. The schema is kept portable (no `rowversion`, filtered indexes expressed in a
form both providers accept) so the same code paths are exercised. Production and the Docker demo use
SQL Server with the generated migration.
