using MedCore.Domain.Exceptions;
using MedCore.Domain.Rules;

namespace MedCore.Domain.Entities;

/// <summary>
/// Marks a table that is shared across tenants (a global catalogue), so the
/// tenant query filter leaves it alone.
/// </summary>
public interface ISharedCatalogue
{
}

public class LabTest : ISharedCatalogue
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? HospitalId { get; set; }
    public Hospital? Hospital { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Unit { get; set; }
    public decimal? ReferenceLow { get; set; }
    public decimal? ReferenceHigh { get; set; }
    public decimal Price { get; set; }
    public int TurnaroundHours { get; set; } = 24;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class LabOrder
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid? MedicalRecordId { get; set; }
    public MedicalRecord? MedicalRecord { get; set; }
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public Guid DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public LabOrderStatus Status { get; set; } = LabOrderStatus.Ordered;
    public LabOrderPriority Priority { get; set; } = LabOrderPriority.Routine;
    public DateTimeOffset OrderedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SampleCollectedAt { get; set; }
    public DateTimeOffset? ResultReadyAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid? ApprovedById { get; set; }
    public User? ApprovedBy { get; set; }
    public string? Notes { get; set; }

    public ICollection<LabOrderItem> Items { get; set; } = new List<LabOrderItem>();
    public ICollection<LabResult> Results { get; set; } = new List<LabResult>();

    public void CollectSample()
    {
        if (Status != LabOrderStatus.Ordered)
            throw DomainException.Conflict("INVALID_TRANSITION", $"Cannot collect a sample for a {Status} order.");
        Status = LabOrderStatus.SampleCollected;
        SampleCollectedAt = DateTimeOffset.UtcNow;
    }

    public void StartProcessing()
    {
        // Entering results one test at a time is normal, so a second result on an
        // order that is already processing is a no-op rather than an error.
        if (Status == LabOrderStatus.Processing) return;
        if (Status is not (LabOrderStatus.Ordered or LabOrderStatus.SampleCollected))
            throw DomainException.Conflict("INVALID_TRANSITION", $"Cannot start processing a {Status} order.");

        Status = LabOrderStatus.Processing;
        SampleCollectedAt ??= DateTimeOffset.UtcNow;
    }

    public void MarkResultReady()
    {
        if (Status == LabOrderStatus.Approved)
            throw DomainException.Conflict("INVALID_TRANSITION", "An approved order cannot be re-opened by the technician.");
        if (Results.Count == 0)
            throw DomainException.Validation("NO_RESULTS", "Add at least one result before marking the order ready.");
        Status = LabOrderStatus.ResultReady;
        ResultReadyAt = DateTimeOffset.UtcNow;
    }

    public void Approve(Guid approverId)
    {
        if (Status != LabOrderStatus.ResultReady)
            throw DomainException.Conflict("INVALID_TRANSITION", "Only a result that is ready can be approved.");
        if (Results.Count != Items.Count)
            throw DomainException.Validation("INCOMPLETE_RESULTS", "Every ordered test needs a result before approval.");
        Status = LabOrderStatus.Approved;
        ApprovedAt = DateTimeOffset.UtcNow;
        ApprovedById = approverId;
    }

    public void Cancel()
    {
        if (Status == LabOrderStatus.Approved)
            throw DomainException.Conflict("INVALID_TRANSITION", "An approved report cannot be cancelled.");
        Status = LabOrderStatus.Cancelled;
    }
}

public class LabOrderItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LabOrderId { get; set; }
    public LabOrder LabOrder { get; set; } = null!;
    public Guid LabTestId { get; set; }
    public LabTest LabTest { get; set; } = null!;
    public LabOrderStatus Status { get; set; } = LabOrderStatus.Ordered;
    public LabResult? Result { get; set; }
}

public class LabResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LabOrderId { get; set; }
    public LabOrder LabOrder { get; set; } = null!;
    public Guid LabOrderItemId { get; set; }
    public LabOrderItem LabOrderItem { get; set; } = null!;
    public string Value { get; set; } = string.Empty;
    public string? Unit { get; set; }
    public decimal? ReferenceLow { get; set; }
    public decimal? ReferenceHigh { get; set; }
    public LabResultFlag Flag { get; set; } = LabResultFlag.Normal;
    public string? Notes { get; set; }
    public string? FileKey { get; set; }
    public Guid EnteredById { get; set; }
    public User EnteredBy { get; set; } = null!;
    public DateTimeOffset EnteredAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ApprovedById { get; set; }
    public User? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }

    public static LabResult Record(
        LabOrderItem item,
        string value,
        Guid enteredById,
        string? unit = null,
        decimal? referenceLow = null,
        decimal? referenceHigh = null,
        string? notes = null,
        LabResultFlag? flag = null)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw DomainException.Validation("INVALID_RESULT", "A lab result needs a value.");

        var low = referenceLow ?? item.LabTest.ReferenceLow;
        var high = referenceHigh ?? item.LabTest.ReferenceHigh;

        return new LabResult
        {
            LabOrderId = item.LabOrderId,
            LabOrderItemId = item.Id,
            Value = value.Trim(),
            Unit = unit ?? item.LabTest.Unit,
            ReferenceLow = low,
            ReferenceHigh = high,
            Flag = flag ?? LabFlagEvaluator.Evaluate(value, low, high),
            Notes = notes,
            EnteredById = enteredById
        };
    }
}
