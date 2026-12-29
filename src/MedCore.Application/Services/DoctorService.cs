using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using MedCore.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Application.Services;

public class DoctorService(
    IDoctorRepository doctors,
    IUserRepository users,
    IHospitalRepository hospitals,
    IDepartmentRepository departments,
    IAppointmentRepository appointments,
    IPasswordHasher hasher,
    IOtpGenerator otpGenerator,
    IEmailSender emailSender,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    public async Task<DoctorDto> CreateAsync(Guid hospitalId, CreateDoctorRequest request, CancellationToken ct = default)
    {
        EnsureCanManage(hospitalId);

        var email = request.Email.Trim().ToLowerInvariant();
        if (await users.EmailExistsAsync(email, ct))
            throw DomainException.Conflict("EMAIL_TAKEN", "An account with this email already exists.");
        if (await doctors.LicenseExistsAsync(request.LicenseNo.Trim(), ct))
            throw DomainException.Conflict("LICENSE_TAKEN", "A doctor with this licence number already exists.");

        if (request.DepartmentId is not null)
        {
            var department = await departments.FindAsync(request.DepartmentId.Value, ct)
                ?? throw DomainException.NotFound("Department", request.DepartmentId.Value);
            if (department.HospitalId != hospitalId)
                throw DomainException.Forbidden("That department belongs to another hospital.");
        }

        var temporaryPassword = request.InitialPassword ?? GenerateTemporaryPassword();

        var user = new User
        {
            Email = email,
            Phone = request.Phone,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PasswordHash = hasher.Hash(temporaryPassword),
            Role = Role.Doctor,
            HospitalId = hospitalId,
            EmailVerifiedAt = null
        };
        await users.AddAsync(user, ct);

        var doctor = new Doctor
        {
            UserId = user.Id,
            HospitalId = hospitalId,
            DepartmentId = request.DepartmentId,
            Specialisation = request.Specialisation.Trim(),
            LicenseNo = request.LicenseNo.Trim(),
            Qualification = request.Qualification.Trim(),
            ExperienceYears = Math.Max(0, request.ExperienceYears),
            ConsultationFee = Math.Max(0, request.ConsultationFee),
            Bio = request.Bio
        };
        await doctors.AddAsync(doctor, ct);
        await unitOfWork.SaveChangesAsync(ct);

        var code = otpGenerator.CreateCode();
        await emailSender.SendAsync(new EmailMessage(
            user.Email,
            "Your MedCore doctor account",
            $"<p>Hello Dr. {user.LastName},</p><p>Your MedCore account is ready. Sign in with the temporary password below and change it after your first login.</p>" +
            $"<p><strong>{temporaryPassword}</strong></p>",
            $"Hello Dr. {user.LastName},\n\nYour MedCore account is ready.\nTemporary password: {temporaryPassword}\n"),
            ct);

        return Map(doctor, user, null);
    }

    public async Task<PagedResult<DoctorDto>> ListAsync(
        Guid hospitalId, string? specialisation, Guid? departmentId, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId)
            throw DomainException.Forbidden();

        var query = doctors.Query().Include(d => d.User).Include(d => d.Department)
            .Where(d => d.HospitalId == hospitalId && d.DeletedAt == null);

        if (!string.IsNullOrWhiteSpace(specialisation))
            query = query.Where(d => d.Specialisation.Contains(specialisation.Trim()));
        if (departmentId is not null)
            query = query.Where(d => d.DepartmentId == departmentId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(d => d.User.FirstName.Contains(term) || d.User.LastName.Contains(term) || d.LicenseNo.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(d => d.User.LastName).ThenBy(d => d.User.FirstName)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<DoctorDto>(
            rows.Select(d => Map(d, d.User, d.Department?.Name)).ToList(), Math.Max(page, 1), pageSize, total);
    }

    public async Task<DoctorDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var doctor = await doctors.Query().Include(d => d.User).Include(d => d.Department)
            .FirstOrDefaultAsync(d => d.Id == id && d.DeletedAt == null, ct)
            ?? throw DomainException.NotFound("Doctor", id);

        EnsureCanRead(doctor.HospitalId);
        return Map(doctor, doctor.User, doctor.Department?.Name);
    }

    public async Task<DoctorDto> UpdateAsync(Guid id, UpdateDoctorRequest request, CancellationToken ct = default)
    {
        var doctor = await doctors.Query().Include(d => d.User).Include(d => d.Department)
            .FirstOrDefaultAsync(d => d.Id == id && d.DeletedAt == null, ct)
            ?? throw DomainException.NotFound("Doctor", id);

        EnsureCanManage(doctor.HospitalId);

        if (request.DepartmentId is not null) doctor.DepartmentId = request.DepartmentId;
        if (!string.IsNullOrWhiteSpace(request.Specialisation)) doctor.Specialisation = request.Specialisation.Trim();
        if (!string.IsNullOrWhiteSpace(request.Qualification)) doctor.Qualification = request.Qualification.Trim();
        if (request.ExperienceYears is not null) doctor.ExperienceYears = Math.Max(0, request.ExperienceYears.Value);
        if (request.ConsultationFee is not null) doctor.ConsultationFee = Math.Max(0, request.ConsultationFee.Value);
        if (request.Bio is not null) doctor.Bio = request.Bio;
        if (request.IsAcceptingPatients is not null) doctor.IsAcceptingPatients = request.IsAcceptingPatients.Value;

        doctors.Update(doctor);
        await unitOfWork.SaveChangesAsync(ct);

        var departmentName = doctor.DepartmentId is null
            ? null
            : (await departments.FindAsync(doctor.DepartmentId.Value, ct))?.Name;

        return Map(doctor, doctor.User, departmentName);
    }

    public async Task<IReadOnlyList<AvailabilityWindowDto>> SetAvailabilityAsync(
        Guid doctorId, SetAvailabilityRequest request, CancellationToken ct = default)
    {
        var doctor = await doctors.FindWithAvailabilityAsync(doctorId, ct)
            ?? throw DomainException.NotFound("Doctor", doctorId);
        EnsureCanManage(doctor.HospitalId);

        foreach (var window in request.Windows)
        {
            if (window.DayOfWeek is < 0 or > 6)
                throw DomainException.Validation("INVALID_DAY", "Day of week must be between 0 (Sunday) and 6 (Saturday).");
            if (window.StartMinute is < 0 or > 1439 || window.EndMinute is < 1 or > 1440 || window.EndMinute <= window.StartMinute)
                throw DomainException.Validation("INVALID_WINDOW", "The availability window start and end are not valid.");
            if (window.SlotMinutes is < 5 or > 240)
                throw DomainException.Validation("INVALID_SLOT", "Slot length must be between 5 and 240 minutes.");
        }

        doctor.Availability.Clear();
        foreach (var window in request.Windows)
        {
            doctor.Availability.Add(new DoctorAvailability
            {
                DoctorId = doctor.Id,
                DayOfWeek = window.DayOfWeek,
                StartMinute = window.StartMinute,
                EndMinute = window.EndMinute,
                SlotMinutes = window.SlotMinutes
            });
        }

        doctors.Update(doctor);
        await unitOfWork.SaveChangesAsync(ct);

        return doctor.Availability
            .OrderBy(a => a.DayOfWeek).ThenBy(a => a.StartMinute)
            .Select(a => new AvailabilityWindowDto(a.DayOfWeek, a.StartMinute, a.EndMinute, a.SlotMinutes))
            .ToList();
    }

    public async Task<IReadOnlyList<AvailabilityWindowDto>> GetAvailabilityAsync(Guid doctorId, CancellationToken ct = default)
    {
        var doctor = await doctors.FindWithAvailabilityAsync(doctorId, ct)
            ?? throw DomainException.NotFound("Doctor", doctorId);
        EnsureCanRead(doctor.HospitalId);

        return doctor.Availability
            .OrderBy(a => a.DayOfWeek).ThenBy(a => a.StartMinute)
            .Select(a => new AvailabilityWindowDto(a.DayOfWeek, a.StartMinute, a.EndMinute, a.SlotMinutes))
            .ToList();
    }

    /// <summary>
    /// Concrete bookable slots for one day, with the doctor's existing
    /// appointments already marked unavailable.
    /// </summary>
    public async Task<IReadOnlyList<SlotDto>> GetSlotsAsync(Guid doctorId, DateOnly date, CancellationToken ct = default)
    {
        var doctor = await doctors.FindWithAvailabilityAsync(doctorId, ct)
            ?? throw DomainException.NotFound("Doctor", doctorId);
        EnsureCanRead(doctor.HospitalId);

        var hospital = await hospitals.FindAsync(doctor.HospitalId, ct)
            ?? throw DomainException.NotFound("Hospital", doctor.HospitalId);

        var tz = TimeZoneInfo.FindSystemTimeZoneById(hospital.Timezone);
        var offset = tz.GetUtcOffset(clock.UtcNow);
        var dayStartUtc = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), offset).ToUniversalTime();
        var dayEndUtc = dayStartUtc.AddDays(1);

        var booked = await appointments.ListForDoctorOnDayAsync(doctorId, dayStartUtc, dayEndUtc, ct);
        var bookedStarts = booked
            .Where(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed or AppointmentStatus.InProgress)
            .Select(a => a.ScheduledStart.UtcDateTime)
            .ToHashSet();

        return SlotGenerator.ForDay(doctor.Availability, date, offset)
            .Select(slot => new SlotDto(slot.Start, slot.End, !bookedStarts.Contains(slot.Start.UtcDateTime)))
            .ToList();
    }

    public async Task<Guid> RequireDoctorIdForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var doctor = await doctors.FindByUserIdAsync(userId, ct);
        if (doctor is null) throw DomainException.Forbidden("This account is not linked to a doctor profile.");
        return doctor.Id;
    }

    private void EnsureCanRead(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId)
            throw DomainException.Forbidden();
    }

    private void EnsureCanManage(Guid hospitalId)
    {
        EnsureCanRead(hospitalId);
        if (currentUser.Role is not (Role.SuperAdmin or Role.HospitalAdmin))
            throw DomainException.Forbidden("Only an administrator can manage doctors.");
    }

    private static DoctorDto Map(Doctor doctor, User user, string? departmentName) => new(
        doctor.Id, doctor.UserId, user.FullName, user.Email, user.Phone, departmentName, doctor.DepartmentId,
        doctor.Specialisation, doctor.LicenseNo, doctor.Qualification, doctor.ExperienceYears,
        doctor.ConsultationFee, doctor.IsAcceptingPatients);

    private static string GenerateTemporaryPassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(12);
        var chars = bytes.Select(b => alphabet[b % alphabet.Length]).ToArray();
        return new string(chars) + "!7";
    }
}
