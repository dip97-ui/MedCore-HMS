using System.Security.Claims;
using MedCore.Application.Abstractions;
using MedCore.Domain;
using MedCore.Domain.Exceptions;

namespace MedCore.Api.Common;

/// <summary>
/// Reads the caller from the validated JWT. Services depend on ICurrentUser, not
/// on HttpContext, which is what keeps them unit-testable.
/// </summary>
public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(
            Principal?.FindFirstValue("sub") ?? Principal?.FindFirstValue(ClaimTypes.NameIdentifier),
            out var id)
            ? id
            : null;

    public Role? Role =>
        Enum.TryParse<Role>(Principal?.FindFirstValue("role"), ignoreCase: true, out var role) ? role : null;

    public Guid? HospitalId =>
        Guid.TryParse(Principal?.FindFirstValue("hospital_id"), out var id) ? id : null;

    public string? Email => Principal?.FindFirstValue("email") ?? Principal?.FindFirstValue(ClaimTypes.Email);

    public string? FullName => Principal?.FindFirstValue("name") ?? Principal?.FindFirstValue(ClaimTypes.Name);

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => accessor.HttpContext?.Request.Headers.UserAgent.ToString();

    public string? DeviceId => Principal?.FindFirstValue("device_id");

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public bool IsSuperAdmin => Role == Domain.Role.SuperAdmin;

    public Guid RequireUserId() =>
        UserId ?? throw new DomainException("UNAUTHENTICATED", "You must be signed in.", 401);

    public Guid RequireHospitalId() =>
        HospitalId ?? throw new DomainException("NO_TENANT", "This account is not attached to a hospital.", 403);
}

public class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public DateOnly TodayFor(string timeZoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var local = TimeZoneInfo.ConvertTime(UtcNow, zone);
        return DateOnly.FromDateTime(local.DateTime);
    }
}
