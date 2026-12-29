using System.ComponentModel.DataAnnotations;
using MedCore.Domain;

namespace MedCore.Application.Dtos;

public record BookAppointmentRequest(
    Guid PatientId,
    Guid DoctorId,
    Guid? DepartmentId,
    [Required] DateTimeOffset Start,
    AppointmentType Type = AppointmentType.Opd,
    string? Reason = null);

public record ChangeAppointmentStatusRequest(AppointmentStatus Status, string? Reason);

public record AppointmentDto(
    Guid Id,
    Guid PatientId,
    string PatientName,
    string PatientMrn,
    Guid DoctorId,
    string DoctorName,
    string? Department,
    DateTimeOffset Start,
    DateTimeOffset End,
    AppointmentStatus Status,
    AppointmentType Type,
    string? Reason,
    bool HasMedicalRecord);

public record VitalsInput(
    int? BpSystolic,
    int? BpDiastolic,
    int? Pulse,
    decimal? TemperatureC,
    int? Spo2,
    decimal? HeightCm,
    decimal? WeightKg);

public record CreateMedicalRecordRequest(
    Guid AppointmentId,
    [Required, MaxLength(500)] string ChiefComplaint,
    string? Symptoms,
    string? Diagnosis,
    IReadOnlyList<string>? Icd10Codes,
    string? TreatmentPlan,
    string? Notes,
    DateOnly? FollowUpDate,
    VitalsInput? Vitals);

public record AmendMedicalRecordRequest(string? Diagnosis, string? TreatmentPlan, string? Notes);

public record VitalsDto(
    int? BpSystolic, int? BpDiastolic, int? Pulse, decimal? TemperatureC,
    int? Spo2, decimal? HeightCm, decimal? WeightKg, decimal? Bmi, string? RecordedByName, DateTimeOffset RecordedAt);

public record MedicalRecordDto(
    Guid Id,
    Guid AppointmentId,
    Guid PatientId,
    string PatientName,
    Guid DoctorId,
    string DoctorName,
    string ChiefComplaint,
    string? Symptoms,
    string? Diagnosis,
    IReadOnlyList<string> Icd10Codes,
    string? TreatmentPlan,
    string? Notes,
    DateOnly? FollowUpDate,
    DateTimeOffset CreatedAt,
    VitalsDto? Vitals,
    int PrescriptionCount,
    int LabOrderCount);

public record PrescriptionItemInput(
    Guid? MedicineId,
    [Required, MaxLength(120)] string MedicineName,
    MedicineForm Form,
    [Required, MaxLength(40)] string Dosage,
    DoseFrequency Frequency,
    [Range(1, 365)] int DurationDays,
    [Range(1, 1000)] int Quantity,
    string? Instructions);

public record CreatePrescriptionRequest(
    Guid MedicalRecordId,
    string? Instructions,
    [Required, MinLength(1)] IReadOnlyList<PrescriptionItemInput> Items);

public record PrescriptionItemDto(
    Guid Id, string MedicineName, MedicineForm Form, string Dosage, DoseFrequency Frequency,
    int DurationDays, int Quantity, int DispensedQuantity, string? Instructions);

public record PrescriptionDto(
    Guid Id,
    Guid MedicalRecordId,
    Guid PatientId,
    string PatientName,
    string DoctorName,
    PrescriptionStatus Status,
    DateTimeOffset IssuedAt,
    string? Instructions,
    IReadOnlyList<PrescriptionItemDto> Items,
    bool PdfAvailable);

public record CreateMedicineRequest(
    [Required, MaxLength(120)] string Name,
    string? GenericName,
    MedicineForm Form,
    [Required, MaxLength(40)] string Strength,
    string Unit,
    [Range(0, 100000)] int ReorderLevel,
    [Range(0, 1000000)] decimal UnitPrice);

public record AddMedicineBatchRequest(
    [Required, MaxLength(40)] string BatchNo,
    DateOnly? ManufacturedOn,
    [Required] DateOnly ExpiryDate,
    [Range(1, 1000000)] int Quantity,
    decimal UnitCost,
    decimal Mrp);

public record MedicineDto(
    Guid Id, string Name, string? GenericName, MedicineForm Form, string Strength, string Unit,
    int ReorderLevel, decimal UnitPrice, int TotalQuantity, bool LowStock,
    DateOnly? NearestExpiry);

public record DispenseItemRequest(Guid PrescriptionItemId, int Quantity);

public record DispenseRequest(Guid PrescriptionId, IReadOnlyList<DispenseItemRequest>? Items);

public record DispenseResultDto(Guid PrescriptionId, PrescriptionStatus Status, decimal ChargedAmount, Guid? InvoiceId, IReadOnlyList<string> Warnings);

public record StockAlertDto(Guid MedicineId, string Name, int TotalQuantity, int ReorderLevel, DateOnly? NearestExpiry, int DaysToExpiry);

public record CreateLabOrderRequest(
    Guid? MedicalRecordId,
    Guid PatientId,
    LabOrderPriority Priority,
    [Required, MinLength(1)] IReadOnlyList<string> TestCodes,
    string? Notes);

public record RecordLabResultRequest(
    Guid LabOrderItemId,
    [Required, MaxLength(80)] string Value,
    string? Unit,
    string? Notes,
    LabResultFlag? Flag);

public record LabResultDto(
    Guid Id, string TestName, string TestCode, string Value, string? Unit,
    decimal? ReferenceLow, decimal? ReferenceHigh, LabResultFlag Flag, string? Notes, DateTimeOffset EnteredAt);

public record LabOrderItemDto(Guid Id, string TestCode, string TestName, LabOrderStatus Status);

public record LabOrderDto(
    Guid Id, Guid PatientId, string PatientName, string DoctorName, LabOrderStatus Status,
    LabOrderPriority Priority, DateTimeOffset OrderedAt, DateTimeOffset? ApprovedAt,
    IReadOnlyList<LabOrderItemDto> Items, IReadOnlyList<LabResultDto> Results);

public record LabTestDto(Guid Id, string Code, string Name, string Category, string? Unit, decimal? ReferenceLow, decimal? ReferenceHigh, decimal Price);
