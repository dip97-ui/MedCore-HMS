using MedCore.Domain.Exceptions;

namespace MedCore.Domain.Entities;

public class Prescription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Guid MedicalRecordId { get; set; }
    public MedicalRecord MedicalRecord { get; set; } = null!;
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public PrescriptionStatus Status { get; set; } = PrescriptionStatus.Issued;
    public DateTimeOffset IssuedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? PdfKey { get; set; }
    public string? Instructions { get; set; }

    public ICollection<PrescriptionItem> Items { get; set; } = new List<PrescriptionItem>();

    public void RefreshDispenseStatus()
    {
        if (Status == PrescriptionStatus.Cancelled) return;
        var anyDispensed = Items.Any(i => i.DispensedQuantity > 0);
        var allDispensed = Items.All(i => i.DispensedQuantity >= i.Quantity);
        Status = allDispensed
            ? PrescriptionStatus.Dispensed
            : anyDispensed
                ? PrescriptionStatus.PartiallyDispensed
                : PrescriptionStatus.Issued;
    }
}

public class PrescriptionItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PrescriptionId { get; set; }
    public Prescription Prescription { get; set; } = null!;
    public Guid? MedicineId { get; set; }
    public Medicine? Medicine { get; set; }
    public string MedicineName { get; set; } = string.Empty;
    public MedicineForm Form { get; set; }
    public string Dosage { get; set; } = string.Empty;
    public DoseFrequency Frequency { get; set; }
    public int DurationDays { get; set; }
    public int Quantity { get; set; }
    public string? Instructions { get; set; }
    public int DispensedQuantity { get; set; }
}

public class Medicine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string? GenericName { get; set; }
    public MedicineForm Form { get; set; }
    public string Strength { get; set; } = string.Empty;
    public string Unit { get; set; } = "unit";
    public int ReorderLevel { get; set; } = 20;
    public decimal UnitPrice { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<MedicineBatch> Batches { get; set; } = new List<MedicineBatch>();

    public int TotalQuantity => Batches.Where(b => !b.Quarantined).Sum(b => b.Quantity);

    public bool IsLowStock => TotalQuantity < ReorderLevel;

    /// <summary>
    /// Dispenses oldest-first (FIFO) and refuses expired or quarantined stock.
    /// Returns the batches and quantities consumed so the caller can bill them.
    /// </summary>
    public IReadOnlyList<(MedicineBatch Batch, int Quantity)> Dispense(int quantity, DateOnly today)
    {
        if (quantity <= 0)
            throw DomainException.Validation("INVALID_QUANTITY", "Quantity to dispense must be greater than zero.");

        var usable = Batches
            .Where(b => !b.Quarantined && b.ExpiryDate > today && b.Quantity > 0)
            .OrderBy(b => b.ExpiryDate)
            .ToList();

        var available = usable.Sum(b => b.Quantity);
        if (available < quantity)
            throw DomainException.Conflict("INSUFFICIENT_STOCK", $"Only {available} unit(s) of {Name} are available to dispense.");

        var consumed = new List<(MedicineBatch, int)>();
        var remaining = quantity;
        foreach (var batch in usable)
        {
            if (remaining == 0) break;
            var take = Math.Min(batch.Quantity, remaining);
            batch.Quantity -= take;
            remaining -= take;
            consumed.Add((batch, take));
        }

        return consumed;
    }
}

public class MedicineBatch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MedicineId { get; set; }
    public Medicine Medicine { get; set; } = null!;
    public string BatchNo { get; set; } = string.Empty;
    public DateOnly? ManufacturedOn { get; set; }
    public DateOnly ExpiryDate { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal Mrp { get; set; }
    public DateTimeOffset ReceivedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool Quarantined { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool IsExpired(DateOnly today) => ExpiryDate <= today;

    public int DaysUntilExpiry(DateOnly today) => ExpiryDate.DayNumber - today.DayNumber;

    public void Quarantine()
    {
        Quarantined = true;
        Quantity = 0;
    }
}
