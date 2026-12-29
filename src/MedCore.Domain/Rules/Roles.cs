using MedCore.Domain;

namespace MedCore.Domain.Rules;

/// <summary>
/// Role groupings used by authorization policies and by business rules that are
/// true for a class of staff rather than a single role.
/// </summary>
public static class Roles
{
    public const string SuperAdmin = nameof(Role.SuperAdmin);
    public const string HospitalAdmin = nameof(Role.HospitalAdmin);
    public const string Doctor = nameof(Role.Doctor);
    public const string Nurse = nameof(Role.Nurse);
    public const string Receptionist = nameof(Role.Receptionist);
    public const string LabTechnician = nameof(Role.LabTechnician);
    public const string Pharmacist = nameof(Role.Pharmacist);
    public const string Accountant = nameof(Role.Accountant);
    public const string Patient = nameof(Role.Patient);

    public static readonly string[] All =
    [
        SuperAdmin, HospitalAdmin, Doctor, Nurse, Receptionist,
        LabTechnician, Pharmacist, Accountant, Patient
    ];

    /// <summary>Roles that belong to one hospital and are therefore tenant scoped.</summary>
    public static readonly string[] TenantStaff =
    [
        HospitalAdmin, Doctor, Nurse, Receptionist, LabTechnician, Pharmacist, Accountant
    ];

    /// <summary>Roles allowed to see clinical detail for a patient.</summary>
    public static readonly string[] Clinical =
    [
        HospitalAdmin, Doctor, Nurse, LabTechnician
    ];

    public static readonly string[] FrontDesk =
    [
        HospitalAdmin, Receptionist, Accountant
    ];

    public static string ToStorage(Role role) => role.ToString();

    public static Role FromStorage(string value) =>
        Enum.Parse<Role>(value, ignoreCase: true);
}
