using MedCore.Domain;

namespace MedCore.IntegrationTests;

public record DoctorResponse(
    Guid Id, Guid UserId, string FullName, string Email, string? Phone, string? Department, Guid? DepartmentId,
    string Specialisation, string LicenseNo, string Qualification, int ExperienceYears, decimal ConsultationFee,
    bool IsAcceptingPatients);

public record PatientResponse(
    Guid Id, string Mrn, string FullName, DateOnly DateOfBirth, int Age, Gender Gender,
    string? BloodGroup, string? Phone, string? Email, bool HasPortalAccount);

public record AppointmentResponse(
    Guid Id, Guid PatientId, string PatientName, string PatientMrn, Guid DoctorId, string DoctorName,
    string? Department, DateTimeOffset Start, DateTimeOffset End, AppointmentStatus Status,
    AppointmentType Type, string? Reason, bool HasMedicalRecord);

public record MedicalRecordResponse(
    Guid Id, Guid AppointmentId, Guid PatientId, string PatientName, Guid DoctorId, string DoctorName,
    string ChiefComplaint, string? Symptoms, string? Diagnosis, IReadOnlyList<string> Icd10Codes,
    string? TreatmentPlan, string? Notes, DateOnly? FollowUpDate, DateTimeOffset CreatedAt,
    object? Vitals, int PrescriptionCount, int LabOrderCount);

public record InvoiceResponse(
    Guid Id, string InvoiceNo, Guid PatientId, string PatientName, InvoiceStatus Status,
    decimal Subtotal, decimal Discount, decimal Tax, decimal Total, decimal AmountPaid, decimal Balance,
    DateTimeOffset? IssuedAt, DateTimeOffset? DueAt, IReadOnlyList<InvoiceItemResponse> Items,
    IReadOnlyList<PaymentResponse> Payments);

public record InvoiceItemResponse(Guid Id, InvoiceItemCategory Category, string Description, int Quantity, decimal UnitPrice, decimal LineTotal);

public record PaymentResponse(Guid Id, PaymentProvider Provider, decimal Amount, PaymentStatus Status, DateTimeOffset? PaidAt, string? Reference);

public record LabOrderItemResponse(Guid Id, string TestCode, string TestName, LabOrderStatus Status);

public record LabOrderResponse(
    Guid Id, Guid PatientId, string PatientName, string DoctorName, LabOrderStatus Status,
    LabOrderPriority Priority, DateTimeOffset OrderedAt, DateTimeOffset? ApprovedAt,
    IReadOnlyList<LabOrderItemResponse> Items, IReadOnlyList<LabResultResponse> Results);

public record LabResultResponse(Guid Id, string TestName, string TestCode, string Value, string? Unit, decimal? ReferenceLow, decimal? ReferenceHigh, LabResultFlag Flag, string? Notes, DateTimeOffset EnteredAt);

public record SlotResponse(DateTimeOffset Start, DateTimeOffset End, bool Available);

public record LabTestResponse(Guid Id, string Code, string Name, string Category, string? Unit, decimal? ReferenceLow, decimal? ReferenceHigh, decimal Price);

public record HospitalResponse(Guid Id, string Name, string Slug, string Email, string Phone, HospitalStatus Status, string? RegistrationNo, DateTimeOffset? VerifiedAt, object? Address, int DepartmentCount, int DoctorCount);

public record DepartmentResponse(Guid Id, string Name, string Code, string? Description, bool IsActive, int DoctorCount);

public record PagedMeta(int Page, int Limit, int Total, int TotalPages);
