using MedCore.Domain;
using MedCore.Domain.Entities;

namespace MedCore.Application.Repositories;

public interface IUserRepository : IRepository<User>
{
    Task<User?> FindByEmailAsync(string email, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);
    Task<User?> FindWithHospitalAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<User>> ListByHospitalAsync(Guid hospitalId, CancellationToken ct = default);
}

public interface IHospitalRepository : IRepository<Hospital>
{
    Task<Hospital?> FindBySlugAsync(string slug, CancellationToken ct = default);
    Task<Hospital?> FindWithDepartmentsAsync(Guid id, CancellationToken ct = default);
    Task<bool> SlugExistsAsync(string slug, CancellationToken ct = default);
}

public interface IDepartmentRepository : IRepository<Department>
{
    Task<bool> CodeExistsAsync(Guid hospitalId, string code, CancellationToken ct = default);
    Task<Department?> FindWithDoctorsAsync(Guid id, CancellationToken ct = default);
}

public interface IRoomRepository : IRepository<Room>
{
    Task<bool> RoomNoExistsAsync(Guid hospitalId, string roomNo, CancellationToken ct = default);
}

public interface IDoctorRepository : IRepository<Doctor>
{
    Task<Doctor?> FindByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<Doctor?> FindWithAvailabilityAsync(Guid id, CancellationToken ct = default);
    Task<bool> LicenseExistsAsync(string licenseNo, CancellationToken ct = default);
}

public interface IPatientRepository : IRepository<Patient>
{
    Task<Patient?> FindByUserIdAsync(Guid userId, CancellationToken ct = default);
    Task<string> NextMrnAsync(Guid hospitalId, CancellationToken ct = default);
}

public interface IAppointmentRepository : IRepository<Appointment>
{
    Task<bool> IsSlotHeldAsync(Guid doctorId, DateTimeOffset start, CancellationToken ct = default);
    Task<bool> PatientHasOverlapAsync(Guid patientId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default);
    Task<IReadOnlyList<Appointment>> ListForDoctorOnDayAsync(Guid doctorId, DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, CancellationToken ct = default);
    Task<IReadOnlyList<Appointment>> ListDueForReminderAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
}

public interface IMedicalRecordRepository : IRepository<MedicalRecord>
{
    Task<MedicalRecord?> FindByAppointmentAsync(Guid appointmentId, CancellationToken ct = default);
}

public interface IPrescriptionRepository : IRepository<Prescription>
{
    Task<Prescription?> FindWithItemsAsync(Guid id, CancellationToken ct = default);
}

public interface IMedicineRepository : IRepository<Medicine>
{
    Task<Medicine?> FindWithBatchesAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<MedicineBatch>> ListExpiringBeforeAsync(Guid hospitalId, DateOnly cutoff, CancellationToken ct = default);
}

public interface ILabTestRepository : IRepository<LabTest>
{
    Task<LabTest?> FindByCodeAsync(Guid hospitalId, string code, CancellationToken ct = default);
}

public interface ILabOrderRepository : IRepository<LabOrder>
{
    Task<LabOrder?> FindWithResultsAsync(Guid id, CancellationToken ct = default);
}

public interface ILabResultRepository : IRepository<LabResult>
{
}

public interface IInvoiceRepository : IRepository<Invoice>
{
    Task<Invoice?> FindWithItemsAsync(Guid id, CancellationToken ct = default);
    Task<string> NextInvoiceNoAsync(Guid hospitalId, CancellationToken ct = default);
    Task<Invoice?> FindByAppointmentAsync(Guid appointmentId, CancellationToken ct = default);
}

public interface IPaymentRepository : IRepository<Payment>
{
}

public interface INotificationRepository : IRepository<Notification>
{
    Task<int> UnreadCountAsync(Guid userId, CancellationToken ct = default);
}

public interface IAuditLogRepository : IRepository<AuditLog>
{
}

public interface IOtpRepository : IRepository<OtpToken>
{
    Task<OtpToken?> FindLatestActiveAsync(Guid userId, OtpPurpose purpose, DateTimeOffset now, CancellationToken ct = default);
}

public interface IRefreshTokenRepository : IRepository<RefreshToken>
{
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeFamilyAsync(Guid userId, string deviceId, DateTimeOffset now, CancellationToken ct = default);
    Task RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken ct = default);
}
