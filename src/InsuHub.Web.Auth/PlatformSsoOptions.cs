namespace InsuHub.Web.Auth;

/// <summary>OIDC settings for platform staff SSO. Disabled unless an authority and client are configured.</summary>
public sealed class PlatformSsoOptions
{
    public const string SectionName = "StaffSso";

    public bool Enabled { get; set; }

    public string Authority { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public string[] Scopes { get; set; } = ["openid", "profile", "email"];

    public bool RequireVerifiedEmail { get; set; } = true;

    public string[] AllowedEmailDomains { get; set; } = [];

    public string DisplayName { get; set; } = "ورود سازمانی";
}
