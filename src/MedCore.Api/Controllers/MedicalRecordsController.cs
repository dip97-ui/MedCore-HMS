using MedCore.Api.Auth;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/medical-records")]
public class MedicalRecordsController(MedicalRecordService records) : ControllerBase
{
    [HttpPost]
    [HasPermission(Permissions.EmrWrite)]
    public async Task<ActionResult<MedicalRecordDto>> Create(CreateMedicalRecordRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await records.CreateAsync(request, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.EmrRead)]
    public async Task<ActionResult<MedicalRecordDto>> Get(Guid id, CancellationToken ct) => Ok(await records.GetAsync(id, ct));

    [HttpPatch("{id:guid}")]
    [HasPermission(Permissions.EmrWrite)]
    public async Task<ActionResult<MedicalRecordDto>> Amend(Guid id, AmendMedicalRecordRequest request, CancellationToken ct) =>
        Ok(await records.AmendAsync(id, request, ct));
}
