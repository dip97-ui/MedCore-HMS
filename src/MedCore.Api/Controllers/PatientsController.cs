using MedCore.Api.Auth;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api")]
public class PatientsController(PatientService patients, MedicalRecordService records) : ControllerBase
{
    [HttpGet("hospitals/{hospitalId:guid}/patients")]
    [HasPermission(Permissions.PatientsRead)]
    public async Task<ActionResult<PagedResult<PatientDto>>> List(
        Guid hospitalId, [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Ok(await patients.ListAsync(hospitalId, search, page, pageSize, ct));

    [HttpPost("hospitals/{hospitalId:guid}/patients")]
    [HasPermission(Permissions.PatientsWrite)]
    public async Task<ActionResult<PatientDto>> Create(Guid hospitalId, CreatePatientRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await patients.CreateAsync(hospitalId, request, ct));

    [HttpGet("patients/{id:guid}")]
    [HasPermission(Permissions.PatientsRead)]
    public async Task<ActionResult<PatientDetailDto>> Get(Guid id, CancellationToken ct) => Ok(await patients.GetAsync(id, ct));

    [HttpPatch("patients/{id:guid}")]
    [HasPermission(Permissions.PatientsWrite)]
    public async Task<ActionResult<PatientDto>> Update(Guid id, UpdatePatientRequest request, CancellationToken ct) =>
        Ok(await patients.UpdateAsync(id, request, ct));

    [HttpPost("patients/{id:guid}/allergies")]
    [HasPermission(Permissions.EmrWrite)]
    public async Task<ActionResult<AllergyDto>> AddAllergy(Guid id, AddAllergyRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await patients.AddAllergyAsync(id, request, ct));

    [HttpGet("patients/{id:guid}/medical-records")]
    [HasPermission(Permissions.EmrRead)]
    public async Task<ActionResult<IReadOnlyList<MedicalRecordDto>>> Records(Guid id, CancellationToken ct) =>
        Ok(await records.ListForPatientAsync(id, ct));
}
