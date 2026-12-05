namespace InsuHub.Web.Auth;

/// <summary>
/// Platform MFA policy. TOTP is optional for support accounts but mandatory for platform admins
/// unless this is explicitly disabled for a controlled test or break-glass environment.
/// </summary>
public sealed class StaffMfaOptions
{
    public const string SectionName = "StaffMfa";

    public bool RequirePlatformAdminTotp { get; set; } = true;
}
