# MedCore HMS - API reference

The API is an ASP.NET Core (.NET 10) service. In development it listens on
`http://localhost:5080`, Swagger UI is at `/api/docs` and the OpenAPI document
at `/swagger/v1/swagger.json`. A liveness probe answers on `/health`. The
generated document is the authoritative contract when this page and the code
disagree.

Every endpoint below is implemented in `src/MedCore.Api/Controllers` and
delegates to an application service in `src/MedCore.Application/Services`. No
controller touches `DbContext`; services reach the database through the
repository interfaces in `src/MedCore.Application/Abstractions`.

## Authentication

JWT bearer tokens. `POST /api/auth/login` returns a short-lived access token and
a rotating refresh token; send the access token as
`Authorization: Bearer <token>`.

Claims carried in the access token:

| Claim | Meaning |
| --- | --- |
| `sub` | User id |
| `role` | One of the roles in the permission matrix (SuperAdmin, HospitalAdmin, Doctor, Nurse, Receptionist, Pharmacist, LabTechnician, Patient) |
| `hospital_id` | The hospital the user belongs to; absent for SuperAdmin and for patients who are not scoped to a hospital |

The API sets `MapInboundClaims = false` on the JWT handler, so the claim names
above survive exactly as issued. Tenant scoping is applied per request by
`TenantMiddleware`, which reads `hospital_id` and sets the tenant on the
`DbContext`; global query filters then restrict every query. A `SuperAdmin`
request sets the bypass flag instead.

Refresh tokens are stored hashed, rotate on use, and can be revoked per device
or for all devices (`POST /api/auth/logout?allDevices=true`).

## Response envelope

Successful responses are wrapped:

```json
{ "success": true, "data": { }, "message": "OK", "meta": null }
```

Failures are wrapped by `ApiExceptionMiddleware`:

```json
{ "success": false, "error": { "code": "VALIDATION_FAILED", "message": "…", "details": { "field": ["…"] } } }
```

| Status | When |
| --- | --- |
| 400 | Malformed request or a business rule rejected the input |
| 401 | Missing, expired or invalid access token |
| 403 | Authenticated but the role lacks the permission |
| 404 | Entity not found, or found in another tenant |
| 409 | Conflict: duplicate slot, already-issued invoice, stock shortfall |
| 422 | Validation failure with field-level details |
| 429 | Rate limit exceeded |
| 500 | Unhandled error; the message is generic outside Development |

## Paging

List endpoints that return `PagedResult<T>` take `page` (1-based, default 1) and
`pageSize` (default 20) and respond with:

```json
{ "items": [], "page": 1, "pageSize": 20, "total": 0, "totalPages": 0 }
```

## Endpoints

### Auth - `/api/auth`

| Method | Path | Purpose |
| --- | --- | --- |
| POST | `/register` | Create a patient account and send email verification |
| POST | `/login` | Access + refresh token pair |
| POST | `/refresh` | Rotate a refresh token |
| POST | `/logout` | Revoke the current refresh token, or every token with `?allDevices=true` |
| GET | `/me` | Current user profile with role and hospital |
| POST | `/verify-email` | Consume an email verification token |
| POST | `/resend-verification` | Re-send the verification mail |
| POST | `/forgot-password` | Start a password reset |
| POST | `/reset-password` | Complete a password reset |
| POST | `/change-password` | Change password for the signed-in user |
| POST | `/verify-phone/request` | Send a phone OTP |
| POST | `/verify-phone` | Confirm the phone OTP |

### Hospitals - `/api/hospitals`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/` | Paged hospital list, filterable by name and status |
| POST | `/` | Create a hospital (pending verification) |
| GET | `/{id}` | Hospital detail |
| PATCH | `/{id}` | Update profile fields |
| POST | `/{id}/verify` | Verify a hospital (platform admin) |
| POST | `/{id}/suspend` | Suspend a hospital |
| GET | `/{hospitalId}/departments` | Departments of a hospital |
| POST | `/{hospitalId}/departments` | Create a department |
| PATCH | `/departments/{id}` | Rename or deactivate a department |

### Doctors - `/api`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/hospitals/{hospitalId}/doctors` | Paged doctor list, filter by department and specialisation |
| POST | `/hospitals/{hospitalId}/doctors` | Create a doctor profile |
| GET | `/doctors/{id}` | Doctor detail |
| PATCH | `/doctors/{id}` | Update profile, consultation fee, department |
| GET | `/doctors/{id}/availability` | Weekly availability windows |
| PUT | `/doctors/{id}/availability` | Replace the availability windows |
| GET | `/doctors/{id}/slots?date=` | Free slots for a date, computed from availability minus booked appointments |
| GET | `/doctors/{id}/appointments/today` | Today's queue for the doctor |

### Patients - `/api`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/hospitals/{hospitalId}/patients` | Paged patient list, filter by search term |
| POST | `/hospitals/{hospitalId}/patients` | Register a patient at a hospital |
| GET | `/patients/{id}` | Patient detail with allergies and identifiers |
| PATCH | `/patients/{id}` | Update demographics and contact details |
| POST | `/patients/{id}/allergies` | Record an allergy |
| GET | `/patients/{id}/medical-records` | Records for the patient, newest first |

### Appointments - `/api/appointments`

| Method | Path | Purpose |
| --- | --- | --- |
| POST | `/` | Book an appointment; rejects double-booking of the same doctor and slot |
| GET | `/` | Paged list, filterable by `hospitalId`, `doctorId`, `patientId`, `status`, `from`, `to` |
| GET | `/{id}` | Appointment detail |
| PATCH | `/{id}/status` | Transition status (scheduled, checked-in, completed, cancelled, no-show) |

Status changes are validated against the allowed transitions in
`AppointmentService`; an illegal transition returns 409.

### Medical records - `/api/medical-records`

| Method | Path | Purpose |
| --- | --- | --- |
| POST | `/` | Create a record for an encounter (diagnosis, notes, vitals) |
| GET | `/{id}` | Record detail |
| PATCH | `/{id}` | Amend the record; the amendment is audited |

### Prescriptions - `/api/prescriptions`

| Method | Path | Purpose |
| --- | --- | --- |
| POST | `/` | Write a prescription against an encounter |
| GET | `/{id}` | Prescription detail |
| GET | `/{id}/pdf` | Printable PDF of the prescription |

### Pharmacy - `/api/pharmacy`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/medicines` | Paged catalogue, filter by name |
| POST | `/medicines` | Add a medicine to the catalogue |
| POST | `/medicines/{id}/batches` | Receive stock as a batch with expiry date |
| POST | `/dispense` | Dispense against a prescription; FIFO by expiry, refuses when stock is short |
| GET | `/low-stock` | Medicines at or below their reorder level |
| GET | `/expiring` | Batches expiring within the next 30 days |

### Laboratory - `/api/lab`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/tests` | Lab test catalogue |
| POST | `/orders` | Order tests for a patient |
| GET | `/orders` | Paged order list, filter by status and patient |
| GET | `/orders/{id}` | Order detail with results |
| POST | `/orders/{id}/collect` | Mark the sample collected |
| POST | `/orders/{id}/results` | Record result values |
| POST | `/orders/{id}/ready` | Mark results ready for review |
| POST | `/orders/{id}/approve` | Approve and release results (requires the approve permission, not the record permission) |

The last step is deliberately separate: a technician can record results but
cannot release them.

### Billing - `/api/invoices`

| Method | Path | Purpose |
| --- | --- | --- |
| POST | `/` | Create a draft invoice |
| GET | `/` | Paged invoice list, filter by status and patient |
| GET | `/{id}` | Invoice with line items and payments |
| POST | `/{id}/items` | Add line items to a draft |
| POST | `/{id}/issue` | Issue the invoice; line items become immutable |
| POST | `/{id}/payments` | Record a payment against the balance |

### Staff - `/api/hospitals/{hospitalId}/staff`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/` | Staff list with roles |
| POST | `/` | Invite a staff member with a role |
| DELETE | `/{userId}` | Deactivate a staff member |
| POST | `/{userId}/reactivate` | Reactivate a staff member |

### Analytics - `/api/analytics`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/summary` | Counts and revenue for the dashboard cards |
| GET | `/overview` | Time series for appointments, revenue and occupancy, plus the scope and the per-hospital rows |

Both take an optional `hospitalId`. The scope is the caller's hospital, or the whole
platform for a super administrator, who belongs to no hospital. A super administrator
may narrow the view to one hospital with `hospitalId`; a hospital user may not name
another hospital, and gets `403` if they try. `/overview` answers with a `scope`
object (`kind`: `hospital` or `platform`) and, for a platform view, a `hospitals`
array holding each hospital's own figures - the top-level `summary` is their total.

### Notifications - `/api/notifications`

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/` | Paged notifications for the caller |
| GET | `/unread-count` | Unread badge count |
| POST | `/{id}/read` | Mark one notification read |
| POST | `/read-all` | Mark every notification read |

## Realtime

SignalR hub at `/hubs/notifications`, authenticated with the same bearer token
(`access_token` query parameter for the WebSocket handshake). Each connection
joins `user:{sub}` and, when the token carries one, `hospital:{hospital_id}`, so
a hospital-wide notification reaches the right screens without a broadcast to
everyone.

## Rate limiting

Fixed-window limiters run per client IP. The `auth` policy on `/api/auth/*`
allows 100 requests per 15 minutes, which blunts credential stuffing; every
other endpoint falls under a global limiter of 1000 requests per minute.
Exceeding either returns 429. Both are configured in `Program.cs`.
