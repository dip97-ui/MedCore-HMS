# Architecture

```
[ Angular 21 client ]
        |  HTTPS / REST + SignalR
[ Nginx ]  -> TLS, rate limiting at the edge
        |
[ ASP.NET Core 10 API ]  controllers -> services -> repositories -> EF Core
        |                                   |
        |                                   +-- SQL Server 2022 (tenant-scoped rows)
        +-- SignalR hub (per-user and per-hospital groups)
        +-- background workers (appointment reminders, pharmacy expiry)
        +-- outbound adapters (Resend email, Twilio SMS, local file storage)
```

## Layers

- **Domain** – entities, enums, state machines (`Appointment`, `LabOrder`, `Invoice`, `Medicine`),
  pure rules (`BmiCalculator`, `LabFlagEvaluator`, `SlotGenerator`). No framework references.
- **Application** – repository interfaces, DTOs, use-case services, the permission matrix, paging
  and the abstractions the outside world implements (`IEmailSender`, `IFileStorage`, `IClock`).
- **Infrastructure** – EF Core context and configurations, migrations, repository implementations,
  JWT/password/OTP implementations, PDF writer, cache, storage, email and SMS adapters.
- **Api** – controllers, authorization policies, middleware, the SignalR hub, workers, seed.

## Request flow

1. Nginx terminates the request and applies edge rate limiting.
2. `ApiExceptionMiddleware` wraps the rest of the pipeline; every failure leaves as
   `{ success: false, error: { code, message } }`.
3. Rate limiter (100 requests / 15 min on auth endpoints, 1000 / min globally, per IP).
4. JWT authentication validates the access token; the role and hospital claims become the caller's
   identity.
5. `TenantMiddleware` puts the hospital id on the `DbContext`, which switches the global query
   filters on.
6. Authorization: every endpoint declares a permission (`appointments:write`, `lab:approve`, ...)
   and the policy provider resolves it against the permission matrix.
7. The controller calls a service. Services enforce the business rules and ownership checks, and
   speak only to repositories and abstractions.
8. `EnvelopeResultFilter` wraps the result in the standard envelope.

## Background work

- `AppointmentReminderWorker` – every 5 minutes, looks for appointments starting in 24 hours and in
  1 hour and sends the reminder through in-app, email and (for the 1 hour reminder) SMS.
- `PharmacyExpiryWorker` – every 6 hours, quarantines expired batches and warns the pharmacist and
  hospital admin about stock expiring within 30 days.

Both are plain `BackgroundService` implementations: no broker to operate, and moving to a durable
queue later means changing only these two classes.

## Notifications

One call creates the in-app row, pushes it over SignalR to the user's group, and optionally sends
email and SMS. Delivery failures are logged and swallowed: the clinical transaction that triggered
the notification must not fail because a provider is down.

## Security checklist (from the PRD)

- bcrypt cost 12, never logging passwords, tokens or OTP codes
- JWT access tokens of 15 minutes, refresh tokens rotated on use with reuse detection
- httpOnly + SameSite=Strict refresh cookie, scoped to `/api/auth`
- rate limiting on auth endpoints and globally, plus edge limiting in Nginx
- strict CORS allow-list from configuration, Helmet-equivalent headers at Nginx
- parameterised queries only (EF Core), no raw SQL in application code
- validation on every request DTO (data annotations + FluentValidation)
- audit log row for every create/update/delete of a clinical or financial entity, with user, IP and
  changed field names
- file upload validation on MIME type and extension, size cap from configuration
