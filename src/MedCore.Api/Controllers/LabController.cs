using MedCore.Api.Auth;
using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using MedCore.Domain;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/lab")]
public class LabController(LabService lab, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("tests")]
    [HasPermission(Permissions.LabRead)]
    public async Task<ActionResult<IReadOnlyList<LabTestDto>>> Tests(
        [FromQuery] string? search, [FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        Ok(await lab.ListTestsAsync(hospitalId ?? currentUser.RequireHospitalId(), search, ct));

    [HttpPost("orders")]
    [HasPermission(Permissions.EmrWrite)]
    public async Task<ActionResult<LabOrderDto>> CreateOrder(CreateLabOrderRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await lab.CreateOrderAsync(request, ct));

    [HttpGet("orders")]
    [HasPermission(Permissions.LabRead)]
    public async Task<ActionResult<PagedResult<LabOrderDto>>> List(
        [FromQuery] LabOrderStatus? status, [FromQuery] Guid? patientId, [FromQuery] Guid? hospitalId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await lab.ListAsync(hospitalId ?? currentUser.RequireHospitalId(), status, patientId, page, pageSize, ct));

    [HttpGet("orders/{id:guid}")]
    [HasPermission(Permissions.LabRead)]
    public async Task<ActionResult<LabOrderDto>> Get(Guid id, CancellationToken ct) => Ok(await lab.GetAsync(id, ct));

    [HttpPost("orders/{id:guid}/collect")]
    [HasPermission(Permissions.LabWrite)]
    public async Task<ActionResult<LabOrderDto>> Collect(Guid id, CancellationToken ct) => Ok(await lab.CollectSampleAsync(id, ct));

    [HttpPost("orders/{id:guid}/results")]
    [HasPermission(Permissions.LabWrite)]
    public async Task<ActionResult<LabOrderDto>> RecordResult(Guid id, RecordLabResultRequest request, CancellationToken ct) =>
        Ok(await lab.RecordResultAsync(id, request, ct));

    [HttpPost("orders/{id:guid}/ready")]
    [HasPermission(Permissions.LabWrite)]
    public async Task<ActionResult<LabOrderDto>> Ready(Guid id, CancellationToken ct) => Ok(await lab.MarkReadyAsync(id, ct));

    [HttpPost("orders/{id:guid}/approve")]
    [HasPermission(Permissions.LabApprove)]
    public async Task<ActionResult<LabOrderDto>> Approve(Guid id, CancellationToken ct) => Ok(await lab.ApproveAsync(id, ct));
}
