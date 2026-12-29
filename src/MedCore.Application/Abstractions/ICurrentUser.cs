using MedCore.Domain;

namespace MedCore.Application.Abstractions;

/// <summary>
/// The caller of the current request, resolved once by the API layer. Services
/// never read HttpContext, which keeps them testable without a web host.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    Role? Role { get; }
    Guid? HospitalId { get; }
    string? Email { get; }
    string? FullName { get; }
    string? IpAddress { get; }
    string? UserAgent { get; }
    string? DeviceId { get; }
    bool IsAuthenticated { get; }
    bool IsSuperAdmin { get; }

    Guid RequireUserId();
    Guid RequireHospitalId();
}
