# MedCore HMS - data model

Thirty tables, one SQL Server database, EF Core code-first. The migration in
`src/MedCore.Infrastructure/Persistence/Migrations` is the authority; this page
is the readable map of it. Entities live in `src/MedCore.Domain/Entities`, split
by area: `Tenancy.cs`, `Clinical.cs`, `Scheduling.cs`, `Emr.cs`, `Pharmacy.cs`,
`Laboratory.cs`, `Billing.cs`, `Platform.cs`.

## How tenancy is modelled

`Hospital` is the tenant. Every clinical table carries `HospitalId`, and
`MedCoreDbContext` applies a global query filter to every entity that implements
the tenant interface, so a query cannot return another hospital's rows even if a
service forgets to filter. `TenantMiddleware` sets the tenant on the context from
the caller's `hospital_id` claim; a `SuperAdmin` sets the bypass flag instead.
Catalogue rows that are legitimately shared across hospitals - lab tests,
medicines - keep a nullable `HospitalId`, where null means "available to every
hospital".

Money is `decimal(18,2)` and never `double`. Timestamps are stored as UTC
`datetime2` through a value converter, so the same model works on SQL Server and
on the SQLite database the integration tests use.

## Diagram

```mermaid
erDiagram
    ADDRESS |o--o{ HOSPITAL : "AddressId"
    ADDRESS |o--o{ PATIENT : "AddressId"
    APPOINTMENT |o--o{ INVOICE : "AppointmentId"
    APPOINTMENT ||--o{ MEDICALRECORD : "AppointmentId"
    DEPARTMENT |o--o{ APPOINTMENT : "DepartmentId"
    DEPARTMENT |o--o{ DOCTOR : "DepartmentId"
    DEPARTMENT |o--o{ ROOM : "DepartmentId"
    DOCTOR ||--o{ APPOINTMENT : "DoctorId"
    DOCTOR ||--o{ DOCTORAVAILABILITY : "DoctorId"
    DOCTOR ||--o{ LABORDER : "DoctorId"
    DOCTOR ||--o{ MEDICALRECORD : "DoctorId"
    DOCTOR ||--o{ PRESCRIPTION : "DoctorId"
    HOSPITAL |o--o{ AUDITLOG : "HospitalId"
    HOSPITAL |o--o{ LABTEST : "HospitalId"
    HOSPITAL |o--o{ NOTIFICATION : "HospitalId"
    HOSPITAL |o--o{ USER : "HospitalId"
    HOSPITAL ||--o{ APPOINTMENT : "HospitalId"
    HOSPITAL ||--o{ ATTACHMENT : "HospitalId"
    HOSPITAL ||--o{ DEPARTMENT : "HospitalId"
    HOSPITAL ||--o{ DOCTOR : "HospitalId"
    HOSPITAL ||--o{ INVOICE : "HospitalId"
    HOSPITAL ||--o{ LABORDER : "HospitalId"
    HOSPITAL ||--o{ MEDICALRECORD : "HospitalId"
    HOSPITAL ||--o{ MEDICINE : "HospitalId"
    HOSPITAL ||--o{ PATIENT : "HospitalId"
    HOSPITAL ||--o{ PAYMENT : "HospitalId"
    HOSPITAL ||--o{ PRESCRIPTION : "HospitalId"
    HOSPITAL ||--o{ ROOM : "HospitalId"
    INVOICE ||--o{ INVOICEITEM : "InvoiceId"
    INVOICE ||--o{ PAYMENT : "InvoiceId"
    LABORDER ||--o{ LABORDERITEM : "LabOrderId"
    LABORDER ||--o{ LABRESULT : "LabOrderId"
    LABORDERITEM ||--o{ LABRESULT : "LabOrderItemId"
    LABTEST ||--o{ LABORDERITEM : "LabTestId"
    MEDICALRECORD |o--o{ ATTACHMENT : "MedicalRecordId"
    MEDICALRECORD |o--o{ LABORDER : "MedicalRecordId"
    MEDICALRECORD ||--o{ PRESCRIPTION : "MedicalRecordId"
    MEDICALRECORD ||--o{ VITALS : "MedicalRecordId"
    MEDICINE |o--o{ PRESCRIPTIONITEM : "MedicineId"
    MEDICINE ||--o{ MEDICINEBATCH : "MedicineId"
    PATIENT ||--o{ APPOINTMENT : "PatientId"
    PATIENT ||--o{ FAMILYHISTORY : "PatientId"
    PATIENT ||--o{ INVOICE : "PatientId"
    PATIENT ||--o{ LABORDER : "PatientId"
    PATIENT ||--o{ MEDICALRECORD : "PatientId"
    PATIENT ||--o{ PATIENTALLERGY : "PatientId"
    PATIENT ||--o{ PRESCRIPTION : "PatientId"
    PATIENT ||--o{ VACCINATION : "PatientId"
    PRESCRIPTION ||--o{ PRESCRIPTIONITEM : "PrescriptionId"
    USER |o--o{ AUDITLOG : "UserId"
    USER |o--o{ PATIENT : "UserId"
    USER ||--o{ DOCTOR : "UserId"
    USER ||--o{ NOTIFICATION : "UserId"
    USER ||--o{ OTPTOKEN : "UserId"
    USER ||--o{ REFRESHTOKEN : "UserId"

    INVOICE {
        Guid Id PK
        Guid HospitalId FK
        string InvoiceNo
        Guid PatientId FK
        Guid AppointmentId FK
        InvoiceStatus Status
        decimal Subtotal
        decimal Discount
        decimal Tax
        decimal Total
        decimal AmountPaid
        string Currency
        datetime2 IssuedAt
        datetime2 DueAt
        Guid CreatedById FK
        User CreatedBy
        int Version
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    INVOICEITEM {
        Guid Id PK
        Guid InvoiceId FK
        InvoiceItemCategory Category
        string Description
        int Quantity
        decimal UnitPrice
        decimal LineTotal
        string RefId
    }
    PAYMENT {
        Guid Id PK
        Guid HospitalId FK
        Guid InvoiceId FK
        PaymentProvider Provider
        string ProviderRef
        decimal Amount
        PaymentStatus Status
        string IdempotencyKey
        string FailureReason
        datetime2 CreatedAt
        datetime2 PaidAt
    }
    DEPARTMENT {
        Guid Id PK
        Guid HospitalId FK
        string Name
        string Code
        string Description
        bool IsActive
        datetime2 CreatedAt
        datetime2 UpdatedAt
        datetime2 DeletedAt
    }
    ROOM {
        Guid Id PK
        Guid HospitalId FK
        Guid DepartmentId FK
        string RoomNo
        RoomType Type
        int Capacity
        int OccupiedBeds
        decimal DailyRate
        bool IsActive
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    DOCTOR {
        Guid Id PK
        Guid UserId FK
        Guid HospitalId FK
        Guid DepartmentId FK
        string Specialisation
        string LicenseNo
        string Qualification
        int ExperienceYears
        decimal ConsultationFee
        string Bio
        string SignatureUrl
        bool IsAcceptingPatients
        datetime2 CreatedAt
        datetime2 UpdatedAt
        datetime2 DeletedAt
    }
    DOCTORAVAILABILITY {
        Guid Id PK
        Guid DoctorId FK
        int DayOfWeek
        int StartMinute
        int EndMinute
        int SlotMinutes
        DateOnly EffectiveFrom
        DateOnly EffectiveTo
        bool IsActive
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    PATIENT {
        Guid Id PK
        Guid UserId FK
        Guid HospitalId FK
        string Mrn
        string FirstName
        string LastName
        DateOnly DateOfBirth
        Gender Gender
        string BloodGroup
        string Phone
        string Email
        Guid AddressId FK
        string EmergencyName
        string EmergencyPhone
        string InsuranceProvider
        string InsurancePolicyNo
        datetime2 CreatedAt
        datetime2 UpdatedAt
        datetime2 DeletedAt
    }
    PATIENTALLERGY {
        Guid Id PK
        Guid PatientId FK
        string Allergen
        string Reaction
        string Severity
        datetime2 NotedAt
    }
    VACCINATION {
        Guid Id PK
        Guid PatientId FK
        string VaccineName
        string BatchNo
        DateOnly AdministeredOn
        DateOnly NextDueOn
    }
    FAMILYHISTORY {
        Guid Id PK
        Guid PatientId FK
        string Condition
        string Relation
    }
    MEDICALRECORD {
        Guid Id PK
        Guid HospitalId FK
        Guid AppointmentId FK
        Guid PatientId FK
        Guid DoctorId FK
        string ChiefComplaint
        string Symptoms
        string Diagnosis
        string Icd10Codes
        string TreatmentPlan
        string Notes
        DateOnly FollowUpDate
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    VITALS {
        Guid Id PK
        Guid MedicalRecordId FK
        int BpSystolic
        int BpDiastolic
        int Pulse
        decimal TemperatureC
        int Spo2
        decimal HeightCm
        decimal WeightKg
        decimal Bmi
        Guid RecordedById FK
        User RecordedBy
        datetime2 RecordedAt
    }
    ATTACHMENT {
        Guid Id PK
        Guid HospitalId FK
        Guid MedicalRecordId FK
        AttachmentKind Kind
        string FileName
        string MimeType
        long SizeBytes
        string StorageKey
        Guid UploadedById FK
        User UploadedBy
        datetime2 CreatedAt
    }
    LABTEST {
        Guid Id PK
        Guid HospitalId FK
        string Code
        string Name
        string Category
        string Unit
        decimal ReferenceLow
        decimal ReferenceHigh
        decimal Price
        int TurnaroundHours
        bool IsActive
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    LABORDER {
        Guid Id PK
        Guid HospitalId FK
        Guid MedicalRecordId FK
        Guid PatientId FK
        Guid DoctorId FK
        LabOrderStatus Status
        LabOrderPriority Priority
        datetime2 OrderedAt
        datetime2 SampleCollectedAt
        datetime2 ResultReadyAt
        datetime2 ApprovedAt
        Guid ApprovedById FK
        User ApprovedBy
        string Notes
    }
    LABORDERITEM {
        Guid Id PK
        Guid LabOrderId FK
        Guid LabTestId FK
        LabOrderStatus Status
        LabResult Result
    }
    LABRESULT {
        Guid Id PK
        Guid LabOrderId FK
        Guid LabOrderItemId FK
        string Value
        string Unit
        decimal ReferenceLow
        decimal ReferenceHigh
        LabResultFlag Flag
        string Notes
        string FileKey
        Guid EnteredById FK
        User EnteredBy
        datetime2 EnteredAt
        Guid ApprovedById FK
        User ApprovedBy
        datetime2 ApprovedAt
    }
    PRESCRIPTION {
        Guid Id PK
        Guid HospitalId FK
        Guid MedicalRecordId FK
        Guid PatientId FK
        Guid DoctorId FK
        PrescriptionStatus Status
        datetime2 IssuedAt
        string PdfKey
        string Instructions
    }
    PRESCRIPTIONITEM {
        Guid Id PK
        Guid PrescriptionId FK
        Guid MedicineId FK
        string MedicineName
        MedicineForm Form
        string Dosage
        DoseFrequency Frequency
        int DurationDays
        int Quantity
        string Instructions
        int DispensedQuantity
    }
    MEDICINE {
        Guid Id PK
        Guid HospitalId FK
        string Name
        string GenericName
        MedicineForm Form
        string Strength
        string Unit
        int ReorderLevel
        decimal UnitPrice
        bool IsActive
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    MEDICINEBATCH {
        Guid Id PK
        Guid MedicineId FK
        string BatchNo
        DateOnly ManufacturedOn
        DateOnly ExpiryDate
        int Quantity
        decimal UnitCost
        decimal Mrp
        datetime2 ReceivedAt
        bool Quarantined
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    NOTIFICATION {
        Guid Id PK
        Guid HospitalId FK
        Guid UserId FK
        NotificationType Type
        NotificationChannel Channel
        string Title
        string Body
        string EntityType
        string EntityId
        datetime2 ReadAt
        datetime2 SentAt
        datetime2 CreatedAt
    }
    AUDITLOG {
        Guid Id PK
        Guid HospitalId FK
        Guid UserId FK
        string Action
        string EntityType
        string EntityId
        string Ip
        string UserAgent
        string Metadata
        datetime2 CreatedAt
    }
    OTPTOKEN {
        Guid Id PK
        Guid UserId FK
        OtpPurpose Purpose
        string CodeHash
        datetime2 ExpiresAt
        datetime2 ConsumedAt
        int Attempts
        datetime2 CreatedAt
    }
    REFRESHTOKEN {
        Guid Id PK
        Guid UserId FK
        string TokenHash
        string DeviceId
        string UserAgent
        string Ip
        datetime2 ExpiresAt
        datetime2 CreatedAt
        datetime2 RevokedAt
        string ReplacedByHash
    }
    APPOINTMENT {
        Guid Id PK
        Guid HospitalId FK
        Guid PatientId FK
        Guid DoctorId FK
        Guid DepartmentId FK
        datetime2 ScheduledStart
        datetime2 ScheduledEnd
        AppointmentStatus Status
        AppointmentType Type
        string Reason
        string SlotKey
        Guid CreatedById FK
        User CreatedBy
        datetime2 ConfirmedAt
        datetime2 StartedAt
        datetime2 CompletedAt
        datetime2 CancelledAt
        string CancellationReason
        int Version
        datetime2 CreatedAt
        datetime2 UpdatedAt
        datetime2 DeletedAt
    }
    ADDRESS {
        Guid Id PK
        string Line1
        string Line2
        string City
        string State
        string PostalCode
        string Country
        datetime2 CreatedAt
        datetime2 UpdatedAt
    }
    HOSPITAL {
        Guid Id PK
        string Name
        string Slug
        string RegistrationNo
        string Email
        string Phone
        HospitalStatus Status
        datetime2 VerifiedAt
        string Timezone
        Guid AddressId FK
        datetime2 CreatedAt
        datetime2 UpdatedAt
        datetime2 DeletedAt
    }
    USER {
        Guid Id PK
        string Email
        string Phone
        string PasswordHash
        string FirstName
        string LastName
        Role Role
        Guid HospitalId FK
        datetime2 EmailVerifiedAt
        datetime2 PhoneVerifiedAt
        bool IsActive
        datetime2 LastLoginAt
        int FailedLoginCount
        datetime2 LockedUntil
        datetime2 CreatedAt
        datetime2 UpdatedAt
        datetime2 DeletedAt
    }
```

## Design notes worth knowing

`MedicalRecord` hangs off an `Appointment`, not off the patient directly, because
a record without a consultation would have no author and no billing anchor. The
patient link is denormalised onto it so a patient's history is one index scan.

`LabOrderItem` exists so a single order can carry several tests at once and each
result points at the item it belongs to, which keeps a re-run of one test from
touching the others.

`InvoiceItem` copies the description and unit price at the moment of billing
instead of pointing at the source row. A later price change in the catalogue must
not rewrite an issued bill.

`RefreshToken` stores only a hash of the token, keyed by device, so logout can
revoke one device and a database leak does not hand out sessions. `OtpToken` is
the same idea for phone verification.

Most rows carry `CreatedAt` and `UpdatedAt`. The append-only ones record when the
thing happened instead: `Payment.CreatedAt`/`PaidAt`, `LabResult.EnteredAt`,
`AuditLog.CreatedAt`. Audit rows are not written by the services; `MedCoreDbContext`
builds them in `SaveChanges` from the entities that changed, so an audited write
and its audit row commit in the same transaction and a service cannot forget one.
