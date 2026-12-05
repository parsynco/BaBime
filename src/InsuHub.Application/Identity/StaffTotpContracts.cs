using InsuHub.Domain.Identity;

namespace InsuHub.Application.Identity;

/// <summary>FR-AUTH-006: optional TOTP MFA for platform roles.</summary>
public interface IStaffTotpService
{
    string GenerateSecret();

    string BuildOtpAuthUri(StaffUser user, string secret);

    bool VerifyCode(string secret, string? code, DateTimeOffset now);

    IReadOnlyList<string> GenerateRecoveryCodes(int count = 8);

    string HashRecoveryCode(Guid userId, string code);
}
