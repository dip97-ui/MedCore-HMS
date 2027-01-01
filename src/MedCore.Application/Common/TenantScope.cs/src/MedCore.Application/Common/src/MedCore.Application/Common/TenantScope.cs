using MedCore.Application.Abstractions;
using MedCore.Domain.Exceptions;

namespace MedCore.Application.Common;

/// <summary>
/// The slice of the platform a request may read. A hospital user is scoped to
/// their own hospital; a platform administrator who is attached to no hospital
/// is scoped to the platform, which is a real scope and not a missing tenant.
/// Making it a type means a query can be written for both cases without either
/// inventing a hospital id or throwing.
/// </summary>
public readonly record struct TenantScope
{
    private TenantScope(Guid? hospitalId) => HospitalId = hospitalId;

    /// <summary>The hospital this request is limited to, or null for the whole platform.</summary>
    public Guid? HospitalId { get; }

    public bool IsPlatform => HospitalId is null;

    public static TenantScope Platform => default;

    public static TenantScope ForHospital(Guid hospitalId) =>
        hospitalId == Guid.Empty
            ? throw new ArgumentException("A hospital scope needs a hospital id.", nameof(hospitalId))
            : new TenantScope(hospitalId);

    /// <summary>
    /// Works out the scope of the caller, honouring an explicit hospital in the
    /// request when the caller is allowed to name one. Only a platform
    /// administrator may ask for a hospital other than their own, and only a
    /// platform administrator may read with no hospital at all: for anyone else
    /// an unattached account is still a broken account, and that stays an error.
    /// </summary>
    public static TenantScope Resolve(ICurrentUser user, Guid? requestedHospitalId = null)
    {
        if (requestedHospitalId is { } requested)
        {
            if (user.IsSuperAdmin || user.HospitalId == requested) return ForHospital(requested);
            throw DomainException.Forbidden();
        }

        if (user.HospitalId is { } own) return ForHospital(own);
        if (user.IsSuperAdmin) return Platform;

        throw new DomainException("NO_TENANT", "This account is not attached to a hospital.", 403);
    }
}
