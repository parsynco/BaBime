namespace InsuHub.Application.Identity;

public sealed record StaffOtpChallenge(Guid UserId, string Email, string TenantCode, string CodeHash, DateTimeOffset ExpiresAt, int Attempts, int MaxAttempts = 3)
{
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;
}

public sealed record StaffOtpCreateResult(bool Succeeded, string? ChallengeId, DateTimeOffset? ExpiresAt, string? ErrorCode, string? ErrorMessage)
{
    public static StaffOtpCreateResult Ok(string challengeId, DateTimeOffset expiresAt) => new(true, challengeId, expiresAt, null, null);
    public static StaffOtpCreateResult Fail(string code, string message) => new(false, null, null, code, message);
}

public sealed record StaffOtpVerifyResult(bool Succeeded, Guid? UserId, string? ErrorCode, string? ErrorMessage)
{
    public static StaffOtpVerifyResult Ok(Guid userId) => new(true, userId, null, null);
    public static StaffOtpVerifyResult Fail(string code, string message) => new(false, null, code, message);
}

public interface IStaffDeviceOtpService
{
    Task<StaffOtpCreateResult> CreateChallengeAsync(Guid userId, string email, string? tenantCode, CancellationToken cancellationToken = default);
    Task<StaffOtpVerifyResult> VerifyAsync(string challengeId, Guid userId, string code, CancellationToken cancellationToken = default);
}
