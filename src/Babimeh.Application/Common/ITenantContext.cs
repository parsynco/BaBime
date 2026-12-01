namespace Babimeh.Application.Common;

/// <summary>
/// Tenant context for current request; built from authenticated user claims.
/// For public or design-time requests, TenantCode is empty and IsPlatformAdmin is false.
/// </summary>
public interface ITenantContext
{
    bool IsAuthenticated { get; }

    string? TenantCode { get; }

    Guid? UserId { get; }

    bool IsPlatformAdmin { get; }
}
