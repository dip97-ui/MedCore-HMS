using MedCore.Api.Auth;
using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/hospitals")]
public class HospitalsController(HospitalService hospitals, DepartmentService departments, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.HospitalsManage)]
    public async Task<ActionResult<PagedResult<HospitalDto>>> List(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await hospitals.ListAsync(search, page, pageSize, ct));

    [HttpPost]
    [HasPermission(Permissions.HospitalsManage)]
    public async Task<ActionResult<HospitalDto>> Create(CreateHospitalRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await hospitals.CreateAsync(request, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    public async Task<ActionResult<HospitalDto>> Get(Guid id, CancellationToken ct) => Ok(await hospitals.GetAsync(id, ct));

    [HttpPatch("{id:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    public async Task<ActionResult<HospitalDto>> Update(Guid id, UpdateHospitalRequest request, CancellationToken ct) =>
        Ok(await hospitals.UpdateAsync(id, request, ct));

    [HttpPost("{id:guid}/verify")]
    [HasPermission(Permissions.HospitalsManage)]
    public async Task<ActionResult<HospitalDto>> Verify(Guid id, CancellationToken ct) => Ok(await hospitals.VerifyAsync(id, ct));

    [HttpPost("{id:guid}/suspend")]
    [HasPermission(Permissions.HospitalsManage)]
    public async Task<ActionResult<HospitalDto>> Suspend(Guid id, CancellationToken ct) => Ok(await hospitals.SuspendAsync(id, ct));

    [HttpGet("{hospitalId:guid}/departments")]
    [HasPermission(Permissions.DoctorsRead)]
    public async Task<ActionResult<IReadOnlyList<DepartmentDto>>> ListDepartments(
        Guid hospitalId, [FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Ok(await departments.ListAsync(hospitalId, includeInactive, ct));

    [HttpPost("{hospitalId:guid}/departments")]
    [HasPermission(Permissions.DepartmentsManage)]
    public async Task<ActionResult<DepartmentDto>> CreateDepartment(Guid hospitalId, CreateDepartmentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await departments.CreateAsync(hospitalId, request, ct));

    [HttpPatch("departments/{id:guid}")]
    [HasPermission(Permissions.DepartmentsManage)]
    public async Task<ActionResult<DepartmentDto>> UpdateDepartment(Guid id, UpdateDepartmentRequest request, CancellationToken ct) =>
        Ok(await departments.UpdateAsync(id, request, ct));
}
