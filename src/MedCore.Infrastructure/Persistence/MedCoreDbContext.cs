using System.Linq.Expressions;
using MedCore.Application.Abstractions;
using MedCore.Domain;
using MedCore.Domain.Entities;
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

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MedCoreDbContext).Assembly);
        ApplyDeleteBehaviour(modelBuilder);
        ApplyTenantFilters(modelBuilder);
        base.OnModelCreating(modelBuilder);
    }


    /// <summary>
    /// A hospital is the tenant root and is never removed by cascade: deleting one
    /// is an explicit, ordered operation. SQL Server rejects a schema in which two
    /// cascade paths reach the same table (error 1785), and every tenant-scoped
    /// table hangs off Hospital, so the default Cascade on a required HospitalId
    /// makes the migration unappliable. Detail rows that belong to their parent
    /// keep their Cascade and are configured explicitly per entity.
    /// </summary>
    private static void ApplyDeleteBehaviour(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                if (foreignKey.PrincipalEntityType.ClrType == typeof(Hospital)
                    && foreignKey.DeleteBehavior != DeleteBehavior.Restrict)
                {
                    foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
                }
            }
        }
    }

    private void ApplyTenantFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var hospitalProperty = entityType.FindProperty(nameof(Appointment.HospitalId));
            if (hospitalProperty is null) continue;
            if (typeof(ISharedCatalogue).IsAssignableFrom(entityType.ClrType)) continue;

            var parameter = Expression.Parameter(entityType.ClrType, "e");
            var context = Expression.Constant(this);
            var bypass = Expression.Property(context, nameof(BypassTenantFilter));
            var tenant = Expression.Property(context, nameof(TenantId));

            // Always compare as Guid? so a null tenant (sign-in, platform admin,
            // seed) does not throw when the filter is evaluated.
            var hospitalId = Expression.Convert(
                Expression.Property(parameter, nameof(Appointment.HospitalId)), typeof(Guid?));

            var noTenant = Expression.Equal(tenant, Expression.Constant(null, typeof(Guid?)));
            var sameTenant = Expression.Equal(hospitalId, tenant);
            var body = Expression.OrElse(Expression.OrElse(bypass, noTenant), sameTenant);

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
