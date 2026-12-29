using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain.Entities;
using MedCore.Domain.Exceptions;
using MedCore.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Application.Services;

public class DepartmentService(
    IDepartmentRepository departments,
    IDoctorRepository doctors,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    public async Task<DepartmentDto> CreateAsync(Guid hospitalId, CreateDepartmentRequest request, CancellationToken ct = default)
    {
        EnsureCanManage(hospitalId);

        var code = request.Code.Trim().ToUpperInvariant();
        if (await departments.CodeExistsAsync(hospitalId, code, ct))
            throw DomainException.Conflict("CODE_TAKEN", $"Department code {code} already exists in this hospital.");

        var department = new Department
        {
            HospitalId = hospitalId,
            Name = request.Name.Trim(),
            Code = code,
            Description = request.Description
        };

        await departments.AddAsync(department, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new DepartmentDto(department.Id, department.Name, department.Code, department.Description, department.IsActive, 0);
    }

    public async Task<IReadOnlyList<DepartmentDto>> ListAsync(Guid hospitalId, bool includeInactive, CancellationToken ct = default)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId)
            throw DomainException.Forbidden();

        var query = departments.Query().Where(d => d.HospitalId == hospitalId && d.DeletedAt == null);
        if (!includeInactive) query = query.Where(d => d.IsActive);

        var rows = await query.OrderBy(d => d.Name).ToListAsync(ct);
        var doctorCounts = await doctors.Query()
            .Where(d => d.HospitalId == hospitalId && d.DeletedAt == null && d.DepartmentId != null)
            .GroupBy(d => d.DepartmentId!.Value)
            .Select(g => new { DepartmentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DepartmentId, x => x.Count, ct);

        return rows.Select(d => new DepartmentDto(
            d.Id, d.Name, d.Code, d.Description, d.IsActive,
            doctorCounts.GetValueOrDefault(d.Id))).ToList();
    }

    public async Task<DepartmentDto> UpdateAsync(Guid id, UpdateDepartmentRequest request, CancellationToken ct = default)
    {
        var department = await departments.FindAsync(id, ct) ?? throw DomainException.NotFound("Department", id);
        EnsureCanManage(department.HospitalId);

        if (!string.IsNullOrWhiteSpace(request.Name)) department.Name = request.Name.Trim();
        if (request.Description is not null) department.Description = request.Description;
        if (request.IsActive is not null) department.IsActive = request.IsActive.Value;

        departments.Update(department);
        await unitOfWork.SaveChangesAsync(ct);

        var doctorCount = await doctors.Query().CountAsync(d => d.DepartmentId == id && d.DeletedAt == null, ct);
        return new DepartmentDto(department.Id, department.Name, department.Code, department.Description, department.IsActive, doctorCount);
    }

    private void EnsureCanManage(Guid hospitalId)
    {
        if (!currentUser.IsSuperAdmin && currentUser.HospitalId != hospitalId)
            throw DomainException.Forbidden("You can only manage departments inside your own hospital.");
        if (currentUser.Role is not (Domain.Role.SuperAdmin or Domain.Role.HospitalAdmin))
            throw DomainException.Forbidden("Only an administrator can manage departments.");
    }
}
