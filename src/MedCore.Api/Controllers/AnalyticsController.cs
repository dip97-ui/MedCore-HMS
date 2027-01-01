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
    /// <summary>
    /// Today's figures for the caller's scope: their hospital, or the whole
    /// platform for a super administrator who belongs to no hospital.
    /// </summary>
    [HttpGet("summary")]
    [HasPermission(Permissions.AnalyticsRead)]
    public async Task<ActionResult<DashboardSummaryDto>> Summary([FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        Ok(await analytics.SummaryAsync(TenantScope.Resolve(currentUser, hospitalId), ct));

    /// <summary>
    /// The dashboard: totals, the last seven days, department load, and the
    /// per-hospital rows a platform administrator's view is built from.
    /// </summary>
    [HttpGet("overview")]
    [HasPermission(Permissions.AnalyticsRead)]
    public async Task<ActionResult<AnalyticsOverviewDto>> Overview([FromQuery] Guid? hospitalId, CancellationToken ct = default) =>
        Ok(await analytics.OverviewAsync(TenantScope.Resolve(currentUser, hospitalId), ct));
}
