namespace InsuHub.Infrastructure.Identity;

public sealed class CustomerJwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "insuhub";

    public string Audience { get; set; } = "insuhub-customer";

    /// <summary>Dev-only fallback. In production set Jwt__SigningKey env/secret.</summary>
    public string SigningKey { get; set; } = "dev-only-insuhub-signing-key-change-me-32bytes-min";

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 30;
}
