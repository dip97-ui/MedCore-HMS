using MedCore.Domain.Exceptions;
using MedCore.Domain.Rules;

namespace MedCore.Domain.Entities;

/// <summary>
/// The clinical note for one encounter. Records are append-only: corrections are
/// new entries, never deletions, because a medical record is a legal document.
/// </summary>
public class MedicalRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public string ChiefComplaint { get; set; } = string.Empty;
    public string? Symptoms { get; set; }
    public string? Diagnosis { get; set; }
    public string[] Icd10Codes { get; set; } = [];
    public string? TreatmentPlan { get; set; }
    public string? Notes { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Vitals? Vitals { get; set; }

    public void Amend(string? diagnosis, string? treatmentPlan, string? notes)
    {
        if (!string.IsNullOrWhiteSpace(diagnosis)) Diagnosis = diagnosis;
        if (!string.IsNullOrWhiteSpace(treatmentPlan)) TreatmentPlan = treatmentPlan;
        if (!string.IsNullOrWhiteSpace(notes)) Notes = notes;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

public class Vitals
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MedicalRecordId { get; set; }
    public MedicalRecord MedicalRecord { get; set; } = null!;
    public int? BpSystolic { get; set; }
    public int? BpDiastolic { get; set; }
    public int? Pulse { get; set; }
    public decimal? TemperatureC { get; set; }
    public int? Spo2 { get; set; }
    public decimal? HeightCm { get; set; }
    public decimal? WeightKg { get; set; }
    /// <summary>Derived from height and weight; never accepted from the client.</summary>
    public decimal? Bmi { get; set; }
    public Guid RecordedById { get; set; }
    public User RecordedBy { get; set; } = null!;
    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;

    public static Vitals Record(
        decimal? heightCm,
        decimal? weightKg,
        int? systolic,
        int? diastolic,
        int? pulse,
        decimal? temperatureC,
        int? spo2,
        Guid recordedById)
    {
        if (systolic is not null && (systolic < 40 || systolic > 300))
            throw DomainException.Validation("INVALID_VITAL", "Systolic pressure must be between 40 and 300 mmHg.");
        if (diastolic is not null && (diastolic < 20 || diastolic > 200))
            throw DomainException.Validation("INVALID_VITAL", "Diastolic pressure must be between 20 and 200 mmHg.");
        if (pulse is not null && (pulse < 20 || pulse > 250))
            throw DomainException.Validation("INVALID_VITAL", "Pulse must be between 20 and 250 bpm.");
        if (spo2 is not null && (spo2 < 50 || spo2 > 100))
            throw DomainException.Validation("INVALID_VITAL", "SpO2 must be between 50 and 100 percent.");
        if (temperatureC is not null && (temperatureC < 30 || temperatureC > 45))
            throw DomainException.Validation("INVALID_VITAL", "Temperature must be between 30 and 45 Celsius.");

        return new Vitals
        {
            BpSystolic = systolic,
            BpDiastolic = diastolic,
            Pulse = pulse,
            TemperatureC = temperatureC,
            Spo2 = spo2,
            HeightCm = heightCm,
            WeightKg = weightKg,
            Bmi = BmiCalculator.Compute(heightCm, weightKg),
            RecordedById = recordedById
        };
    }
}

public class Attachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid? MedicalRecordId { get; set; }
    public MedicalRecord? MedicalRecord { get; set; }
    public AttachmentKind Kind { get; set; } = AttachmentKind.Scan;
    public string FileName { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public Guid UploadedById { get; set; }
    public User UploadedBy { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
