using Babimeh.Application.Common;

namespace Babimeh.Infrastructure.Persistence;

/// <summary> design-time EF tenant.</summary>
internal sealed class DesignTenantContext : ITenantContext
{
    public bool IsAuthenticated => false;

    public string? TenantCode => null;

    public Guid? UserId => null;

    public bool IsPlatformAdmin => true;
}
