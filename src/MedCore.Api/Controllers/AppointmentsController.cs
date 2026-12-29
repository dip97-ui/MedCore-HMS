using MedCore.Api.Auth;
using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using MedCore.Domain;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/appointments")]
public class AppointmentsController(AppointmentService appointments, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost]
    [HasPermission(Permissions.AppointmentsWrite)]
    public async Task<ActionResult<AppointmentDto>> Book(BookAppointmentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await appointments.BookAsync(request, ct));

    [HttpGet]
    [HasPermission(Permissions.AppointmentsRead)]
    public async Task<ActionResult<PagedResult<AppointmentDto>>> List(
        [FromQuery] Guid? hospitalId, [FromQuery] Guid? doctorId, [FromQuery] Guid? patientId,
        [FromQuery] AppointmentStatus? status, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var tenant = hospitalId ?? currentUser.RequireHospitalId();
        return Ok(await appointments.ListAsync(tenant, doctorId, patientId, status, from, to, page, pageSize, ct));
    }

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.AppointmentsRead)]
    public async Task<ActionResult<AppointmentDto>> Get(Guid id, CancellationToken ct) => Ok(await appointments.GetAsync(id, ct));

    [HttpPatch("{id:guid}/status")]
    [HasPermission(Permissions.AppointmentsWrite)]
    public async Task<ActionResult<AppointmentDto>> ChangeStatus(Guid id, ChangeAppointmentStatusRequest request, CancellationToken ct) =>
        Ok(await appointments.ChangeStatusAsync(id, request, ct));
}
