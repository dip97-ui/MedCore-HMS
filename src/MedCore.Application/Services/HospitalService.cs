using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using MedCore.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedCore.Application.Services;

/// <summary>
/// Hospital onboarding and the tenant directory. A hospital is created together
/// with its first administrator so a tenant is never left without an owner.
/// </summary>
public class HospitalService(
    IHospitalRepository hospitals,
    IUserRepository users,
    IDepartmentRepository departments,
    IDoctorRepository doctors,
    IPasswordHasher hasher,
    IOtpGenerator otpGenerator,
    IEmailSender emailSender,
    IClock clock,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    ILogger<HospitalService> logger)
{
    public async Task<HospitalDto> CreateAsync(CreateHospitalRequest request, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin)
            throw DomainException.Forbidden("Only a platform administrator can onboard a hospital.");

        var slug = request.Slug.Trim().ToLowerInvariant();
        if (await hospitals.SlugExistsAsync(slug, ct))
            throw DomainException.Conflict("SLUG_TAKEN", "That hospital slug is already in use.");

        var email = request.AdminEmail.Trim().ToLowerInvariant();
        if (await users.EmailExistsAsync(email, ct))
            throw DomainException.Conflict("EMAIL_TAKEN", "An account with the administrator email already exists.");

        var hospital = new Hospital
        {
            Name = request.Name.Trim(),
            Slug = slug,
            Email = request.Email.Trim().ToLowerInvariant(),
            Phone = request.Phone.Trim(),
            RegistrationNo = request.RegistrationNo,
            Status = HospitalStatus.Pending,
            Address = request.Address is null ? null : MapAddress(request.Address)
        };

        await hospitals.AddAsync(hospital, ct);

        var admin = new User
        {
            Email = email,
            FirstName = request.AdminFirstName.Trim(),
            LastName = request.AdminLastName.Trim(),
            PasswordHash = hasher.Hash(request.AdminPassword),
            Role = Role.HospitalAdmin,
            HospitalId = hospital.Id
        };
        await users.AddAsync(admin, ct);

        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Onboarded hospital {HospitalId} ({Slug}) with admin {AdminId}", hospital.Id, slug, admin.Id);

        // Verification code is sent after the tenant exists, so a failed email
        // never leaves a half-created tenant behind.
        await emailSender.SendAsync(new EmailMessage(
            admin.Email,
            "Your MedCore administrator account",
            $"<p>Hello {admin.FirstName},</p><p>{hospital.Name} has been created on MedCore. " +
            $"Your administrator account is ready. Sign in and complete email verification.</p>",
            $"Hello {admin.FirstName},\n\n{hospital.Name} has been created on MedCore. Your administrator account is ready."),
            ct);

        return await MapAsync(hospital, ct);
    }

    public async Task<PagedResult<HospitalDto>> ListAsync(string? search, int page, int pageSize, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin)
            throw DomainException.Forbidden("Only a platform administrator can list every hospital.");

        var query = hospitals.Query().Where(h => h.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(h => h.Name.Contains(term) || h.Slug.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderBy(h => h.Name)
            .Skip((Math.Max(page, 1) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = new List<HospitalDto>(rows.Count);
        foreach (var row in rows) items.Add(await MapAsync(row, ct));

        return new PagedResult<HospitalDto>(items, Math.Max(page, 1), pageSize, total);
    }

    public async Task<HospitalDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        EnsureCanRead(id);
        var hospital = await hospitals.FindAsync(id, ct) ?? throw DomainException.NotFound("Hospital", id);
        return await MapAsync(hospital, ct);
    }

    public async Task<HospitalDto> VerifyAsync(Guid id, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin)
            throw DomainException.Forbidden("Only a platform administrator can verify a hospital.");

        var hospital = await hospitals.FindAsync(id, ct) ?? throw DomainException.NotFound("Hospital", id);
        if (hospital.Status == HospitalStatus.Verified) return await MapAsync(hospital, ct);

        hospital.Status = HospitalStatus.Verified;
        hospital.VerifiedAt = clock.UtcNow;
        hospitals.Update(hospital);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(hospital, ct);
    }

    public async Task<HospitalDto> SuspendAsync(Guid id, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin)
            throw DomainException.Forbidden("Only a platform administrator can suspend a hospital.");

        var hospital = await hospitals.FindAsync(id, ct) ?? throw DomainException.NotFound("Hospital", id);
        hospital.Status = HospitalStatus.Suspended;
        hospitals.Update(hospital);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(hospital, ct);
    }

    public async Task<HospitalDto> UpdateAsync(Guid id, UpdateHospitalRequest request, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != id)
            throw DomainException.Forbidden("You can only edit your own hospital.");

        var hospital = await hospitals.FindAsync(id, ct) ?? throw DomainException.NotFound("Hospital", id);

        if (!string.IsNullOrWhiteSpace(request.Name)) hospital.Name = request.Name.Trim();
        if (!string.IsNullOrWhiteSpace(request.Email)) hospital.Email = request.Email.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(request.Phone)) hospital.Phone = request.Phone.Trim();
        if (request.Address is not null) hospital.Address = MapAddress(request.Address);

        hospitals.Update(hospital);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(hospital, ct);
    }

    public async Task<Hospital> RequireVerifiedHospitalAsync(Guid id, CancellationToken ct = default)
    {
        var hospital = await hospitals.FindAsync(id, ct) ?? throw DomainException.NotFound("Hospital", id);
        if (hospital.Status == HospitalStatus.Suspended)
            throw DomainException.Forbidden("This hospital account is suspended.");
        return hospital;
    }

    private void EnsureCanRead(Guid id)
    {
        if (currentUser.IsSuperAdmin) return;
        if (currentUser.HospitalId != id) throw DomainException.Forbidden();
    }

    private async Task<HospitalDto> MapAsync(Hospital hospital, CancellationToken ct)
    {
        var departmentCount = await departments.Query().CountAsync(d => d.HospitalId == hospital.Id && d.DeletedAt == null, ct);
        var doctorCount = await doctors.Query().CountAsync(d => d.HospitalId == hospital.Id && d.DeletedAt == null, ct);

        return new HospitalDto(
            hospital.Id,
            hospital.Name,
            hospital.Slug,
            hospital.Email,
            hospital.Phone,
            hospital.Status,
            hospital.RegistrationNo,
            hospital.VerifiedAt,
            hospital.Address is null ? null : new AddressDto(
                hospital.Address.Line1, hospital.Address.Line2, hospital.Address.City,
                hospital.Address.State, hospital.Address.PostalCode, hospital.Address.Country),
            departmentCount,
            doctorCount);
    }

    private static Address MapAddress(AddressDto dto) => new()
    {
        Line1 = dto.Line1.Trim(),
        Line2 = dto.Line2,
        City = dto.City.Trim(),
        State = dto.State.Trim(),
        PostalCode = dto.PostalCode.Trim(),
        Country = string.IsNullOrWhiteSpace(dto.Country) ? "IN" : dto.Country.Trim()
    };
}
