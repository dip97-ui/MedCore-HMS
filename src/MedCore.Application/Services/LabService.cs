using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Application.Services;

/// <summary>
/// Laboratory workflow: a doctor orders tests, a technician collects and enters
/// results, and a second technician approves the report. The approver must be a
/// different person than the one who entered the values.
/// </summary>
public class LabService(
    ILabOrderRepository labOrders,
    ILabResultRepository labResults,
    ILabTestRepository labTests,
    IPatientRepository patients,
    IDoctorRepository doctors,
    IMedicalRecordRepository records,
    NotificationService notifications,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    public async Task<LabOrderDto> CreateOrderAsync(CreateLabOrderRequest request, CancellationToken ct = default)
    {
        if (currentUser.Role != Role.Doctor) throw DomainException.Forbidden("Only a doctor can order lab tests.");
        var doctorId = (await doctors.FindByUserIdAsync(currentUser.RequireUserId(), ct))?.Id
            ?? throw DomainException.Forbidden("This account has no doctor profile.");

        var patient = await patients.FindAsync(request.PatientId, ct) ?? throw DomainException.NotFound("Patient", request.PatientId);
        var hospitalId = currentUser.RequireHospitalId();
        if (patient.HospitalId != hospitalId) throw DomainException.Forbidden("That patient belongs to another hospital.");

        if (request.MedicalRecordId is not null)
        {
            var record = await records.FindAsync(request.MedicalRecordId.Value, ct)
                ?? throw DomainException.NotFound("Medical record", request.MedicalRecordId.Value);
            if (record.DoctorId != doctorId)
                throw DomainException.Forbidden("You can only order tests against your own encounter.");
        }

        var codes = request.TestCodes.Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList();
        var tests = await labTests.Query()
            .Where(t => (t.HospitalId == null || t.HospitalId == hospitalId) && codes.Contains(t.Code) && t.IsActive)
            .ToListAsync(ct);

        var missing = codes.Except(tests.Select(t => t.Code)).ToList();
        if (missing.Count > 0)
            throw DomainException.Validation("UNKNOWN_TEST", $"Unknown lab test code(s): {string.Join(", ", missing)}.");

        var order = new LabOrder
        {
            HospitalId = hospitalId,
            MedicalRecordId = request.MedicalRecordId,
            PatientId = patient.Id,
            DoctorId = doctorId,
            Priority = request.Priority,
            Notes = request.Notes
        };

        foreach (var test in tests)
            order.Items.Add(new LabOrderItem { LabOrderId = order.Id, LabTestId = test.Id });

        await labOrders.AddAsync(order, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await notifications.NotifyRoleAsync(
            hospitalId, Role.LabTechnician, NotificationType.LabReportReady,
            "New lab order",
            $"{tests.Count} test(s) ordered for {patient.FullName} ({patient.Mrn}).",
            "LabOrder", order.Id.ToString(), ct);

        return await MapAsync(order.Id, ct);
    }

    public async Task<LabOrderDto> CollectSampleAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        EnsureLabAccess(order.HospitalId);

        order.CollectSample();
        labOrders.Update(order);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(id, ct);
    }

    public async Task<LabOrderDto> RecordResultAsync(Guid id, RecordLabResultRequest request, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        EnsureLabAccess(order.HospitalId);

        if (order.Status == LabOrderStatus.Approved)
            throw DomainException.Conflict("ORDER_APPROVED", "An approved report is read-only.");

        var item = order.Items.FirstOrDefault(i => i.Id == request.LabOrderItemId)
            ?? throw DomainException.NotFound("Lab order item", request.LabOrderItemId);

        order.StartProcessing();

        var existing = order.Results.FirstOrDefault(r => r.LabOrderItemId == item.Id);
        if (existing is not null)
        {
            existing.Value = request.Value.Trim();
            existing.Unit = request.Unit ?? existing.Unit;
            existing.Notes = request.Notes;
            existing.Flag = request.Flag ?? Domain.Rules.LabFlagEvaluator.Evaluate(existing.Value, existing.ReferenceLow, existing.ReferenceHigh);
            existing.EnteredAt = clock.UtcNow;
        }
        else
        {
            var result = LabResult.Record(item, request.Value, currentUser.RequireUserId(), request.Unit, notes: request.Notes, flag: request.Flag);
            // Added through its own repository: an entity discovered only through a
            // navigation is treated as existing, and its INSERT would become an
            // UPDATE of a row that is not there.
            await labResults.AddAsync(result, ct);
        }

        item.Status = LabOrderStatus.Processing;
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(id, ct);
    }

    public async Task<LabOrderDto> MarkReadyAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        EnsureLabAccess(order.HospitalId);

        order.MarkResultReady();
        labOrders.Update(order);
        await unitOfWork.SaveChangesAsync(ct);

        var patient = await patients.FindAsync(order.PatientId, ct);
        await notifications.NotifyRoleAsync(
            order.HospitalId, Role.Doctor, NotificationType.LabReportReady,
            "Lab report ready for approval",
            $"Results for {patient?.FullName ?? "a patient"} are ready and waiting for approval.",
            "LabOrder", order.Id.ToString(), ct);

        return await MapAsync(id, ct);
    }

    public async Task<LabOrderDto> ApproveAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        EnsureLabAccess(order.HospitalId);

        var approverId = currentUser.RequireUserId();
        if (order.Results.Any(r => r.EnteredById == approverId) && currentUser.Role != Role.HospitalAdmin)
            throw DomainException.Forbidden("A different technician must approve results entered by you.");

        order.Approve(approverId);
        foreach (var result in order.Results)
        {
            result.ApprovedById = approverId;
            result.ApprovedAt = clock.UtcNow;
        }
        foreach (var item in order.Items) item.Status = LabOrderStatus.Approved;

        labOrders.Update(order);
        await unitOfWork.SaveChangesAsync(ct);

        var patient = await patients.FindAsync(order.PatientId, ct);
        await notifications.NotifyAsync(
            patient?.UserId, order.HospitalId, NotificationType.LabReportReady,
            "Lab report available",
            "Your lab report has been approved and is now visible in your portal.",
            "LabOrder", order.Id.ToString(), sendEmail: true, ct: ct);

        return await MapAsync(id, ct);
    }

    public async Task<LabOrderDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != order.PatientId) throw DomainException.Forbidden("Patients can only open their own reports.");
            if (order.Status != LabOrderStatus.Approved)
                throw DomainException.Forbidden("This report is not approved yet.");
        }
        else if (!currentUser.IsSuperAdmin && currentUser.HospitalId != order.HospitalId)
        {
            throw DomainException.Forbidden();
        }

        return await MapAsync(id, ct);
    }

    public async Task<PagedResult<LabOrderDto>> ListAsync(
        Guid hospitalId, LabOrderStatus? status, Guid? patientId, int page, int pageSize, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId) throw DomainException.Forbidden();

        var query = labOrders.Query().Where(o => o.HospitalId == hospitalId);
        if (status is not null) query = query.Where(o => o.Status == status);
        if (patientId is not null) query = query.Where(o => o.PatientId == patientId);

        var total = await query.CountAsync(ct);
        var ids = await query.OrderByDescending(o => o.OrderedAt)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).Select(o => o.Id).ToListAsync(ct);

        var items = new List<LabOrderDto>(ids.Count);
        foreach (var id in ids) items.Add(await MapAsync(id, ct));
        return new PagedResult<LabOrderDto>(items, Math.Max(page, 1), pageSize, total);
    }

    public async Task<IReadOnlyList<LabTestDto>> ListTestsAsync(Guid hospitalId, string? search, CancellationToken ct = default)
    {
        var query = labTests.Query().Where(t => t.HospitalId == null || t.HospitalId == hospitalId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(t => t.Name.Contains(term) || t.Code.Contains(term));
        }

        var rows = await query.OrderBy(t => t.Name).Take(200).ToListAsync(ct);
        return rows.Select(t => new LabTestDto(t.Id, t.Code, t.Name, t.Category, t.Unit, t.ReferenceLow, t.ReferenceHigh, t.Price)).ToList();
    }

    private async Task<LabOrder> LoadAsync(Guid id, CancellationToken ct) =>
        await labOrders.FindWithResultsAsync(id, ct) ?? throw DomainException.NotFound("Lab order", id);

    private void EnsureLabAccess(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId) throw DomainException.Forbidden();
        if (currentUser.Role is not (Role.LabTechnician or Role.HospitalAdmin or Role.SuperAdmin))
            throw DomainException.Forbidden("Only laboratory staff can work on lab orders.");
    }

    private async Task<LabOrderDto> MapAsync(Guid id, CancellationToken ct)
    {
        var order = await labOrders.Query()
            .Include(o => o.Patient).Include(o => o.Doctor).ThenInclude(d => d.User)
            .Include(o => o.Items).ThenInclude(i => i.LabTest)
            .Include(o => o.Results)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw DomainException.NotFound("Lab order", id);

        return new LabOrderDto(
            order.Id, order.PatientId, order.Patient.FullName, order.Doctor.User.FullName,
            order.Status, order.Priority, order.OrderedAt, order.ApprovedAt,
            order.Items.Select(i => new LabOrderItemDto(i.Id, i.LabTest.Code, i.LabTest.Name, i.Status)).ToList(),
            order.Results.Select(r =>
            {
                var test = order.Items.FirstOrDefault(i => i.Id == r.LabOrderItemId)?.LabTest;
                return new LabResultDto(r.Id, test?.Name ?? string.Empty, test?.Code ?? string.Empty,
                    r.Value, r.Unit, r.ReferenceLow, r.ReferenceHigh, r.Flag, r.Notes, r.EnteredAt);
            }).ToList());
    }
}
