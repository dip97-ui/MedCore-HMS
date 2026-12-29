using MedCore.Api.Auth;
using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using MedCore.Domain;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/invoices")]
public class BillingController(BillingService billing, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost]
    [HasPermission(Permissions.BillingWrite)]
    public async Task<ActionResult<InvoiceDto>> Create(CreateInvoiceRequest request, [FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        StatusCode(StatusCodes.Status201Created, await billing.CreateAsync(hospitalId ?? currentUser.RequireHospitalId(), request, ct));

    [HttpGet]
    [HasPermission(Permissions.BillingRead)]
    public async Task<ActionResult<PagedResult<InvoiceDto>>> List(
        [FromQuery] Guid? hospitalId, [FromQuery] Guid? patientId, [FromQuery] InvoiceStatus? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await billing.ListAsync(hospitalId ?? currentUser.RequireHospitalId(), patientId, status, page, pageSize, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.BillingRead)]
    public async Task<ActionResult<InvoiceDto>> Get(Guid id, CancellationToken ct) => Ok(await billing.GetAsync(id, ct));

    [HttpPost("{id:guid}/items")]
    [HasPermission(Permissions.BillingWrite)]
    public async Task<ActionResult<InvoiceDto>> AddItems(Guid id, AddInvoiceItemsRequest request, CancellationToken ct) =>
        Ok(await billing.AddItemsAsync(id, request, ct));

    [HttpPost("{id:guid}/issue")]
    [HasPermission(Permissions.BillingWrite)]
    public async Task<ActionResult<InvoiceDto>> Issue(Guid id, CancellationToken ct) => Ok(await billing.IssueAsync(id, ct));

    [HttpPost("{id:guid}/payments")]
    [HasPermission(Permissions.PaymentsWrite)]
    public async Task<ActionResult<InvoiceDto>> RecordPayment(Guid id, RecordPaymentRequest request, CancellationToken ct) =>
        Ok(await billing.RecordPaymentAsync(id, request, ct));
}
