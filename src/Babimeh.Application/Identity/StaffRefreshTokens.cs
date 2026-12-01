using Babimeh.Domain.Identity;

namespace Babimeh.Application.Identity;

public sealed class StaffRefreshTokenOptions
{
    public const string SectionName = "StaffRefresh";

    /// <summary>Lifetime of each rotated refresh token.</summary>
    public int LifetimeDays { get; set; } = 30;

    /// <summary>Hard cap for one login family even with continuous rotation.</summary>
    public int AbsoluteLifetimeDays { get; set; } = 90;
}

public sealed record StaffRefreshTokenIssue(string Token, DateTimeOffset ExpiresAt);

public sealed record StaffRefreshRotationResult(
    bool Succeeded,
    StaffUser? User,
    string? Token,
    DateTimeOffset? ExpiresAt,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static StaffRefreshRotationResult Ok(StaffUser user, StaffRefreshTokenIssue issue) =>
        new(true, user, issue.Token, issue.ExpiresAt, null, null);

    public static StaffRefreshRotationResult Fail(string code, string message) =>
        new(false, null, null, null, code, message);
}

/// <summary>
/// Rotating staff refresh tokens (FR-AUTH-003). Old tokens become invalid immediately after a
/// successful rotation; replaying a rotated token revokes the whole token family.
/// </summary>
public interface IStaffRefreshTokenService
{
    Task<StaffRefreshTokenIssue> IssueAsync(
        StaffUser user,
        CancellationToken cancellationToken = default);

    Task<StaffRefreshRotationResult> RotateAsync(
        string token,
        CancellationToken cancellationToken = default);

    /// <summary>Revokes the supplied token and every token in its rotation family.</summary>
    Task RevokeAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>Revokes every refresh token of a user after suspension or deletion.</summary>
    Task RevokeAllForUserAsync(Guid userId, CancellationToken cancellationToken = default);
}
