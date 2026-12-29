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
/// Non-doctor staff accounts. Doctors are created through DoctorService because
/// they need a clinical profile as well as a login.
/// </summary>
public class StaffService(
    IUserRepository users,
    IPasswordHasher hasher,
    IEmailSender emailSender,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    private static readonly Role[] ManageableRoles =
    [
        Role.HospitalAdmin, Role.Doctor, Role.Nurse, Role.Receptionist,
        Role.LabTechnician, Role.Pharmacist, Role.Accountant
    ];

    public async Task<IReadOnlyList<UserProfileDto>> ListAsync(Guid hospitalId, CancellationToken ct = default)
    {
        EnsureCanManage(hospitalId);

        var staff = await users.ListByHospitalAsync(hospitalId, ct);
        return staff.Select(u => new UserProfileDto(
            u.Id, u.Email, u.FullName, u.Role, u.HospitalId, null,
            u.EmailVerifiedAt is not null, u.PhoneVerifiedAt is not null,
            Application.Common.Permissions.For(u.Role).ToArray())).ToList();
    }

    public async Task<UserProfileDto> CreateAsync(Guid hospitalId, CreateStaffRequest request, CancellationToken ct = default)
    {
        EnsureCanManage(hospitalId);

        if (!ManageableRoles.Contains(request.Role))
            throw DomainException.Validation("ROLE_NOT_ALLOWED", $"A {request.Role} account cannot be created from here.");
        if (request.Role == Role.Doctor)
            throw DomainException.Validation("USE_DOCTOR_ENDPOINT", "Create doctors through the doctor endpoint so their clinical profile exists.");

        var email = request.Email.Trim().ToLowerInvariant();
        if (await users.EmailExistsAsync(email, ct))
            throw DomainException.Conflict("EMAIL_TAKEN", "An account with this email already exists.");

        var password = request.InitialPassword ?? GenerateTemporaryPassword();
        var user = new User
        {
            Email = email,
            Phone = request.Phone,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            PasswordHash = hasher.Hash(password),
            Role = request.Role,
            HospitalId = hospitalId
        };

        await users.AddAsync(user, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await emailSender.SendAsync(new EmailMessage(
            email,
            "Your MedCore staff account",
            $"<p>Hello {user.FirstName},</p><p>Your MedCore {request.Role} account is ready.</p><p><strong>{password}</strong></p>",
            $"Hello {user.FirstName},\n\nYour MedCore account is ready.\nTemporary password: {password}"),
            ct);

        return new UserProfileDto(
            user.Id, user.Email, user.FullName, user.Role, user.HospitalId, null,
            user.EmailVerifiedAt is not null, false,
            Application.Common.Permissions.For(user.Role).ToArray());
    }

    public async Task DeactivateAsync(Guid hospitalId, Guid userId, CancellationToken ct = default)
    {
        EnsureCanManage(hospitalId);
        if (currentUser.UserId == userId)
            throw DomainException.Validation("SELF_DEACTIVATION", "You cannot deactivate your own account.");

        var user = await users.FindAsync(userId, ct) ?? throw DomainException.NotFound("User", userId);
        if (user.HospitalId != hospitalId)
            throw DomainException.Forbidden("That account belongs to another hospital.");

        user.IsActive = false;
        user.UpdatedAt = clock.UtcNow;
        users.Update(user);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task ReactivateAsync(Guid hospitalId, Guid userId, CancellationToken ct = default)
    {
        EnsureCanManage(hospitalId);
        var user = await users.FindAsync(userId, ct) ?? throw DomainException.NotFound("User", userId);
        if (user.HospitalId != hospitalId) throw DomainException.Forbidden("That account belongs to another hospital.");

        user.IsActive = true;
        user.UpdatedAt = clock.UtcNow;
        users.Update(user);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private void EnsureCanManage(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId)
            throw DomainException.Forbidden();
        if (currentUser.Role is not (Role.SuperAdmin or Role.HospitalAdmin))
            throw DomainException.Forbidden("Only an administrator can manage staff accounts.");
    }

    private static string GenerateTemporaryPassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(12);
        return new string(bytes.Select(b => alphabet[b % alphabet.Length]).ToArray()) + "!7";
    }
}
