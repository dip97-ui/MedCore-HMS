using System.Linq.Expressions;
using MedCore.Application.Abstractions;
using MedCore.Domain;
using MedCore.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace MedCore.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context. Two things happen here that make the rest of the
/// code simpler: every hospital-scoped query is filtered to the caller's tenant,
/// and every write of an audited entity leaves an audit row behind.
/// </summary>
public class MedCoreDbContext(DbContextOptions<MedCoreDbContext> options, ICurrentUser currentUser)
    : DbContext(options)
{
    /// <summary>Tenant applied to reads. Set by the tenant middleware.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Platform administrators legitimately read across tenants.</summary>
    public bool BypassTenantFilter { get; set; }

    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<DoctorAvailability> DoctorAvailability => Set<DoctorAvailability>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<PatientAllergy> PatientAllergies => Set<PatientAllergy>();
    public DbSet<Vaccination> Vaccinations => Set<Vaccination>();
    public DbSet<FamilyHistory> FamilyHistories => Set<FamilyHistory>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public DbSet<Vitals> Vitals => Set<Vitals>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<MedicineBatch> MedicineBatches => Set<MedicineBatch>();
    public DbSet<LabTest> LabTests => Set<LabTest>();
    public DbSet<LabOrder> LabOrders => Set<LabOrder>();
    public DbSet<LabOrderItem> LabOrderItems => Set<LabOrderItem>();
    public DbSet<LabResult> LabResults => Set<LabResult>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<OtpToken> OtpTokens => Set<OtpToken>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    private static readonly HashSet<Type> AuditedEntities =
    [
        typeof(Patient), typeof(Appointment), typeof(MedicalRecord), typeof(Prescription),
        typeof(Invoice), typeof(Payment), typeof(User), typeof(Doctor), typeof(Medicine),
        typeof(LabOrder), typeof(Hospital), typeof(Department)
    ];

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MedCoreDbContext).Assembly);
        ApplyTenantFilters(modelBuilder);
        base.OnModelCreating(modelBuilder);
    }

    private void ApplyTenantFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var hospitalProperty = entityType.FindProperty(nameof(Appointment.HospitalId));
            if (hospitalProperty is null) continue;

            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var bypass = Expression.Property(Expression.Constant(this), nameof(BypassTenantFilter));
            var tenant = Expression.Property(Expression.Constant(this), nameof(TenantId));
            var property = Expression.Call(
                typeof(EF), nameof(EF.Property), [typeof(Guid?)], parameter,
                Expression.Constant(nameof(Appointment.HospitalId)));

            // The filter only bites once a tenant is resolved: sign-in and
            // platform-level reads run before that, and are guarded by
            // authorization instead.
            var noTenant = Expression.Equal(Expression.Convert(tenant, typeof(Guid?)), Expression.Constant(null, typeof(Guid?)));
            Expression body;
            if (hospitalProperty.ClrType == typeof(Guid))
            {
                var equals = Expression.Equal(Expression.Convert(property, typeof(Guid)), Expression.Convert(tenant, typeof(Guid)));
                body = Expression.OrElse(Expression.OrElse(bypass, noTenant), equals);
            }
            else
            {
                body = Expression.OrElse(Expression.OrElse(bypass, noTenant), Expression.Equal(property, Expression.Convert(tenant, typeof(Guid?))));
            }

            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(Expression.Lambda(body, parameter));
        }
    }

    public override int SaveChanges() => SaveChangesAsync().GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        StampTimestamps(now);
        var auditEntries = BuildAuditEntries(now);

        if (auditEntries.Count > 0) AuditLogs.AddRange(auditEntries);

        return await base.SaveChangesAsync(cancellationToken);
    }

    private void StampTimestamps(DateTimeOffset now)
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State != EntityState.Added && entry.State != EntityState.Modified) continue;

            if (entry.Metadata.FindProperty("UpdatedAt") is not null)
                entry.Property("UpdatedAt").CurrentValue = now;

            if (entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") is not null)
            {
                var current = (int)(entry.Property("Version").CurrentValue ?? 0);
                entry.Property("Version").CurrentValue = current + 1;
            }
        }
    }

    private List<AuditLog> BuildAuditEntries(DateTimeOffset now)
    {
        var logs = new List<AuditLog>();
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (!AuditedEntities.Contains(entry.Entity.GetType())) continue;

            var action = entry.State switch
            {
                EntityState.Added => "Create",
                EntityState.Modified => "Update",
                _ => "Delete"
            };

            var idValue = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Id")?.CurrentValue;
            var hospitalId = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "HospitalId")?.CurrentValue as Guid?;
            var changed = entry.State == EntityState.Modified
                ? string.Join(",", entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name))
                : null;

            logs.Add(new AuditLog
            {
                HospitalId = hospitalId ?? currentUser.HospitalId,
                UserId = currentUser.UserId,
                Action = action,
                EntityType = entry.Entity.GetType().Name,
                EntityId = idValue?.ToString(),
                Ip = currentUser.IpAddress,
                UserAgent = currentUser.UserAgent,
                Metadata = changed,
                CreatedAt = now
            });
        }
        return logs;
    }
}
