namespace Babimeh.Web.Auth;

public static class StaffRedirects
{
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
