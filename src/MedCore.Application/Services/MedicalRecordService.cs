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
/// Encounter notes. A record is created when a doctor opens the encounter and is
/// append-only afterwards: amendments are new values on the same record, and no
/// endpoint deletes one.
/// </summary>
public class MedicalRecordService(
    IMedicalRecordRepository records,
    IAppointmentRepository appointments,
    IDoctorRepository doctors,
    IPatientRepository patients,
    IPrescriptionRepository prescriptions,
    ILabOrderRepository labOrders,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    public async Task<MedicalRecordDto> CreateAsync(CreateMedicalRecordRequest request, CancellationToken ct = default)
    {
        var doctorId = await RequireOwnDoctorIdAsync(ct);

        var appointment = await appointments.Query()
            .Include(a => a.Patient).Include(a => a.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(a => a.Id == request.AppointmentId && a.DeletedAt == null, ct)
            ?? throw DomainException.NotFound("Appointment", request.AppointmentId);

        if (appointment.DoctorId != doctorId)
            throw DomainException.Forbidden("You can only write notes for your own appointments.");
        if (appointment.Status is AppointmentStatus.Cancelled or AppointmentStatus.NoShow)
            throw DomainException.Conflict("APPOINTMENT_CLOSED", $"A {appointment.Status} appointment has no encounter.");

        var existing = await records.FindByAppointmentAsync(appointment.Id, ct);
        if (existing is not null)
            throw DomainException.Conflict("RECORD_EXISTS", "This appointment already has a medical record.");

        if (appointment.Status == AppointmentStatus.Confirmed) appointment.Start();

        var record = new MedicalRecord
        {
            HospitalId = appointment.HospitalId,
            AppointmentId = appointment.Id,
            PatientId = appointment.PatientId,
            DoctorId = doctorId,
            ChiefComplaint = request.ChiefComplaint.Trim(),
            Symptoms = request.Symptoms,
            Diagnosis = request.Diagnosis,
            Icd10Codes = request.Icd10Codes?.ToArray() ?? [],
            TreatmentPlan = request.TreatmentPlan,
            Notes = request.Notes,
            FollowUpDate = request.FollowUpDate
        };

        if (request.Vitals is not null)
        {
            record.Vitals = Vitals.Record(
                request.Vitals.HeightCm, request.Vitals.WeightKg, request.Vitals.BpSystolic,
                request.Vitals.BpDiastolic, request.Vitals.Pulse, request.Vitals.TemperatureC,
                request.Vitals.Spo2, currentUser.RequireUserId());
        }

        await records.AddAsync(record, ct);
        appointments.Update(appointment);
        await unitOfWork.SaveChangesAsync(ct);

        return await MapAsync(record.Id, ct);
    }

    public async Task<MedicalRecordDto> AmendAsync(Guid id, AmendMedicalRecordRequest request, CancellationToken ct = default)
    {
        var record = await records.Query().Include(r => r.Doctor)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw DomainException.NotFound("Medical record", id);

        var doctorId = await RequireOwnDoctorIdAsync(ct);
        if (record.DoctorId != doctorId)
            throw DomainException.Forbidden("Only the treating doctor can amend this record.");

        record.Amend(request.Diagnosis, request.TreatmentPlan, request.Notes);
        records.Update(record);
        await unitOfWork.SaveChangesAsync(ct);

        return await MapAsync(id, ct);
    }

    public async Task<MedicalRecordDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var record = await records.Query().FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw DomainException.NotFound("Medical record", id);
        await EnsureCanReadAsync(record, ct);
        return await MapAsync(id, ct);
    }

    public async Task<IReadOnlyList<MedicalRecordDto>> ListForPatientAsync(Guid patientId, CancellationToken ct = default)
    {
        var patient = await patients.FindAsync(patientId, ct) ?? throw DomainException.NotFound("Patient", patientId);
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != patient.HospitalId)
            throw DomainException.Forbidden();

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != patientId) throw DomainException.Forbidden("Patients can only read their own records.");
        }

        var ids = await records.Query()
            .Where(r => r.PatientId == patientId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => r.Id)
            .ToListAsync(ct);

        var items = new List<MedicalRecordDto>(ids.Count);
        foreach (var id in ids) items.Add(await MapAsync(id, ct));
        return items;
    }

    private async Task EnsureCanReadAsync(MedicalRecord record, CancellationToken ct)
    {
        if (currentUser.IsSuperAdmin) return;
        if (currentUser.HospitalId != record.HospitalId) throw DomainException.Forbidden();

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != record.PatientId) throw DomainException.Forbidden("Patients can only read their own records.");
        }
    }

    private async Task<Guid> RequireOwnDoctorIdAsync(CancellationToken ct)
    {
        if (currentUser.Role != Role.Doctor) throw DomainException.Forbidden("Only a doctor can write clinical notes.");
        var doctor = await doctors.FindByUserIdAsync(currentUser.RequireUserId(), ct)
            ?? throw DomainException.Forbidden("This account has no doctor profile.");
        return doctor.Id;
    }

    private async Task<MedicalRecordDto> MapAsync(Guid id, CancellationToken ct)
    {
        var record = await records.Query()
            .Include(r => r.Patient).Include(r => r.Doctor).ThenInclude(d => d.User).Include(r => r.Vitals).ThenInclude(v => v!.RecordedBy)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw DomainException.NotFound("Medical record", id);

        var prescriptionCount = await prescriptions.Query().CountAsync(p => p.MedicalRecordId == id, ct);
        var labOrderCount = await labOrders.Query().CountAsync(l => l.MedicalRecordId == id, ct);

        return new MedicalRecordDto(
            record.Id, record.AppointmentId, record.PatientId, record.Patient.FullName,
            record.DoctorId, record.Doctor.User.FullName,
            record.ChiefComplaint, record.Symptoms, record.Diagnosis, record.Icd10Codes,
            record.TreatmentPlan, record.Notes, record.FollowUpDate, record.CreatedAt,
            record.Vitals is null ? null : new VitalsDto(
                record.Vitals.BpSystolic, record.Vitals.BpDiastolic, record.Vitals.Pulse,
                record.Vitals.TemperatureC, record.Vitals.Spo2, record.Vitals.HeightCm,
                record.Vitals.WeightKg, record.Vitals.Bmi,
                record.Vitals.RecordedBy?.FullName, record.Vitals.RecordedAt),
            prescriptionCount, labOrderCount);
    }
}
