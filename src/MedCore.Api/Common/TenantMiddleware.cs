using MedCore.Infrastructure.Persistence;

namespace MedCore.Api.Common;

/// <summary>
/// Applies the caller's tenant to the DbContext for the rest of the request.
/// The query filters do the enforcement; this is where they get their value.
/// </summary>
public class TenantMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, MedCoreDbContext db)
    {
        var hospitalClaim = context.User.FindFirst("hospital_id")?.Value;
        var roleClaim = context.User.FindFirst("role")?.Value;

        if (Guid.TryParse(hospitalClaim, out var hospitalId)) db.TenantId = hospitalId;
        db.BypassTenantFilter = string.Equals(roleClaim, "SuperAdmin", StringComparison.OrdinalIgnoreCase);

        await next(context);
    }
}
