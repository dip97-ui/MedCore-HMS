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
/// Patient registration and lookup. A patient may exist without a portal
/// account (the common case at a front desk) and gain one later.
/// </summary>
public class PatientService(
    IPatientRepository patients,
    IUserRepository users,
    IAppointmentRepository appointments,
    IMedicalRecordRepository records,
    IPasswordHasher hasher,
    IOtpGenerator otpGenerator,
    IEmailSender emailSender,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    public async Task<PatientDto> CreateAsync(Guid hospitalId, CreatePatientRequest request, CancellationToken ct = default)
    {
        EnsureCanWrite(hospitalId);
        if (request.DateOfBirth > DateOnly.FromDateTime(clock.UtcNow.UtcDateTime))
            throw DomainException.Validation("INVALID_DOB", "Date of birth cannot be in the future.");

        Guid? userId = null;
        if (request.CreatePortalAccount)
        {
            if (string.IsNullOrWhiteSpace(request.Email))
                throw DomainException.Validation("EMAIL_REQUIRED", "A portal account needs an email address.");

            var email = request.Email.Trim().ToLowerInvariant();
            if (await users.EmailExistsAsync(email, ct))
                throw DomainException.Conflict("EMAIL_TAKEN", "An account with this email already exists.");

            var temporaryPassword = request.InitialPassword ?? GenerateTemporaryPassword();
            var user = new User
            {
                Email = email,
                Phone = request.Phone,
                FirstName = request.FirstName.Trim(),
                LastName = request.LastName.Trim(),
                PasswordHash = hasher.Hash(temporaryPassword),
                Role = Role.Patient,
                HospitalId = hospitalId
            };
            await users.AddAsync(user, ct);
            userId = user.Id;

            await emailSender.SendAsync(new EmailMessage(
                email,
                "Your MedCore patient portal account",
                $"<p>Hello {user.FirstName},</p><p>Your patient portal account is ready.</p><p><strong>{temporaryPassword}</strong></p>",
                $"Hello {user.FirstName},\n\nYour patient portal account is ready.\nTemporary password: {temporaryPassword}"),
                ct);
        }

        var patient = new Patient
        {
            HospitalId = hospitalId,
            UserId = userId,
            Mrn = await patients.NextMrnAsync(hospitalId, ct),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            DateOfBirth = request.DateOfBirth,
            Gender = request.Gender,
            BloodGroup = request.BloodGroup,
            Phone = request.Phone,
            Email = request.Email?.Trim().ToLowerInvariant(),
            EmergencyName = request.EmergencyName,
            EmergencyPhone = request.EmergencyPhone,
            InsuranceProvider = request.InsuranceProvider,
            InsurancePolicyNo = request.InsurancePolicyNo
        };

        await patients.AddAsync(patient, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return Map(patient);
    }

    public async Task<PagedResult<PatientDto>> ListAsync(Guid hospitalId, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        EnsureCanRead(hospitalId);

        var query = patients.Query().Where(p => p.HospitalId == hospitalId && p.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(p =>
                p.FirstName.Contains(term) || p.LastName.Contains(term) ||
                p.Mrn.Contains(term) || (p.Phone != null && p.Phone.Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<PatientDto>(rows.Select(Map).ToList(), Math.Max(page, 1), pageSize, total);
    }

    public async Task<PatientDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var patient = await patients.Query().Include(p => p.Allergies)
            .FirstOrDefaultAsync(p => p.Id == id && p.DeletedAt == null, ct)
            ?? throw DomainException.NotFound("Patient", id);

        await EnsureCanAccessPatientAsync(patient, ct);

        var visits = await appointments.Query()
            .Where(a => a.PatientId == id && a.DeletedAt == null && a.Status != AppointmentStatus.Cancelled)
            .CountAsync(ct);

        var lastVisit = await appointments.Query()
            .Where(a => a.PatientId == id && a.DeletedAt == null && a.Status == AppointmentStatus.Completed)
            .OrderByDescending(a => a.ScheduledStart)
            .Select(a => (DateTimeOffset?)a.ScheduledStart)
            .FirstOrDefaultAsync(ct);

        return new PatientDetailDto(
            Map(patient),
            patient.EmergencyName,
            patient.EmergencyPhone,
            patient.InsuranceProvider,
            patient.InsurancePolicyNo,
            patient.Allergies.OrderBy(a => a.Allergen)
                .Select(a => new AllergyDto(a.Id, a.Allergen, a.Reaction, a.Severity)).ToList(),
            visits,
            lastVisit);
    }

    public async Task<PatientDto> UpdateAsync(Guid id, UpdatePatientRequest request, CancellationToken ct = default)
    {
        var patient = await patients.FindAsync(id, ct) ?? throw DomainException.NotFound("Patient", id);
        EnsureCanWrite(patient.HospitalId);

        if (request.Phone is not null) patient.Phone = request.Phone;
        if (request.Email is not null) patient.Email = request.Email.Trim().ToLowerInvariant();
        if (request.BloodGroup is not null) patient.BloodGroup = request.BloodGroup;
        if (request.EmergencyName is not null) patient.EmergencyName = request.EmergencyName;
        if (request.EmergencyPhone is not null) patient.EmergencyPhone = request.EmergencyPhone;
        if (request.InsuranceProvider is not null) patient.InsuranceProvider = request.InsuranceProvider;
        if (request.InsurancePolicyNo is not null) patient.InsurancePolicyNo = request.InsurancePolicyNo;
        patient.UpdatedAt = clock.UtcNow;

        patients.Update(patient);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(patient);
    }

    public async Task<AllergyDto> AddAllergyAsync(Guid patientId, AddAllergyRequest request, CancellationToken ct = default)
    {
        var patient = await patients.FindAsync(patientId, ct) ?? throw DomainException.NotFound("Patient", patientId);
        EnsureCanWrite(patient.HospitalId);

        var allergy = new PatientAllergy
        {
            PatientId = patientId,
            Allergen = request.Allergen.Trim(),
            Reaction = request.Reaction,
            Severity = request.Severity
        };

        patient.Allergies.Add(allergy);
        patients.Update(patient);
        await unitOfWork.SaveChangesAsync(ct);

        return new AllergyDto(allergy.Id, allergy.Allergen, allergy.Reaction, allergy.Severity);
    }

    /// <summary>The patient id behind the signed-in patient account, if any.</summary>
    public async Task<Guid?> FindPatientIdForUserAsync(Guid userId, CancellationToken ct = default)
    {
        var patient = await patients.FindByUserIdAsync(userId, ct);
        return patient?.Id;
    }

    public async Task EnsureCanAccessPatientAsync(Patient patient, CancellationToken ct = default)
    {
        if (currentUser.IsSuperAdmin) return;
        if (currentUser.HospitalId != patient.HospitalId) throw DomainException.Forbidden();

        if (currentUser.Role == Role.Patient)
        {
            var ownPatientId = await FindPatientIdForUserAsync(currentUser.RequireUserId(), ct);
            if (ownPatientId != patient.Id)
                throw DomainException.Forbidden("Patients can only open their own records.");
        }
    }

    public async Task<Patient> RequireAsync(Guid id, CancellationToken ct = default) =>
        await patients.FindAsync(id, ct) ?? throw DomainException.NotFound("Patient", id);

    private void EnsureCanRead(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId)
            throw DomainException.Forbidden();
    }

    private void EnsureCanWrite(Guid hospitalId)
    {
        EnsureCanRead(hospitalId);
        if (currentUser.Role is not (Role.SuperAdmin or Role.HospitalAdmin or Role.Receptionist))
            throw DomainException.Forbidden("Only front desk staff can register or edit patients.");
    }

    private PatientDto Map(Patient patient) => new(
        patient.Id,
        patient.Mrn,
        patient.FullName,
        patient.DateOfBirth,
        patient.AgeYears(DateOnly.FromDateTime(clock.UtcNow.UtcDateTime)),
        patient.Gender,
        patient.BloodGroup,
        patient.Phone,
        patient.Email,
        patient.UserId is not null);

    private static string GenerateTemporaryPassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(12);
        return new string(bytes.Select(b => alphabet[b % alphabet.Length]).ToArray()) + "!7";
    }
}
