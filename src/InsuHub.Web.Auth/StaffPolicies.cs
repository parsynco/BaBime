using InsuHub.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace InsuHub.Web.Auth;

public static class StaffPolicies
{
    public const string PlatformAdmin = "platform-admin";

    public const string TenantAdmin = "tenant-admin";

    public const string AuditReader = "audit-reader";

    public const string Expert = "expert";

    public const string Seller = "seller";

    public const string Finance = "finance";

    public const string Support = "support";

    public const string IssuerPanel = "issuer-panel";

    public const string TenantPanel = "tenant-panel";

    public const string PlatformSupportRead = "platform-support-read";

    public static void Configure(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.AddPolicy(
            PlatformAdmin,
            policy => policy.RequireRole(StaffRoles.PlatformAdmin));
        options.AddPolicy(
            TenantAdmin,
            policy => policy.RequireRole(StaffRoles.TenantAdmin, StaffRoles.PlatformAdmin));
        options.AddPolicy(
            AuditReader,
            policy => policy.RequireRole(StaffRoles.TenantAdmin, StaffRoles.PlatformAdmin));
        options.AddPolicy(
            Expert,
            policy => policy.RequireRole(
                StaffRoles.IssuanceExpert,
                StaffRoles.IssuanceSupervisor,
                StaffRoles.TenantAdmin,
                StaffRoles.PlatformAdmin));

        options.AddPolicy(
            Seller,
            policy => policy.RequireRole(
                StaffRoles.Seller,
                StaffRoles.TenantAdmin,
                StaffRoles.PlatformAdmin));
        options.AddPolicy(
            Finance,
            policy => policy.RequireRole(
                StaffRoles.TenantFinance,
                StaffRoles.TenantAdmin,
                StaffRoles.PlatformAdmin));
        options.AddPolicy(
            Support,
            policy => policy.RequireRole(
                StaffRoles.Support,
                StaffRoles.PlatformSupport,
                StaffRoles.IssuanceExpert,
                StaffRoles.TenantAdmin,
                StaffRoles.PlatformAdmin));
        options.AddPolicy(
            IssuerPanel,
            policy => policy.RequireRole(
                StaffRoles.Support,
                StaffRoles.IssuanceExpert,
                StaffRoles.IssuanceSupervisor,
                StaffRoles.TenantAdmin,
                StaffRoles.PlatformAdmin));
        options.AddPolicy(
            TenantPanel,
            policy => policy.RequireRole(
                StaffRoles.Seller,
                StaffRoles.TenantFinance,
                StaffRoles.TenantAdmin,
                StaffRoles.PlatformAdmin));
        options.AddPolicy(
            PlatformSupportRead,
            policy => policy.RequireRole(StaffRoles.PlatformSupport, StaffRoles.PlatformAdmin));
    }
}
