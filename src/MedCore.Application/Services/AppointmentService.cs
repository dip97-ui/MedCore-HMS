using System.Data;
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
/// The scheduling engine. Two patients racing for the same slot is resolved by
/// the database, not by the application: the appointment row carries a unique
/// slot key, so exactly one insert can win even under concurrent requests.
/// </summary>
public class AppointmentService(
    IAppointmentRepository appointments,
    IPatientRepository patients,
    IDoctorRepository doctors,
    IDepartmentRepository departments,
    IMedicalRecordRepository records,
    NotificationService notifications,
    IDbExceptionTranslator dbErrors,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    ILogger<AppointmentService> logger)
{
    public async Task<AppointmentDto> BookAsync(BookAppointmentRequest request, CancellationToken ct = default)
    {
        var hospitalId = currentUser.RequireHospitalId();

        var patient = await patients.FindAsync(request.PatientId, ct)
            ?? throw DomainException.NotFound("Patient", request.PatientId);
        if (patient.HospitalId != hospitalId)
            throw DomainException.Forbidden("That patient belongs to another hospital.");

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != patient.Id)
                throw DomainException.Forbidden("Patients can only book for themselves.");
        }

        var doctor = await doctors.FindAsync(request.DoctorId, ct)
            ?? throw DomainException.NotFound("Doctor", request.DoctorId);
        if (doctor.HospitalId != hospitalId)
            throw DomainException.Forbidden("That doctor belongs to another hospital.");
        if (!doctor.IsAcceptingPatients)
            throw DomainException.Conflict("DOCTOR_UNAVAILABLE", "This doctor is not accepting new appointments.");

        var end = request.Start.AddMinutes(30);
        if (request.DepartmentId is null && doctor.DepartmentId is not null)
            request = request with { DepartmentId = doctor.DepartmentId };

        var appointment = Appointment.Book(
            hospitalId, patient.Id, doctor.Id, request.DepartmentId,
            request.Start, end, request.Type, currentUser.RequireUserId(), request.Reason);

        if (appointment.Type != AppointmentType.Emergency)
        {
            if (await appointments.PatientHasOverlapAsync(patient.Id, appointment.ScheduledStart, appointment.ScheduledEnd, ct))
                throw DomainException.Conflict("PATIENT_DOUBLE_BOOKED", "The patient already has an appointment at that time.");
        }

        try
        {
            await unitOfWork.ExecuteInTransactionAsync(async () =>
            {
                await appointments.AddAsync(appointment, ct);
                await unitOfWork.SaveChangesAsync(ct);
                return true;
            }, IsolationLevel.Serializable, ct);
        }
        catch (Exception ex) when (dbErrors.IsUniqueViolation(ex))
        {
            logger.LogInformation("Slot race lost for doctor {DoctorId} at {Start}", doctor.Id, appointment.ScheduledStart);
            throw DomainException.Conflict("SLOT_UNAVAILABLE", "That slot was just taken by another patient. Please pick another time.");
        }

        await notifications.NotifyAsync(
            patient.UserId, hospitalId, NotificationType.AppointmentConfirmed,
            "Appointment booked",
            $"Your appointment with Dr. {doctor.User?.LastName ?? "the doctor"} is booked for {appointment.ScheduledStart:dd MMM yyyy, h:mm tt}.",
            "Appointment", appointment.Id.ToString(), ct: ct);

        return await MapAsync(await LoadAsync(appointment.Id, ct), ct);
    }

    public async Task<AppointmentDto> ChangeStatusAsync(Guid id, ChangeAppointmentStatusRequest request, CancellationToken ct = default)
    {
        var appointment = await LoadAsync(id, ct);
        EnsureCanManage(appointment);

        switch (request.Status)
        {
            case AppointmentStatus.Confirmed: appointment.Confirm(); break;
            case AppointmentStatus.InProgress: appointment.Start(); break;
            case AppointmentStatus.Completed: appointment.Complete(); break;
            case AppointmentStatus.Cancelled: appointment.Cancel(request.Reason); break;
            case AppointmentStatus.NoShow: appointment.MarkNoShow(); break;
            default:
                throw DomainException.Validation("INVALID_STATUS", $"An appointment cannot be moved to {request.Status} directly.");
        }

        appointment.UpdatedAt = clock.UtcNow;
        appointments.Update(appointment);
        await unitOfWork.SaveChangesAsync(ct);

        if (request.Status == AppointmentStatus.Cancelled)
        {
            await notifications.NotifyAsync(
                appointment.Patient.UserId, appointment.HospitalId, NotificationType.AppointmentCancelled,
                "Appointment cancelled",
                $"Your appointment on {appointment.ScheduledStart:dd MMM yyyy, h:mm tt} was cancelled. {request.Reason}".Trim(),
                "Appointment", appointment.Id.ToString(), ct: ct);
        }

        return await MapAsync(await LoadAsync(appointment.Id, ct), ct);
    }

    public async Task<AppointmentDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var appointment = await LoadAsync(id, ct);
        await EnsureCanViewAsync(appointment, ct);
        return await MapAsync(appointment, ct);
    }

    public async Task<PagedResult<AppointmentDto>> ListAsync(
        Guid hospitalId, Guid? doctorId, Guid? patientId, AppointmentStatus? status,
        DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId)
            throw DomainException.Forbidden();

        var query = appointments.Query()
            .Include(a => a.Patient).Include(a => a.Doctor).ThenInclude(d => d.User).Include(a => a.Department)
            .Where(a => a.HospitalId == hospitalId && a.DeletedAt == null);

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            query = query.Where(a => a.PatientId == (own == null ? Guid.Empty : own.Id));
        }
        else if (currentUser.Role == Role.Doctor)
        {
            var ownDoctor = await doctors.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            query = query.Where(a => a.DoctorId == (ownDoctor == null ? Guid.Empty : ownDoctor.Id));
        }

        if (doctorId is not null) query = query.Where(a => a.DoctorId == doctorId);
        if (patientId is not null) query = query.Where(a => a.PatientId == patientId);
        if (status is not null) query = query.Where(a => a.Status == status);
        if (from is not null) query = query.Where(a => a.ScheduledStart >= from);
        if (to is not null) query = query.Where(a => a.ScheduledStart < to);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(a => a.ScheduledStart)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var items = new List<AppointmentDto>(rows.Count);
        foreach (var row in rows) items.Add(await MapAsync(row, ct));

        return new PagedResult<AppointmentDto>(items, Math.Max(page, 1), pageSize, total);
    }

    public async Task<IReadOnlyList<AppointmentDto>> TodayForDoctorAsync(Guid doctorId, CancellationToken ct = default)
    {
        var doctor = await doctors.FindAsync(doctorId, ct) ?? throw DomainException.NotFound("Doctor", doctorId);
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != doctor.HospitalId)
            throw DomainException.Forbidden();

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var from = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = from.AddDays(1);

        var rows = await appointments.Query()
            .Include(a => a.Patient).Include(a => a.Doctor).ThenInclude(d => d.User).Include(a => a.Department)
            .Where(a => a.DoctorId == doctorId && a.ScheduledStart >= from && a.ScheduledStart < to && a.DeletedAt == null)
            .OrderBy(a => a.ScheduledStart)
            .ToListAsync(ct);

        var items = new List<AppointmentDto>(rows.Count);
        foreach (var row in rows) items.Add(await MapAsync(row, ct));
        return items;
    }

    private async Task<Appointment> LoadAsync(Guid id, CancellationToken ct) =>
        await appointments.Query()
            .Include(a => a.Patient).Include(a => a.Doctor).ThenInclude(d => d.User).Include(a => a.Department)
            .FirstOrDefaultAsync(a => a.Id == id && a.DeletedAt == null, ct)
        ?? throw DomainException.NotFound("Appointment", id);

    private void EnsureCanManage(Appointment appointment)
    {
        if (currentUser.IsSuperAdmin) return;
        if (currentUser.HospitalId != appointment.HospitalId) throw DomainException.Forbidden();

        switch (currentUser.Role)
        {
            case Role.HospitalAdmin:
            case Role.Receptionist:
            case Role.Nurse:
                return;
            case Role.Doctor:
                if (appointment.Doctor.UserId != currentUser.UserId)
                    throw DomainException.Forbidden("Doctors can only change their own appointments.");
                return;
            case Role.Patient:
                if (appointment.Patient.UserId != currentUser.UserId)
                    throw DomainException.Forbidden("Patients can only change their own appointments.");
                return;
            default:
                throw DomainException.Forbidden();
        }
    }

    private async Task EnsureCanViewAsync(Appointment appointment, CancellationToken ct)
    {
        if (currentUser.IsSuperAdmin) return;
        if (currentUser.HospitalId != appointment.HospitalId) throw DomainException.Forbidden();

        if (currentUser.Role == Role.Patient)
        {
            var own = await patients.FindByUserIdAsync(currentUser.RequireUserId(), ct);
            if (own?.Id != appointment.PatientId)
                throw DomainException.Forbidden("Patients can only open their own appointments.");
        }
        if (currentUser.Role == Role.Doctor && appointment.Doctor.UserId != currentUser.UserId)
            throw DomainException.Forbidden("Doctors can only open their own appointments.");
    }

    private async Task<AppointmentDto> MapAsync(Appointment appointment, CancellationToken ct)
    {
        var hasRecord = await records.FindByAppointmentAsync(appointment.Id, ct) is not null;
        var departmentName = appointment.Department?.Name;
        if (departmentName is null && appointment.DepartmentId is not null)
            departmentName = (await departments.FindAsync(appointment.DepartmentId.Value, ct))?.Name;

        return new AppointmentDto(
            appointment.Id,
            appointment.PatientId,
            appointment.Patient.FullName,
            appointment.Patient.Mrn,
            appointment.DoctorId,
            appointment.Doctor.User.FullName,
            departmentName,
            appointment.ScheduledStart,
            appointment.ScheduledEnd,
            appointment.Status,
            appointment.Type,
            appointment.Reason,
            hasRecord);
    }
}
