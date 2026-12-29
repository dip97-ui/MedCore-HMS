using MedCore.Api.Auth;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/prescriptions")]
public class PrescriptionsController(PrescriptionService prescriptions) : ControllerBase
{
    [HttpPost]
    [HasPermission(Permissions.PrescriptionsWrite)]
    public async Task<ActionResult<PrescriptionDto>> Create(CreatePrescriptionRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await prescriptions.CreateAsync(request, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.EmrRead)]
    public async Task<ActionResult<PrescriptionDto>> Get(Guid id, CancellationToken ct) => Ok(await prescriptions.GetAsync(id, ct));

    [HttpGet("{id:guid}/pdf")]
    [HasPermission(Permissions.EmrRead)]
    public async Task<IActionResult> Pdf(Guid id, CancellationToken ct)
    {
        var (content, fileName) = await prescriptions.GetPdfAsync(id, ct);
        return File(content, "application/pdf", fileName);
    }
}
