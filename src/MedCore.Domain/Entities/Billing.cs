using MedCore.Domain.Exceptions;

namespace MedCore.Domain.Entities;

/// <summary>
/// One bill per visit. Line items are the only source of the totals: every
/// mutation recomputes them, so the invoice can never drift from its items.
/// </summary>
public class Invoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public string InvoiceNo { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public Guid? AppointmentId { get; set; }
    public Appointment? Appointment { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public decimal AmountPaid { get; set; }
    public string Currency { get; set; } = "INR";
    public DateTimeOffset? IssuedAt { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;
    public int Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public decimal Balance => Total - AmountPaid;

    public InvoiceItem AddItem(InvoiceItemCategory category, string description, int quantity, decimal unitPrice, string? refId = null)
    {
        if (Status != InvoiceStatus.Draft)
            throw DomainException.Conflict("INVOICE_LOCKED", "Items can only be added while the invoice is a draft.");
        if (quantity <= 0)
            throw DomainException.Validation("INVALID_QUANTITY", "Item quantity must be greater than zero.");
        if (unitPrice < 0)
            throw DomainException.Validation("INVALID_PRICE", "Item price cannot be negative.");

        var item = new InvoiceItem
        {
            InvoiceId = Id,
            Category = category,
            Description = description,
            Quantity = quantity,
            UnitPrice = unitPrice,
            LineTotal = Math.Round(unitPrice * quantity, 2, MidpointRounding.AwayFromZero),
            RefId = refId
        };
        Items.Add(item);
        Recalculate();
        return item;
    }

    public void ApplyDiscount(decimal discount)
    {
        if (Status != InvoiceStatus.Draft)
            throw DomainException.Conflict("INVOICE_LOCKED", "The discount can only change while the invoice is a draft.");
        if (discount < 0) throw DomainException.Validation("INVALID_DISCOUNT", "Discount cannot be negative.");
        if (discount > Subtotal) throw DomainException.Validation("INVALID_DISCOUNT", "Discount cannot exceed the subtotal.");
        Discount = Math.Round(discount, 2, MidpointRounding.AwayFromZero);
        Recalculate();
    }

    public void ApplyTax(decimal tax)
    {
        if (Status != InvoiceStatus.Draft)
            throw DomainException.Conflict("INVOICE_LOCKED", "Tax can only change while the invoice is a draft.");
        if (tax < 0) throw DomainException.Validation("INVALID_TAX", "Tax cannot be negative.");
        Tax = Math.Round(tax, 2, MidpointRounding.AwayFromZero);
        Recalculate();
    }

    public void Issue(DateTimeOffset now, int dueInDays = 7)
    {
        if (Status != InvoiceStatus.Draft)
            throw DomainException.Conflict("INVALID_TRANSITION", $"Only a draft invoice can be issued, this one is {Status}.");
        if (Items.Count == 0)
            throw DomainException.Validation("EMPTY_INVOICE", "An invoice needs at least one line item before it can be issued.");
        Status = InvoiceStatus.Issued;
        IssuedAt = now;
        DueAt = now.AddDays(dueInDays);
    }

    /// <summary>
    /// Applies a confirmed payment. Returns false when the payment would take the
    /// invoice over its total, which callers treat as a validation error rather
    /// than silently over-crediting the patient.
    /// </summary>
    public bool ApplyPayment(decimal amount)
    {
        if (Status is InvoiceStatus.Draft or InvoiceStatus.Cancelled)
            throw DomainException.Conflict("INVOICE_NOT_PAYABLE", $"A {Status} invoice cannot accept payment.");
        if (amount <= 0) throw DomainException.Validation("INVALID_AMOUNT", "Payment amount must be greater than zero.");
        if (AmountPaid + amount > Total + 0.01m) return false;

        AmountPaid = Math.Round(AmountPaid + amount, 2, MidpointRounding.AwayFromZero);
        Status = AmountPaid >= Total ? InvoiceStatus.Paid : InvoiceStatus.PartiallyPaid;
        return true;
    }

    public void Recalculate()
    {
        Subtotal = Math.Round(Items.Sum(i => i.LineTotal), 2, MidpointRounding.AwayFromZero);
        Total = Math.Round(Subtotal - Discount + Tax, 2, MidpointRounding.AwayFromZero);
        if (Total < 0) Total = 0;
        if (Status is InvoiceStatus.PartiallyPaid or InvoiceStatus.Paid && AmountPaid >= Total)
            Status = InvoiceStatus.Paid;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

public class InvoiceItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public InvoiceItemCategory Category { get; set; }
    public string Description { get; set; } = string.Empty;
    public int Quantity { get; set; } = 1;
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public string? RefId { get; set; }
}

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HospitalId { get; set; }
    public Hospital Hospital { get; set; } = null!;
    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public PaymentProvider Provider { get; set; }
    public string? ProviderRef { get; set; }
    public decimal Amount { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public string? IdempotencyKey { get; set; }
    public string? FailureReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PaidAt { get; set; }

    public void Succeed(string? providerRef, DateTimeOffset now)
    {
        Status = PaymentStatus.Succeeded;
        ProviderRef = providerRef ?? ProviderRef;
        PaidAt = now;
    }

    public void Fail(string reason)
    {
        Status = PaymentStatus.Failed;
        FailureReason = reason;
    }
}
