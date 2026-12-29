using MedCore.Api.Auth;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/hospitals/{hospitalId:guid}/staff")]
public class StaffController(StaffService staff) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.StaffManage)]
    public async Task<ActionResult<IReadOnlyList<UserProfileDto>>> List(Guid hospitalId, CancellationToken ct) =>
        Ok(await staff.ListAsync(hospitalId, ct));

    [HttpPost]
    [HasPermission(Permissions.StaffManage)]
    public async Task<ActionResult<UserProfileDto>> Create(Guid hospitalId, CreateStaffRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await staff.CreateAsync(hospitalId, request, ct));

    [HttpDelete("{userId:guid}")]
    [HasPermission(Permissions.StaffManage)]
    public async Task<IActionResult> Deactivate(Guid hospitalId, Guid userId, CancellationToken ct)
    {
        await staff.DeactivateAsync(hospitalId, userId, ct);
        return Ok(new { message = "Account deactivated." });
    }

    [HttpPost("{userId:guid}/reactivate")]
    [HasPermission(Permissions.StaffManage)]
    public async Task<IActionResult> Reactivate(Guid hospitalId, Guid userId, CancellationToken ct)
    {
        await staff.ReactivateAsync(hospitalId, userId, ct);
        return Ok(new { message = "Account reactivated." });
    }
}
