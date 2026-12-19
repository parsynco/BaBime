using InsuHub.Domain.Identity;

namespace InsuHub.Web.Auth;

public static class StaffRedirects
{
    /// <summary>
    /// Returns the panel path a staff role should land on after login (doc 6 login routing matrix).
    /// </summary>
    public static string ForRole(string? role)
    {
        if (string.Equals(role, StaffRoles.Support, StringComparison.Ordinal)
            || string.Equals(role, StaffRoles.IssuanceExpert, StringComparison.Ordinal)
            || string.Equals(role, StaffRoles.IssuanceSupervisor, StringComparison.Ordinal))
        {
            return "/issuer";
        }

        if (string.Equals(role, StaffRoles.Seller, StringComparison.Ordinal)
            || string.Equals(role, StaffRoles.TenantFinance, StringComparison.Ordinal)
            || string.Equals(role, StaffRoles.TenantAdmin, StringComparison.Ordinal))
        {
            return "/tenant";
        }

        return "/admin";
    }

    public static string LocalOrAdmin(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !value.StartsWith('/')
            || value.StartsWith("//", StringComparison.Ordinal)
            || value.StartsWith("/\\", StringComparison.Ordinal))
        {
            return "/admin";
        }

        return value;
    }
}
