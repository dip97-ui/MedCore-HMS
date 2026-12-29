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
/// Stock and dispensing. Expired batches are never dispensed and dispensing is
/// FIFO, so the batch closest to expiry leaves the shelf first.
/// </summary>
public class PharmacyService(
    IMedicineRepository medicines,
    IPrescriptionRepository prescriptions,
    IPatientRepository patients,
    BillingService billing,
    NotificationService notifications,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    ILogger<PharmacyService> logger)
{
    public async Task<MedicineDto> CreateMedicineAsync(Guid hospitalId, CreateMedicineRequest request, CancellationToken ct = default)
    {
        EnsurePharmacyWrite(hospitalId);

        var medicine = new Medicine
        {
            HospitalId = hospitalId,
            Name = request.Name.Trim(),
            GenericName = request.GenericName,
            Form = request.Form,
            Strength = request.Strength.Trim(),
            Unit = string.IsNullOrWhiteSpace(request.Unit) ? "unit" : request.Unit.Trim(),
            ReorderLevel = request.ReorderLevel,
            UnitPrice = request.UnitPrice
        };

        await medicines.AddAsync(medicine, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(medicine, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
    }

    public async Task<PagedResult<MedicineDto>> ListMedicinesAsync(
        Guid hospitalId, string? search, bool lowStockOnly, int page, int pageSize, CancellationToken ct = default)
    {
        EnsurePharmacyRead(hospitalId);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        var query = medicines.Query().Include(m => m.Batches).Where(m => m.HospitalId == hospitalId && m.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(m => m.Name.Contains(term) || (m.GenericName != null && m.GenericName.Contains(term)));
        }

        var rows = await query.OrderBy(m => m.Name).ToListAsync(ct);
        if (lowStockOnly) rows = rows.Where(m => m.IsLowStock).ToList();

        var total = rows.Count;
        var items = rows.Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize)
            .Select(m => Map(m, today)).ToList();

        return new PagedResult<MedicineDto>(items, Math.Max(page, 1), pageSize, total);
    }

    public async Task<MedicineDto> AddBatchAsync(Guid medicineId, AddMedicineBatchRequest request, CancellationToken ct = default)
    {
        var medicine = await medicines.FindWithBatchesAsync(medicineId, ct)
            ?? throw DomainException.NotFound("Medicine", medicineId);
        EnsurePharmacyWrite(medicine.HospitalId);

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (request.ExpiryDate <= today)
            throw DomainException.Validation("BATCH_EXPIRED", "A batch that is already expired cannot be received into stock.");
        if (medicine.Batches.Any(b => b.BatchNo.Equals(request.BatchNo, StringComparison.OrdinalIgnoreCase)))
            throw DomainException.Conflict("BATCH_EXISTS", $"Batch {request.BatchNo} already exists for this medicine.");

        medicine.Batches.Add(new MedicineBatch
        {
            MedicineId = medicine.Id,
            BatchNo = request.BatchNo.Trim(),
            ManufacturedOn = request.ManufacturedOn,
            ExpiryDate = request.ExpiryDate,
            Quantity = request.Quantity,
            UnitCost = request.UnitCost,
            Mrp = request.Mrp
        });

        medicines.Update(medicine);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(medicine, today);
    }

    public async Task<DispenseResultDto> DispenseAsync(DispenseRequest request, CancellationToken ct = default)
    {
        var prescription = await prescriptions.Query()
            .Include(p => p.Items).Include(p => p.Patient)
            .FirstOrDefaultAsync(p => p.Id == request.PrescriptionId, ct)
            ?? throw DomainException.NotFound("Prescription", request.PrescriptionId);

        EnsurePharmacyWrite(prescription.HospitalId);

        if (prescription.Status is PrescriptionStatus.Cancelled or PrescriptionStatus.Dispensed)
            throw DomainException.Conflict("PRESCRIPTION_CLOSED", $"This prescription is {prescription.Status}.");

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var warnings = new List<string>();
        var charges = new List<(string Description, int Quantity, decimal UnitPrice, string? RefId)>();

        var requested = request.Items is { Count: > 0 }
            ? request.Items
            : prescription.Items.Select(i => new DispenseItemRequest(i.Id, i.Quantity - i.DispensedQuantity)).ToList();

        await unitOfWork.ExecuteInTransactionAsync(async () =>
        {
            foreach (var line in requested)
            {
                var item = prescription.Items.FirstOrDefault(i => i.Id == line.PrescriptionItemId)
                    ?? throw DomainException.NotFound("Prescription item", line.PrescriptionItemId);

                var quantity = Math.Min(line.Quantity, item.Quantity - item.DispensedQuantity);
                if (quantity <= 0) continue;

                if (item.MedicineId is null)
                {
                    warnings.Add($"{item.MedicineName} is not stocked by this pharmacy; dispense it externally.");
                    continue;
                }

                var medicine = await medicines.FindWithBatchesAsync(item.MedicineId.Value, ct)
                    ?? throw DomainException.NotFound("Medicine", item.MedicineId.Value);

                var consumed = medicine.Dispense(quantity, today);
                var unitPrice = medicine.UnitPrice > 0 ? medicine.UnitPrice : consumed[0].Batch.Mrp;
                charges.Add(($"{medicine.Name} {medicine.Strength}", quantity, unitPrice, item.Id.ToString()));

                item.DispensedQuantity += quantity;
                medicines.Update(medicine);
            }

            prescription.RefreshDispenseStatus();
            prescriptions.Update(prescription);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, System.Data.IsolationLevel.Serializable, ct);

        Guid? invoiceId = null;
        var charged = charges.Sum(c => c.Quantity * c.UnitPrice);
        if (charges.Count > 0)
        {
            invoiceId = await billing.CreateChargeAsync(
                prescription.HospitalId, prescription.PatientId, null,
                InvoiceItemCategory.Pharmacy, charges, ct);
        }

        logger.LogInformation("Dispensed prescription {PrescriptionId}: {Lines} line(s), charged {Amount}", prescription.Id, charges.Count, charged);

        await notifications.NotifyAsync(
            prescription.Patient.UserId, prescription.HospitalId, NotificationType.PrescriptionReady,
            "Medicines dispensed",
            $"Your medicines are ready. Amount charged: {charged:C}.",
            "Prescription", prescription.Id.ToString(), ct: ct);

        return new DispenseResultDto(prescription.Id, prescription.Status, charged, invoiceId, warnings);
    }

    public async Task<IReadOnlyList<StockAlertDto>> LowStockAsync(Guid hospitalId, CancellationToken ct = default)
    {
        EnsurePharmacyRead(hospitalId);
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

        var rows = await medicines.Query().Include(m => m.Batches)
            .Where(m => m.HospitalId == hospitalId && m.IsActive).ToListAsync(ct);

        return rows.Where(m => m.IsLowStock).OrderBy(m => m.TotalQuantity)
            .Select(m => new StockAlertDto(
                m.Id, m.Name, m.TotalQuantity, m.ReorderLevel,
                m.Batches.Where(b => !b.Quarantined && b.Quantity > 0).Min(b => (DateOnly?)b.ExpiryDate),
                m.Batches.Where(b => !b.Quarantined && b.Quantity > 0 && b.ExpiryDate >= today).Min(b => b.ExpiryDate.DayNumber - today.DayNumber)))
            .ToList();
    }

    /// <summary>Nightly safety job: batches that expire inside the window.</summary>
    public async Task<IReadOnlyList<StockAlertDto>> ExpiringAsync(Guid hospitalId, int days, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var cutoff = today.AddDays(days);

        var rows = await medicines.Query().Include(m => m.Batches)
            .Where(m => m.HospitalId == hospitalId && m.IsActive).ToListAsync(ct);

        return rows.Select(m =>
            {
                var nearest = m.Batches.Where(b => !b.Quarantined && b.Quantity > 0 && b.ExpiryDate <= cutoff)
                    .OrderBy(b => b.ExpiryDate).FirstOrDefault();
                return (Medicine: m, Batch: nearest);
            })
            .Where(x => x.Batch is not null)
            .OrderBy(x => x.Batch!.ExpiryDate)
            .Select(x => new StockAlertDto(
                x.Medicine.Id, x.Medicine.Name, x.Medicine.TotalQuantity, x.Medicine.ReorderLevel,
                x.Batch!.ExpiryDate, x.Batch.ExpiryDate.DayNumber - today.DayNumber))
            .ToList();
    }

    public async Task QuarantineExpiredAsync(Guid hospitalId, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var batches = await medicines.ListExpiringBeforeAsync(hospitalId, today.AddDays(1), ct);

        foreach (var batch in batches.Where(b => !b.Quarantined && b.ExpiryDate <= today))
        {
            batch.Quarantine();
            logger.LogWarning("Quarantined expired batch {BatchNo} of medicine {MedicineId}", batch.BatchNo, batch.MedicineId);
        }

        await unitOfWork.SaveChangesAsync(ct);
    }

    private void EnsurePharmacyRead(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId) throw DomainException.Forbidden();
        if (currentUser.Role is not (Role.Pharmacist or Role.Doctor or Role.HospitalAdmin or Role.SuperAdmin))
            throw DomainException.Forbidden("You are not allowed to read pharmacy stock.");
    }

    private void EnsurePharmacyWrite(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId) throw DomainException.Forbidden();
        if (currentUser.Role is not (Role.Pharmacist or Role.HospitalAdmin or Role.SuperAdmin))
            throw DomainException.Forbidden("Only pharmacy staff can change stock.");
    }

    private static MedicineDto Map(Medicine medicine, DateOnly today) => new(
        medicine.Id, medicine.Name, medicine.GenericName, medicine.Form, medicine.Strength, medicine.Unit,
        medicine.ReorderLevel, medicine.UnitPrice, medicine.TotalQuantity, medicine.IsLowStock,
        medicine.Batches.Where(b => !b.Quarantined && b.Quantity > 0).Min(b => (DateOnly?)b.ExpiryDate));
}
