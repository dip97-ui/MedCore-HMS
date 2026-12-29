using MedCore.Api.Auth;
using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/pharmacy")]
public class PharmacyController(PharmacyService pharmacy, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("medicines")]
    [HasPermission(Permissions.PharmacyRead)]
    public async Task<ActionResult<PagedResult<MedicineDto>>> List(
        [FromQuery] Guid? hospitalId, [FromQuery] string? search, [FromQuery] bool lowStockOnly = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await pharmacy.ListMedicinesAsync(hospitalId ?? currentUser.RequireHospitalId(), search, lowStockOnly, page, pageSize, ct));

    [HttpPost("medicines")]
    [HasPermission(Permissions.PharmacyWrite)]
    public async Task<ActionResult<MedicineDto>> Create(
        CreateMedicineRequest request, [FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        StatusCode(StatusCodes.Status201Created, await pharmacy.CreateMedicineAsync(hospitalId ?? currentUser.RequireHospitalId(), request, ct));

    [HttpPost("medicines/{id:guid}/batches")]
    [HasPermission(Permissions.PharmacyWrite)]
    public async Task<ActionResult<MedicineDto>> AddBatch(Guid id, AddMedicineBatchRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await pharmacy.AddBatchAsync(id, request, ct));

    [HttpPost("dispense")]
    [HasPermission(Permissions.PharmacyWrite)]
    public async Task<ActionResult<DispenseResultDto>> Dispense(DispenseRequest request, CancellationToken ct) =>
        Ok(await pharmacy.DispenseAsync(request, ct));

    [HttpGet("low-stock")]
    [HasPermission(Permissions.PharmacyRead)]
    public async Task<ActionResult<IReadOnlyList<StockAlertDto>>> LowStock([FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        Ok(await pharmacy.LowStockAsync(hospitalId ?? currentUser.RequireHospitalId(), ct));

    [HttpGet("expiring")]
    [HasPermission(Permissions.PharmacyRead)]
    public async Task<ActionResult<IReadOnlyList<StockAlertDto>>> Expiring(
        [FromQuery] int days = 30, [FromQuery] Guid? hospitalId = null, CancellationToken ct = default) =>
        Ok(await pharmacy.ExpiringAsync(hospitalId ?? currentUser.RequireHospitalId(), days, ct));
}
