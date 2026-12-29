using MedCore.Domain;

namespace MedCore.Application.Common;

/// <summary>
/// The permission matrix from the PRD: one place that answers "may this role do
/// this?", used both for authorization policies and for the /auth/me payload so
/// the UI and the API can never disagree about who may do what.
/// </summary>
public static class Permissions
{
    public const string HospitalsManage = "hospitals:manage";
    public const string DepartmentsManage = "departments:manage";
    public const string StaffManage = "staff:manage";
    public const string DoctorsRead = "doctors:read";
    public const string PatientsRead = "patients:read";
    public const string PatientsWrite = "patients:write";
    public const string AppointmentsRead = "appointments:read";
    public const string AppointmentsWrite = "appointments:write";
    public const string EmrRead = "emr:read";
    public const string EmrWrite = "emr:write";
    public const string PrescriptionsWrite = "prescriptions:write";
    public const string PharmacyRead = "pharmacy:read";
    public const string PharmacyWrite = "pharmacy:write";
    public const string LabRead = "lab:read";
    public const string LabWrite = "lab:write";
    public const string LabApprove = "lab:approve";
    public const string BillingRead = "billing:read";
    public const string BillingWrite = "billing:write";
    public const string PaymentsWrite = "payments:write";
    public const string AnalyticsRead = "analytics:read";
    public const string AuditRead = "audit:read";

    private static readonly Dictionary<Role, string[]> Matrix = new()
    {
        [Role.SuperAdmin] =
        [
            HospitalsManage, DepartmentsManage, StaffManage, DoctorsRead, PatientsRead, AppointmentsRead,
            EmrRead, PharmacyRead, LabRead, BillingRead, AnalyticsRead, AuditRead
        ],
        [Role.HospitalAdmin] =
        [
            DepartmentsManage, StaffManage, DoctorsRead, PatientsRead, PatientsWrite, AppointmentsRead,
            AppointmentsWrite, EmrRead, PharmacyRead, PharmacyWrite, LabRead, BillingRead, BillingWrite,
            AnalyticsRead, AuditRead
        ],
        [Role.Doctor] =
        [
            DoctorsRead, PatientsRead, AppointmentsRead, AppointmentsWrite, EmrRead, EmrWrite,
            PrescriptionsWrite, PharmacyRead, LabRead, LabWrite, BillingRead
        ],
        [Role.Nurse] =
        [
            DoctorsRead, PatientsRead, AppointmentsRead, EmrRead, EmrWrite, LabRead
        ],
        [Role.Receptionist] =
        [
            DoctorsRead, PatientsRead, PatientsWrite, AppointmentsRead, AppointmentsWrite, BillingRead,
            BillingWrite, PaymentsWrite, EmrRead
        ],
        [Role.LabTechnician] =
        [
            PatientsRead, AppointmentsRead, LabRead, LabWrite, LabApprove, EmrRead
        ],
        [Role.Pharmacist] =
        [
            PatientsRead, PharmacyRead, PharmacyWrite, PrescriptionsWrite, EmrRead
        ],
        [Role.Accountant] =
        [
            PatientsRead, BillingRead, BillingWrite, PaymentsWrite, AnalyticsRead, AppointmentsRead
        ],
        [Role.Patient] =
        [
            // Patients read their own record, appointments, notes and bills; the
            // services restrict every one of those to the patient's own rows.
            PatientsRead, AppointmentsRead, EmrRead, BillingRead, PaymentsWrite, DoctorsRead
        ]
    };

    public static IReadOnlyCollection<string> For(Role role) =>
        Matrix.TryGetValue(role, out var permissions) ? permissions : [];

    public static bool Allows(Role role, string permission) => For(role).Contains(permission);
}
