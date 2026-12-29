using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedCore.Application.Services;

/// <summary>
/// Invoices and payments. Totals are always derived from line items, and a
/// payment only reaches the invoice after the provider confirms it, so a client
/// can never mark its own bill paid.
/// </summary>
public class BillingService(
    IInvoiceRepository invoices,
    IPatientRepository patients,
    IAppointmentRepository appointments,
    NotificationService notifications,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    ILogger<BillingService> logger)
{
    public async Task<InvoiceDto> CreateAsync(Guid hospitalId, CreateInvoiceRequest request, CancellationToken ct = default)
    {
        EnsureCanBill(hospitalId);

        var patient = await patients.FindAsync(request.PatientId, ct) ?? throw DomainException.NotFound("Patient", request.PatientId);
        if (patient.HospitalId != hospitalId) throw DomainException.Forbidden("That patient belongs to another hospital.");

        if (request.AppointmentId is not null)
        {
            var existing = await invoices.FindByAppointmentAsync(request.AppointmentId.Value, ct);
            if (existing is not null)
                throw DomainException.Conflict("INVOICE_EXISTS", $"Appointment already has invoice {existing.InvoiceNo}.");
        }

        var invoice = new Invoice
        {
            HospitalId = hospitalId,
            InvoiceNo = await invoices.NextInvoiceNoAsync(hospitalId, ct),
            PatientId = patient.Id,
            AppointmentId = request.AppointmentId,
            CreatedById = currentUser.RequireUserId()
        };

        foreach (var item in request.Items)
            invoice.AddItem(item.Category, item.Description, item.Quantity, item.UnitPrice, item.RefId);

        if (request.Discount > 0) invoice.ApplyDiscount(request.Discount);
        if (request.Tax > 0) invoice.ApplyTax(request.Tax);

        await invoices.AddAsync(invoice, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return await MapAsync(invoice.Id, ct);
    }

    public async Task<InvoiceDto> AddItemsAsync(Guid invoiceId, AddInvoiceItemsRequest request, CancellationToken ct = default)
    {
        var invoice = await invoices.FindWithItemsAsync(invoiceId, ct) ?? throw DomainException.NotFound("Invoice", invoiceId);
        EnsureCanBill(invoice.HospitalId);

        foreach (var item in request.Items)
            invoice.AddItem(item.Category, item.Description, item.Quantity, item.UnitPrice, item.RefId);

        invoices.Update(invoice);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(invoiceId, ct);
    }

    public async Task<InvoiceDto> IssueAsync(Guid invoiceId, CancellationToken ct = default)
    {
        var invoice = await invoices.FindWithItemsAsync(invoiceId, ct) ?? throw DomainException.NotFound("Invoice", invoiceId);
        EnsureCanBill(invoice.HospitalId);

        invoice.Issue(clock.UtcNow);
        invoices.Update(invoice);
        await unitOfWork.SaveChangesAsync(ct);

        var patient = await patients.FindAsync(invoice.PatientId, ct);
        await notifications.NotifyAsync(
            patient?.UserId, invoice.HospitalId, NotificationType.InvoiceIssued,
            "Invoice issued",
            $"Invoice {invoice.InvoiceNo} for {invoice.Total:C} has been issued and is due within 7 days.",
            "Invoice", invoice.Id.ToString(), sendEmail: true, ct: ct);

        return await MapAsync(invoiceId, ct);
    }

    public async Task<InvoiceDto> RecordPaymentAsync(Guid invoiceId, RecordPaymentRequest request, CancellationToken ct = default)
    {
        var invoice = await invoices.FindWithItemsAsync(invoiceId, ct) ?? throw DomainException.NotFound("Invoice", invoiceId);

        if (currentUser.Role is not (Role.Accountant or Role.Receptionist or Role.HospitalAdmin or Role.Patient or Role.SuperAdmin))
            throw DomainException.Forbidden("You are not allowed to record a payment.");

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != invoice.PatientId) throw DomainException.Forbidden("Patients can only pay their own invoices.");
        }
        else if (!currentUser.IsSuperAdmin && currentUser.HospitalId != invoice.HospitalId)
        {
            throw DomainException.Forbidden();
        }

        var payment = new Payment
        {
            HospitalId = invoice.HospitalId,
            InvoiceId = invoice.Id,
            Provider = request.Provider,
            Amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero),
            ProviderRef = request.Reference,
            IdempotencyKey = request.Reference is null ? null : $"manual:{request.Provider}:{request.Reference}"
        };

        if (!invoice.ApplyPayment(payment.Amount))
            throw DomainException.Validation("PAYMENT_EXCEEDS_BALANCE", $"The payment is more than the outstanding balance of {invoice.Balance:C}.");

        payment.Succeed(request.Reference, clock.UtcNow);

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            await invoices.AddAsync(invoice, ct);
            invoice.Payments.Add(payment);
            invoices.Update(invoice);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, System.Data.IsolationLevel.Serializable, ct);

        logger.LogInformation("Payment {PaymentId} of {Amount} recorded against invoice {InvoiceNo}", payment.Id, payment.Amount, invoice.InvoiceNo);

        var patient = await patients.FindAsync(invoice.PatientId, ct);
        await notifications.NotifyAsync(
            patient?.UserId, invoice.HospitalId, NotificationType.PaymentReceived,
            "Payment received",
            $"We received {payment.Amount:C} against invoice {invoice.InvoiceNo}. Balance: {invoice.Balance:C}.",
            "Invoice", invoice.Id.ToString(), sendEmail: true, sendSms: true, ct: ct);

        return await MapAsync(invoiceId, ct);
    }

    /// <summary>Used by the pharmacy when dispensing turns into a charge.</summary>
    public async Task<Guid> CreateChargeAsync(
        Guid hospitalId, Guid patientId, Guid? appointmentId, InvoiceItemCategory category,
        IReadOnlyList<(string Description, int Quantity, decimal UnitPrice, string? RefId)> lines,
        CancellationToken ct = default)
    {
        var invoice = new Invoice
        {
            HospitalId = hospitalId,
            InvoiceNo = await invoices.NextInvoiceNoAsync(hospitalId, ct),
            PatientId = patientId,
            AppointmentId = appointmentId,
            CreatedById = currentUser.UserId ?? Guid.Empty
        };

        foreach (var line in lines)
            invoice.AddItem(category, line.Description, line.Quantity, line.UnitPrice, line.RefId);

        invoice.Issue(clock.UtcNow);

        await invoices.AddAsync(invoice, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return invoice.Id;
    }

    public async Task<InvoiceDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await invoices.FindWithItemsAsync(id, ct) ?? throw DomainException.NotFound("Invoice", id);

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != invoice.PatientId) throw DomainException.Forbidden("Patients can only open their own invoices.");
        }
        else if (!currentUser.IsSuperAdmin && currentUser.HospitalId != invoice.HospitalId)
        {
            throw DomainException.Forbidden();
        }

        return await MapAsync(id, ct);
    }

    public async Task<PagedResult<InvoiceDto>> ListAsync(
        Guid hospitalId, Guid? patientId, InvoiceStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId) throw DomainException.Forbidden();

        var query = invoices.Query().Include(i => i.Items).Include(i => i.Payments).Include(i => i.Patient)
            .Where(i => i.HospitalId == hospitalId);

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            query = query.Where(i => i.PatientId == (own == null ? Guid.Empty : own.Id));
        }
        else if (patientId is not null)
        {
            query = query.Where(i => i.PatientId == patientId);
        }

        if (status is not null) query = query.Where(i => i.Status == status);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(i => i.CreatedAt)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<InvoiceDto>(rows.Select(Map).ToList(), Math.Max(page, 1), pageSize, total);
    }

    private void EnsureCanBill(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId) throw DomainException.Forbidden();
        if (currentUser.Role is not (Role.HospitalAdmin or Role.Receptionist or Role.Accountant or Role.SuperAdmin))
            throw DomainException.Forbidden("Only billing staff can change invoices.");
    }

    private async Task<InvoiceDto> MapAsync(Guid id, CancellationToken ct)
    {
        var invoice = await invoices.FindWithItemsAsync(id, ct) ?? throw DomainException.NotFound("Invoice", id);
        return Map(invoice);
    }

    private static InvoiceDto Map(Invoice invoice) => new(
        invoice.Id, invoice.InvoiceNo, invoice.PatientId, invoice.Patient?.FullName ?? string.Empty,
        invoice.Status, invoice.Subtotal, invoice.Discount, invoice.Tax, invoice.Total,
        invoice.AmountPaid, invoice.Balance, invoice.IssuedAt, invoice.DueAt,
        invoice.Items.Select(i => new InvoiceItemDto(i.Id, i.Category, i.Description, i.Quantity, i.UnitPrice, i.LineTotal)).ToList(),
        invoice.Payments.Select(p => new PaymentDto(p.Id, p.Provider, p.Amount, p.Status, p.PaidAt, p.ProviderRef)).ToList());
}
