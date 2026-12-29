using MedCore.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedCore.Infrastructure.Persistence;

internal static class EntityConfig
{
    public static void Money<T>(EntityTypeBuilder<T> b, params string[] properties) where T : class
    {
        foreach (var property in properties)
            b.Property(property).HasPrecision(18, 2);
    }

    /// <summary>
    /// Enums are stored as their integer value. That keeps every status filter
    /// translatable by both SQL Server and SQLite; the API still exposes them as
    /// readable strings through the JSON enum converter.
    /// </summary>
    public static void EnumColumn<T>(EntityTypeBuilder<T> b, params string[] properties) where T : class
    {
        foreach (var property in properties)
            b.Property(property).HasColumnName(property);
    }
}

public class HospitalConfiguration : IEntityTypeConfiguration<Hospital>
{
    public void Configure(EntityTypeBuilder<Hospital> b)
    {
        b.ToTable("Hospitals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(160).IsRequired();
        b.Property(x => x.Slug).HasMaxLength(80).IsRequired();
        b.HasIndex(x => x.Slug).IsUnique();
        b.Property(x => x.Email).HasMaxLength(160).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(30).IsRequired();
        b.Property(x => x.Timezone).HasMaxLength(60).IsRequired();
        EntityConfig.EnumColumn(b, nameof(Hospital.Status));
        b.HasIndex(x => x.Status);
        b.HasOne(x => x.Address).WithMany().HasForeignKey(x => x.AddressId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Email).HasMaxLength(160).IsRequired();
        b.HasIndex(x => x.Email).IsUnique();
        b.Property(x => x.PasswordHash).HasMaxLength(200).IsRequired();
        b.Property(x => x.FirstName).HasMaxLength(80).IsRequired();
        b.Property(x => x.LastName).HasMaxLength(80).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(30);
        EntityConfig.EnumColumn(b, nameof(User.Role));
        b.HasIndex(x => new { x.HospitalId, x.Role });
        b.HasOne(x => x.Hospital).WithMany(h => h.Users).HasForeignKey(x => x.HospitalId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.FullName);
    }
}

public class DoctorConfiguration : IEntityTypeConfiguration<Doctor>
{
    public void Configure(EntityTypeBuilder<Doctor> b)
    {
        b.ToTable("Doctors");
        b.HasKey(x => x.Id);
        b.Property(x => x.Specialisation).HasMaxLength(120).IsRequired();
        b.Property(x => x.LicenseNo).HasMaxLength(60).IsRequired();
        b.HasIndex(x => x.LicenseNo).IsUnique();
        b.Property(x => x.Qualification).HasMaxLength(160).IsRequired();
        b.Property(x => x.Bio).HasMaxLength(2000);
        EntityConfig.Money(b, nameof(Doctor.ConsultationFee));
        b.HasOne(x => x.User).WithOne(u => u.Doctor).HasForeignKey<Doctor>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Hospital).WithMany().HasForeignKey(x => x.HospitalId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.HospitalId, x.Specialisation });
        b.HasIndex(x => x.DeletedAt);
    }
}

public class DoctorAvailabilityConfiguration : IEntityTypeConfiguration<DoctorAvailability>
{
    public void Configure(EntityTypeBuilder<DoctorAvailability> b)
    {
        b.ToTable("DoctorAvailability");
        b.HasKey(x => x.Id);
        b.HasOne(x => x.Doctor).WithMany(d => d.Availability).HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.DoctorId, x.DayOfWeek });
    }
}

public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> b)
    {
        b.ToTable("Patients");
        b.HasKey(x => x.Id);
        b.Property(x => x.Mrn).HasMaxLength(30).IsRequired();
        b.HasIndex(x => new { x.HospitalId, x.Mrn }).IsUnique();
        b.Property(x => x.FirstName).HasMaxLength(80).IsRequired();
        b.Property(x => x.LastName).HasMaxLength(80).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(30);
        b.Property(x => x.Email).HasMaxLength(160);
        b.Property(x => x.BloodGroup).HasMaxLength(8);
        EntityConfig.EnumColumn(b, nameof(Patient.Gender));
        b.HasOne(x => x.User).WithOne(u => u.Patient).HasForeignKey<Patient>(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.Hospital).WithMany().HasForeignKey(x => x.HospitalId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.LastName, x.FirstName });
        b.HasIndex(x => x.DeletedAt);
        b.Ignore(x => x.FullName);
    }
}

public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> b)
    {
        b.ToTable("Appointments");
        b.HasKey(x => x.Id);
        b.Property(x => x.SlotKey).HasMaxLength(80);
        // Filtered unique index: a doctor can hold exactly one appointment per
        // start time, while cancelled rows (SlotKey = NULL) stay in the table.
        b.HasIndex(x => x.SlotKey).IsUnique().HasFilter("[SlotKey] IS NOT NULL");
        EntityConfig.EnumColumn(b, nameof(Appointment.Status), nameof(Appointment.Type));
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.CancellationReason).HasMaxLength(500);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.HospitalId, x.ScheduledStart });
        b.HasIndex(x => new { x.DoctorId, x.ScheduledStart });
        b.HasIndex(x => new { x.PatientId, x.ScheduledStart });
        b.HasIndex(x => x.Status);
    }
}

public class MedicalRecordConfiguration : IEntityTypeConfiguration<MedicalRecord>
{
    public void Configure(EntityTypeBuilder<MedicalRecord> b)
    {
        b.ToTable("MedicalRecords");
        b.HasKey(x => x.Id);
        b.Property(x => x.ChiefComplaint).HasMaxLength(500).IsRequired();
        b.Property(x => x.Symptoms).HasMaxLength(2000);
        b.Property(x => x.Diagnosis).HasMaxLength(2000);
        b.Property(x => x.TreatmentPlan).HasMaxLength(4000);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.HasIndex(x => x.AppointmentId).IsUnique();
        b.HasOne(x => x.Appointment).WithOne().HasForeignKey<MedicalRecord>(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PatientId, x.CreatedAt });
    }
}

public class VitalsConfiguration : IEntityTypeConfiguration<Vitals>
{
    public void Configure(EntityTypeBuilder<Vitals> b)
    {
        b.ToTable("Vitals");
        b.HasKey(x => x.Id);
        b.Property(x => x.TemperatureC).HasPrecision(4, 1);
        b.Property(x => x.HeightCm).HasPrecision(5, 1);
        b.Property(x => x.WeightKg).HasPrecision(5, 1);
        b.Property(x => x.Bmi).HasPrecision(5, 1);
        b.HasOne(x => x.MedicalRecord).WithOne(r => r.Vitals).HasForeignKey<Vitals>(x => x.MedicalRecordId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.RecordedBy).WithMany().HasForeignKey(x => x.RecordedById).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PrescriptionConfiguration : IEntityTypeConfiguration<Prescription>
{
    public void Configure(EntityTypeBuilder<Prescription> b)
    {
        b.ToTable("Prescriptions");
        b.HasKey(x => x.Id);
        EntityConfig.EnumColumn(b, nameof(Prescription.Status));
        b.Property(x => x.Instructions).HasMaxLength(1000);
        b.HasOne(x => x.MedicalRecord).WithMany().HasForeignKey(x => x.MedicalRecordId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PatientId, x.IssuedAt });
    }
}

public class PrescriptionItemConfiguration : IEntityTypeConfiguration<PrescriptionItem>
{
    public void Configure(EntityTypeBuilder<PrescriptionItem> b)
    {
        b.ToTable("PrescriptionItems");
        b.HasKey(x => x.Id);
        b.Property(x => x.MedicineName).HasMaxLength(160).IsRequired();
        b.Property(x => x.Dosage).HasMaxLength(60).IsRequired();
        b.Property(x => x.Instructions).HasMaxLength(400);
        EntityConfig.EnumColumn(b, nameof(PrescriptionItem.Form), nameof(PrescriptionItem.Frequency));
        b.HasOne(x => x.Prescription).WithMany(p => p.Items).HasForeignKey(x => x.PrescriptionId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Medicine).WithMany().HasForeignKey(x => x.MedicineId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class MedicineConfiguration : IEntityTypeConfiguration<Medicine>
{
    public void Configure(EntityTypeBuilder<Medicine> b)
    {
        b.ToTable("Medicines");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(160).IsRequired();
        b.Property(x => x.GenericName).HasMaxLength(160);
        b.Property(x => x.Strength).HasMaxLength(40).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(20).IsRequired();
        EntityConfig.Money(b, nameof(Medicine.UnitPrice));
        EntityConfig.EnumColumn(b, nameof(Medicine.Form));
        b.HasIndex(x => new { x.HospitalId, x.Name, x.Strength, x.Form }).IsUnique();
        b.Ignore(x => x.TotalQuantity);
        b.Ignore(x => x.IsLowStock);
    }
}

public class MedicineBatchConfiguration : IEntityTypeConfiguration<MedicineBatch>
{
    public void Configure(EntityTypeBuilder<MedicineBatch> b)
    {
        b.ToTable("MedicineBatches");
        b.HasKey(x => x.Id);
        b.Property(x => x.BatchNo).HasMaxLength(60).IsRequired();
        EntityConfig.Money(b, nameof(MedicineBatch.UnitCost), nameof(MedicineBatch.Mrp));
        b.HasIndex(x => new { x.MedicineId, x.BatchNo }).IsUnique();
        b.HasIndex(x => x.ExpiryDate);
        b.HasOne(x => x.Medicine).WithMany(m => m.Batches).HasForeignKey(x => x.MedicineId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class LabOrderConfiguration : IEntityTypeConfiguration<LabOrder>
{
    public void Configure(EntityTypeBuilder<LabOrder> b)
    {
        b.ToTable("LabOrders");
        b.HasKey(x => x.Id);
        EntityConfig.EnumColumn(b, nameof(LabOrder.Status), nameof(LabOrder.Priority));
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Doctor).WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.MedicalRecord).WithMany().HasForeignKey(x => x.MedicalRecordId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.HospitalId, x.Status });
    }
}

public class LabOrderItemConfiguration : IEntityTypeConfiguration<LabOrderItem>
{
    public void Configure(EntityTypeBuilder<LabOrderItem> b)
    {
        b.ToTable("LabOrderItems");
        b.HasKey(x => x.Id);
        EntityConfig.EnumColumn(b, nameof(LabOrderItem.Status));
        b.HasOne(x => x.LabOrder).WithMany(o => o.Items).HasForeignKey(x => x.LabOrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.LabTest).WithMany().HasForeignKey(x => x.LabTestId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.LabOrderId, x.LabTestId }).IsUnique();
    }
}

public class LabResultConfiguration : IEntityTypeConfiguration<LabResult>
{
    public void Configure(EntityTypeBuilder<LabResult> b)
    {
        b.ToTable("LabResults");
        b.HasKey(x => x.Id);
        b.Property(x => x.Value).HasMaxLength(120).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(40);
        b.Property(x => x.ReferenceLow).HasPrecision(10, 2);
        b.Property(x => x.ReferenceHigh).HasPrecision(10, 2);
        EntityConfig.EnumColumn(b, nameof(LabResult.Flag));
        b.HasIndex(x => x.LabOrderItemId).IsUnique();
        b.HasOne(x => x.LabOrder).WithMany(o => o.Results).HasForeignKey(x => x.LabOrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.LabOrderItem).WithOne(i => i.Result).HasForeignKey<LabResult>(x => x.LabOrderItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.EnteredBy).WithMany().HasForeignKey(x => x.EnteredById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.Restrict);
    }
}

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> b)
    {
        b.ToTable("Invoices");
        b.HasKey(x => x.Id);
        b.Property(x => x.InvoiceNo).HasMaxLength(40).IsRequired();
        b.HasIndex(x => x.InvoiceNo).IsUnique();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        EntityConfig.Money(b, nameof(Invoice.Subtotal), nameof(Invoice.Discount), nameof(Invoice.Tax), nameof(Invoice.Total), nameof(Invoice.AmountPaid));
        EntityConfig.EnumColumn(b, nameof(Invoice.Status));
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Appointment).WithMany().HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.HospitalId, x.CreatedAt });
        b.Ignore(x => x.Balance);
    }
}

public class InvoiceItemConfiguration : IEntityTypeConfiguration<InvoiceItem>
{
    public void Configure(EntityTypeBuilder<InvoiceItem> b)
    {
        b.ToTable("InvoiceItems");
        b.HasKey(x => x.Id);
        b.Property(x => x.Description).HasMaxLength(200).IsRequired();
        EntityConfig.Money(b, nameof(InvoiceItem.UnitPrice), nameof(InvoiceItem.LineTotal));
        EntityConfig.EnumColumn(b, nameof(InvoiceItem.Category));
        b.HasOne(x => x.Invoice).WithMany(i => i.Items).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("Payments");
        b.HasKey(x => x.Id);
        EntityConfig.Money(b, nameof(Payment.Amount));
        EntityConfig.EnumColumn(b, nameof(Payment.Provider), nameof(Payment.Status));
        b.Property(x => x.IdempotencyKey).HasMaxLength(160);
        b.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        b.HasOne(x => x.Invoice).WithMany(i => i.Payments).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.HospitalId, x.CreatedAt });
    }
}

public class LabTestConfiguration : IEntityTypeConfiguration<LabTest>
{
    public void Configure(EntityTypeBuilder<LabTest> b)
    {
        b.ToTable("LabTests");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(160).IsRequired();
        b.Property(x => x.Category).HasMaxLength(60).IsRequired();
        b.Property(x => x.Unit).HasMaxLength(40);
        b.Property(x => x.ReferenceLow).HasPrecision(10, 2);
        b.Property(x => x.ReferenceHigh).HasPrecision(10, 2);
        EntityConfig.Money(b, nameof(LabTest.Price));
        b.HasIndex(x => new { x.HospitalId, x.Code }).IsUnique();
    }
}

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(160).IsRequired();
        b.Property(x => x.Body).HasMaxLength(1000).IsRequired();
        EntityConfig.EnumColumn(b, nameof(Notification.Type), nameof(Notification.Channel));
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(40).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(80).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(80);
        b.Property(x => x.Ip).HasMaxLength(60);
        b.Property(x => x.UserAgent).HasMaxLength(300);
        b.Property(x => x.Metadata).HasMaxLength(1000);
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasIndex(x => new { x.HospitalId, x.CreatedAt });
    }
}

public class OtpTokenConfiguration : IEntityTypeConfiguration<OtpToken>
{
    public void Configure(EntityTypeBuilder<OtpToken> b)
    {
        b.ToTable("OtpTokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.CodeHash).HasMaxLength(200).IsRequired();
        EntityConfig.EnumColumn(b, nameof(OtpToken.Purpose));
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.UserId, x.Purpose });
    }
}

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.TokenHash).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.Property(x => x.DeviceId).HasMaxLength(64).IsRequired();
        b.Property(x => x.UserAgent).HasMaxLength(300);
        b.Property(x => x.Ip).HasMaxLength(60);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.UserId, x.DeviceId });
    }
}

public class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.ToTable("Departments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => new { x.HospitalId, x.Code }).IsUnique();
        b.HasOne(x => x.Hospital).WithMany(h => h.Departments).HasForeignKey(x => x.HospitalId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> b)
    {
        b.ToTable("Rooms");
        b.HasKey(x => x.Id);
        b.Property(x => x.RoomNo).HasMaxLength(20).IsRequired();
        EntityConfig.Money(b, nameof(Room.DailyRate));
        EntityConfig.EnumColumn(b, nameof(Room.Type));
        b.HasIndex(x => new { x.HospitalId, x.RoomNo }).IsUnique();
        b.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.SetNull);
        b.Ignore(x => x.AvailableBeds);
    }
}

public class PatientAllergyConfiguration : IEntityTypeConfiguration<PatientAllergy>
{
    public void Configure(EntityTypeBuilder<PatientAllergy> b)
    {
        b.ToTable("PatientAllergies");
        b.HasKey(x => x.Id);
        b.Property(x => x.Allergen).HasMaxLength(120).IsRequired();
        b.Property(x => x.Reaction).HasMaxLength(300);
        b.Property(x => x.Severity).HasMaxLength(40);
        b.HasOne(x => x.Patient).WithMany(p => p.Allergies).HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AddressConfiguration : IEntityTypeConfiguration<Address>
{
    public void Configure(EntityTypeBuilder<Address> b)
    {
        b.ToTable("Addresses");
        b.HasKey(x => x.Id);
        b.Property(x => x.Line1).HasMaxLength(200).IsRequired();
        b.Property(x => x.City).HasMaxLength(80).IsRequired();
        b.Property(x => x.State).HasMaxLength(80).IsRequired();
        b.Property(x => x.PostalCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.Country).HasMaxLength(2).IsRequired();
    }
}

public class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> b)
    {
        b.ToTable("Attachments");
        b.HasKey(x => x.Id);
        b.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        b.Property(x => x.MimeType).HasMaxLength(120).IsRequired();
        b.Property(x => x.StorageKey).HasMaxLength(300).IsRequired();
        EntityConfig.EnumColumn(b, nameof(Attachment.Kind));
        b.HasOne(x => x.MedicalRecord).WithMany().HasForeignKey(x => x.MedicalRecordId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.UploadedBy).WithMany().HasForeignKey(x => x.UploadedById).OnDelete(DeleteBehavior.Restrict);
    }
}

public class VaccinationConfiguration : IEntityTypeConfiguration<Vaccination>
{
    public void Configure(EntityTypeBuilder<Vaccination> b)
    {
        b.ToTable("Vaccinations");
        b.HasKey(x => x.Id);
        b.Property(x => x.VaccineName).HasMaxLength(120).IsRequired();
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class FamilyHistoryConfiguration : IEntityTypeConfiguration<FamilyHistory>
{
    public void Configure(EntityTypeBuilder<FamilyHistory> b)
    {
        b.ToTable("FamilyHistories");
        b.HasKey(x => x.Id);
        b.Property(x => x.Condition).HasMaxLength(120).IsRequired();
        b.Property(x => x.Relation).HasMaxLength(60).IsRequired();
        b.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
    }
}
