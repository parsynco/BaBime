using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Domain.Identity;

namespace InsuHub.Web.Auth;

/// <summary>
/// tenant claim. claim tenant
/// </summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public string? TenantCode
    {
        get
        {
            var code = Principal?.FindFirstValue(StaffClaims.TenantCode);
            return string.IsNullOrWhiteSpace(code) ? null : code;
        }
    }

    public Guid? UserId
    {
        get
        {
            var value = Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public bool IsPlatformAdmin =>
        Principal?.IsInRole(StaffRoles.PlatformAdmin) == true;
}
