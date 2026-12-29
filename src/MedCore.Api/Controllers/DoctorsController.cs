using MedCore.Api.Auth;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api")]
public class DoctorsController(DoctorService doctors, AppointmentService appointments) : ControllerBase
{
    [HttpGet("hospitals/{hospitalId:guid}/doctors")]
    [HasPermission(Permissions.DoctorsRead)]
    public async Task<ActionResult<PagedResult<DoctorDto>>> List(
        Guid hospitalId, [FromQuery] string? specialisation, [FromQuery] Guid? departmentId,
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await doctors.ListAsync(hospitalId, specialisation, departmentId, search, page, pageSize, ct));

    [HttpPost("hospitals/{hospitalId:guid}/doctors")]
    [HasPermission(Permissions.StaffManage)]
    public async Task<ActionResult<DoctorDto>> Create(Guid hospitalId, CreateDoctorRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await doctors.CreateAsync(hospitalId, request, ct));

    [HttpGet("doctors/{id:guid}")]
    [HasPermission(Permissions.DoctorsRead)]
    public async Task<ActionResult<DoctorDto>> Get(Guid id, CancellationToken ct) => Ok(await doctors.GetAsync(id, ct));

    [HttpPatch("doctors/{id:guid}")]
    [HasPermission(Permissions.StaffManage)]
    public async Task<ActionResult<DoctorDto>> Update(Guid id, UpdateDoctorRequest request, CancellationToken ct) =>
        Ok(await doctors.UpdateAsync(id, request, ct));

    [HttpGet("doctors/{id:guid}/availability")]
    [HasPermission(Permissions.DoctorsRead)]
    public async Task<ActionResult<IReadOnlyList<AvailabilityWindowDto>>> GetAvailability(Guid id, CancellationToken ct) =>
        Ok(await doctors.GetAvailabilityAsync(id, ct));

    [HttpPut("doctors/{id:guid}/availability")]
    [HasPermission(Permissions.StaffManage)]
    public async Task<ActionResult<IReadOnlyList<AvailabilityWindowDto>>> SetAvailability(
        Guid id, SetAvailabilityRequest request, CancellationToken ct) =>
        Ok(await doctors.SetAvailabilityAsync(id, request, ct));

    [HttpGet("doctors/{id:guid}/slots")]
    [HasPermission(Permissions.AppointmentsRead)]
    public async Task<ActionResult<IReadOnlyList<SlotDto>>> Slots(Guid id, [FromQuery] DateOnly date, CancellationToken ct) =>
        Ok(await doctors.GetSlotsAsync(id, date, ct));

    [HttpGet("doctors/{id:guid}/appointments/today")]
    [HasPermission(Permissions.AppointmentsRead)]
    public async Task<ActionResult<IReadOnlyList<AppointmentDto>>> Today(Guid id, CancellationToken ct) =>
        Ok(await appointments.TodayForDoctorAsync(id, ct));
}
