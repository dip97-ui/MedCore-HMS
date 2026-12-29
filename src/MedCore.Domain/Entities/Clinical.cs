namespace MedCore.Domain.Entities;

public class Department
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
}

public class Room
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public string RoomNo { get; set; } = string.Empty;
    public RoomType Type { get; set; } = RoomType.General;
    public int Capacity { get; set; } = 1;
    public int OccupiedBeds { get; set; }
    public decimal DailyRate { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public int AvailableBeds => Math.Max(0, Capacity - OccupiedBeds);
}

public class Doctor
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public string Specialisation { get; set; } = string.Empty;
    public string LicenseNo { get; set; } = string.Empty;
    public string Qualification { get; set; } = string.Empty;
    public int ExperienceYears { get; set; }
    public decimal ConsultationFee { get; set; }
    public string? Bio { get; set; }
    public string? SignatureUrl { get; set; }
    public bool IsAcceptingPatients { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<DoctorAvailability> Availability { get; set; } = new List<DoctorAvailability>();
}

/// <summary>
/// A repeating weekly working window. Concrete slots are derived from these on
/// demand, so a change to the schedule applies to every future day at once.
/// </summary>
public class DoctorAvailability
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    /// <summary>0 = Sunday ... 6 = Saturday, matching DayOfWeek.</summary>
    public int DayOfWeek { get; set; }
    /// <summary>Minutes from midnight in the hospital's local time.</summary>
    public int StartMinute { get; set; }
    public int EndMinute { get; set; }
    public int SlotMinutes { get; set; } = 30;
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Patient
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    /// <summary>Medical record number, unique inside the hospital.</summary>
    public string Mrn { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public DateOnly DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public string? BloodGroup { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public Guid? AddressId { get; set; }
    public Address? Address { get; set; }
    public string? EmergencyName { get; set; }
    public string? EmergencyPhone { get; set; }
    public string? InsuranceProvider { get; set; }
    public string? InsurancePolicyNo { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<PatientAllergy> Allergies { get; set; } = new List<PatientAllergy>();

    public string FullName => $"{FirstName} {LastName}".Trim();

    public int AgeYears(DateOnly today)
    {
        var age = today.Year - DateOfBirth.Year;
        if (DateOfBirth > today.AddYears(-age)) age--;
        return age;
    }
}

public class PatientAllergy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public string Allergen { get; set; } = string.Empty;
    public string? Reaction { get; set; }
    public string? Severity { get; set; }
    public DateTimeOffset NotedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Vaccination
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public string VaccineName { get; set; } = string.Empty;
    public string? BatchNo { get; set; }
    public DateOnly AdministeredOn { get; set; }
    public DateOnly? NextDueOn { get; set; }
}

public class FamilyHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public string Condition { get; set; } = string.Empty;
    public string Relation { get; set; } = string.Empty;
}
