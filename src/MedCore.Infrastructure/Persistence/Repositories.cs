using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Infrastructure.Persistence;

public class Repository<TEntity>(MedCoreDbContext db) : IRepository<TEntity> where TEntity : class
{
    protected readonly MedCoreDbContext Db = db;
    protected DbSet<TEntity> Set => Db.Set<TEntity>();

    public IQueryable<TEntity> Query() => Set.AsQueryable();

    public Task<TEntity?> FindAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(e => EF.Property<Guid>(e, "Id") == id, ct);

    public async Task AddAsync(TEntity entity, CancellationToken ct = default) => await Set.AddAsync(entity, ct);

    /// <summary>
    /// Marks only the aggregate root as modified. Calling Set.Update on a graph
    /// would force newly added children (a lab result, an invoice item) into the
    /// Modified state and turn their INSERT into an UPDATE of a row that does not
    /// exist yet.
    /// </summary>
    public void Update(TEntity entity)
    {
        var entry = Db.Entry(entity);
        if (entry.State == EntityState.Detached) Set.Attach(entity);
        entry.State = EntityState.Modified;
    }

    public void Remove(TEntity entity) => Set.Remove(entity);
}

public class UserRepository(MedCoreDbContext db) : Repository<User>(db), IUserRepository
{
    public Task<User?> FindByEmailAsync(string email, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(u => u.Email == email, ct);

    public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) =>
        Set.AnyAsync(u => u.Email == email, ct);

    public Task<User?> FindWithHospitalAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(u => u.Hospital).FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> ListByHospitalAsync(Guid hospitalId, CancellationToken ct = default) =>
        await Set.Where(u => u.HospitalId == hospitalId && u.DeletedAt == null)
            .OrderBy(u => u.Role).ThenBy(u => u.LastName).ToListAsync(ct);
}

public class HospitalRepository(MedCoreDbContext db) : Repository<Hospital>(db), IHospitalRepository
{
    public Task<Hospital?> FindBySlugAsync(string slug, CancellationToken ct = default) =>
        Set.Include(h => h.Address).FirstOrDefaultAsync(h => h.Slug == slug, ct);

    public Task<Hospital?> FindWithDepartmentsAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(h => h.Departments).Include(h => h.Address).FirstOrDefaultAsync(h => h.Id == id, ct);

    public Task<bool> SlugExistsAsync(string slug, CancellationToken ct = default) =>
        Set.AnyAsync(h => h.Slug == slug, ct);
}

public class DepartmentRepository(MedCoreDbContext db) : Repository<Department>(db), IDepartmentRepository
{
    public Task<bool> CodeExistsAsync(Guid hospitalId, string code, CancellationToken ct = default) =>
        Set.AnyAsync(d => d.HospitalId == hospitalId && d.Code == code, ct);

    public Task<Department?> FindWithDoctorsAsync(Guid id, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(d => d.Id == id, ct);
}

public class RoomRepository(MedCoreDbContext db) : Repository<Room>(db), IRoomRepository
{
    public Task<bool> RoomNoExistsAsync(Guid hospitalId, string roomNo, CancellationToken ct = default) =>
        Set.AnyAsync(r => r.HospitalId == hospitalId && r.RoomNo == roomNo, ct);
}

public class DoctorRepository(MedCoreDbContext db) : Repository<Doctor>(db), IDoctorRepository
{
    public Task<Doctor?> FindByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        Set.Include(d => d.User).FirstOrDefaultAsync(d => d.UserId == userId && d.DeletedAt == null, ct);

    public Task<Doctor?> FindWithAvailabilityAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(d => d.Availability).Include(d => d.User).Include(d => d.Department)
            .FirstOrDefaultAsync(d => d.Id == id && d.DeletedAt == null, ct);

    public Task<bool> LicenseExistsAsync(string licenseNo, CancellationToken ct = default) =>
        Set.AnyAsync(d => d.LicenseNo == licenseNo, ct);
}

public class PatientRepository(MedCoreDbContext db) : Repository<Patient>(db), IPatientRepository
{
    public Task<Patient?> FindByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(p => p.UserId == userId && p.DeletedAt == null, ct);

    public async Task<string> NextMrnAsync(Guid hospitalId, CancellationToken ct = default)
    {
        var count = await Set.CountAsync(p => p.HospitalId == hospitalId, ct);
        return $"MRN-{(count + 1):D6}";
    }
}

public class AppointmentRepository(MedCoreDbContext db) : Repository<Appointment>(db), IAppointmentRepository
{
    public Task<bool> IsSlotHeldAsync(Guid doctorId, DateTimeOffset start, CancellationToken ct = default)
    {
        var key = Appointment.BuildSlotKey(doctorId, start);
        return Set.AnyAsync(a => a.SlotKey == key, ct);
    }

    public Task<bool> PatientHasOverlapAsync(Guid patientId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct = default) =>
        Set.AnyAsync(a => a.PatientId == patientId
                          && a.DeletedAt == null
                          && a.Status != AppointmentStatus.Cancelled
                          && a.Status != AppointmentStatus.NoShow
                          && a.ScheduledStart < end
                          && a.ScheduledEnd > start, ct);

    public async Task<IReadOnlyList<Appointment>> ListForDoctorOnDayAsync(
        Guid doctorId, DateTimeOffset dayStartUtc, DateTimeOffset dayEndUtc, CancellationToken ct = default) =>
        await Set.Where(a => a.DoctorId == doctorId && a.ScheduledStart >= dayStartUtc && a.ScheduledStart < dayEndUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Appointment>> ListDueForReminderAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
        await Set.Include(a => a.Patient).Include(a => a.Doctor).ThenInclude(d => d.User)
            .Where(a => a.ScheduledStart >= from && a.ScheduledStart < to
                        && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
            .ToListAsync(ct);
}

public class MedicalRecordRepository(MedCoreDbContext db) : Repository<MedicalRecord>(db), IMedicalRecordRepository
{
    public Task<MedicalRecord?> FindByAppointmentAsync(Guid appointmentId, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(r => r.AppointmentId == appointmentId, ct);
}

public class PrescriptionRepository(MedCoreDbContext db) : Repository<Prescription>(db), IPrescriptionRepository
{
    public Task<Prescription?> FindWithItemsAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(p => p.Items).Include(p => p.Patient).Include(p => p.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(p => p.Id == id, ct);
}

public class MedicineRepository(MedCoreDbContext db) : Repository<Medicine>(db), IMedicineRepository
{
    public Task<Medicine?> FindWithBatchesAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(m => m.Batches).FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<MedicineBatch>> ListExpiringBeforeAsync(
        Guid hospitalId, DateOnly cutoff, CancellationToken ct = default) =>
        await db.MedicineBatches
            .Where(b => b.Medicine.HospitalId == hospitalId && b.ExpiryDate <= cutoff && !b.Quarantined)
            .OrderBy(b => b.ExpiryDate)
            .ToListAsync(ct);
}

public class LabTestRepository(MedCoreDbContext db) : Repository<LabTest>(db), ILabTestRepository
{
    public Task<LabTest?> FindByCodeAsync(Guid hospitalId, string code, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(t => (t.HospitalId == null || t.HospitalId == hospitalId) && t.Code == code, ct);
}

public class LabOrderRepository(MedCoreDbContext db) : Repository<LabOrder>(db), ILabOrderRepository
{
    public Task<LabOrder?> FindWithResultsAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(o => o.Items).ThenInclude(i => i.LabTest)
            .Include(o => o.Results)
            .Include(o => o.Patient)
            .Include(o => o.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
}

public class LabResultRepository(MedCoreDbContext db) : Repository<LabResult>(db), ILabResultRepository;

public class InvoiceRepository(MedCoreDbContext db) : Repository<Invoice>(db), IInvoiceRepository
{
    public Task<Invoice?> FindWithItemsAsync(Guid id, CancellationToken ct = default) =>
        Set.Include(i => i.Items).Include(i => i.Payments).Include(i => i.Patient)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task<string> NextInvoiceNoAsync(Guid hospitalId, CancellationToken ct = default)
    {
        var year = DateTime.UtcNow.Year;
        var count = await Set.CountAsync(i => i.HospitalId == hospitalId, ct);
        return $"INV-{year}-{(count + 1):D5}";
    }

    public Task<Invoice?> FindByAppointmentAsync(Guid appointmentId, CancellationToken ct = default) =>
        Set.Include(i => i.Items).FirstOrDefaultAsync(i => i.AppointmentId == appointmentId, ct);
}

public class PaymentRepository(MedCoreDbContext db) : Repository<Payment>(db), IPaymentRepository;

public class NotificationRepository(MedCoreDbContext db) : Repository<Notification>(db), INotificationRepository
{
    public Task<int> UnreadCountAsync(Guid userId, CancellationToken ct = default) =>
        Set.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);
}

public class AuditLogRepository(MedCoreDbContext db) : Repository<AuditLog>(db), IAuditLogRepository;

public class OtpRepository(MedCoreDbContext db) : Repository<OtpToken>(db), IOtpRepository
{
    public async Task<OtpToken?> FindLatestActiveAsync(Guid userId, OtpPurpose purpose, DateTimeOffset now, CancellationToken ct = default)
    {
        // A user has a handful of OTP rows; the validity rules are applied in
        // memory so the lookup does not depend on provider specific translation
        // of DateTimeOffset comparisons.
        var candidates = await Set.Where(t => t.UserId == userId).ToListAsync(ct);
        return candidates
            .Where(t => t.Purpose == purpose && t.ConsumedAt is null && t.ExpiresAt > now && t.Attempts < 5)
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefault();
    }
}

public class RefreshTokenRepository(MedCoreDbContext db) : Repository<RefreshToken>(db), IRefreshTokenRepository
{
    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default) =>
        Set.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task RevokeFamilyAsync(Guid userId, string deviceId, DateTimeOffset now, CancellationToken ct = default)
    {
        var tokens = await Set.Where(t => t.UserId == userId && t.DeviceId == deviceId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var token in tokens) token.RevokedAt = now;
    }

    public async Task RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken ct = default)
    {
        var tokens = await Set.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var token in tokens) token.RevokedAt = now;
    }
}
