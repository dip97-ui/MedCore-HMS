using MedCore.Api.Auth;
using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedCore.Api.Controllers;

[ApiController]
[Route("api/analytics")]
public class AnalyticsController(AnalyticsService analytics, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("summary")]
    [HasPermission(Permissions.AnalyticsRead)]
    public async Task<ActionResult<DashboardSummaryDto>> Summary([FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        Ok(await analytics.SummaryAsync(hospitalId ?? currentUser.RequireHospitalId(), ct));

    [HttpGet("overview")]
    [HasPermission(Permissions.AnalyticsRead)]
    public async Task<ActionResult<AnalyticsOverviewDto>> Overview([FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        Ok(await analytics.OverviewAsync(hospitalId ?? currentUser.RequireHospitalId(), ct));
}
