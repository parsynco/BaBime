namespace Babimeh.Application.Identity;

/// <summary>
/// Single-use staff password reset link sent by email (FR-AUTH-004).
/// Tokens are stored only as SHA-256 hashes and expire after the configured lifetime.
/// </summary>
public interface IStaffPasswordResetService
{
    Task RequestAsync(string email, CancellationToken cancellationToken = default);

    Task<PasswordResetResult> ConfirmAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default);
}

public sealed record PasswordResetResult(bool Succeeded, string? ErrorCode, string? ErrorMessage)
{
    public static PasswordResetResult Ok() => new(true, null, null);

    public static PasswordResetResult Fail(string code, string message) => new(false, code, message);
}

public sealed class StaffPasswordResetOptions
{
    public const string SectionName = "StaffPasswordReset";

    public int LifetimeMinutes { get; set; } = 30;

    public TimeSpan Lifetime => TimeSpan.FromMinutes(Math.Clamp(LifetimeMinutes, 5, 240));
}
