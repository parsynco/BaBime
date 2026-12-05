using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Identity;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Identity;

public sealed partial class InMemoryStaffDeviceOtpService(ILogger<InMemoryStaffDeviceOtpService> logger) : IStaffDeviceOtpService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private readonly ConcurrentDictionary<string, ChallengeState> _challenges = new();
    private readonly object _gate = new();

    public Task<StaffOtpCreateResult> CreateChallengeAsync(Guid userId, string email, string? tenantCode, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var code = RandomNumberGenerator.GetInt32(10000, 100000).ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
        var challengeId = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var state = new ChallengeState(userId, email, tenantCode ?? string.Empty, Hash(challengeId, code), now.Add(Lifetime), 0, 3);

        lock (_gate) { _challenges[challengeId] = state; }
        LogCode(logger, email, code);
        return Task.FromResult(StaffOtpCreateResult.Ok(challengeId, state.ExpiresAt));
    }

    public Task<StaffOtpVerifyResult> VerifyAsync(string challengeId, Guid userId, string code, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        code = (code ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(challengeId) || code.Length != 5 || !code.All(char.IsDigit))
            return Task.FromResult(StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است."));

        lock (_gate)
        {
            if (!_challenges.TryGetValue(challengeId, out var state) || state.UserId != userId)
                return Task.FromResult(StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است."));
            if (state.ExpiresAt <= now)
                return Task.FromResult(StaffOtpVerifyResult.Fail("AUTH_OTP_EXPIRED", "کد تأیید منقضی شده است."));
            if (state.Attempts >= state.MaxAttempts)
                return Task.FromResult(StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "تعداد تلاش بیش از حد مجاز است."));

            state.Attempts++;
            if (!FixedEquals(state.CodeHash, Hash(challengeId, code)))
                return Task.FromResult(StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است."));

            _challenges.TryRemove(challengeId, out _);
            return Task.FromResult(StaffOtpVerifyResult.Ok(userId));
        }
    }

    private static string Hash(string challengeId, string code) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($"{challengeId}|{code}")));

    private static bool FixedEquals(string a, string b)
    {
        var ba = Encoding.UTF8.GetBytes(a); var bb = Encoding.UTF8.GetBytes(b);
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }

    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Mock staff device OTP for {Email}: {Code}")]
    private static partial void LogCode(ILogger logger, string email, string code);

    private sealed class ChallengeState(Guid userId, string email, string tenantCode, string codeHash, DateTimeOffset expiresAt, int attempts, int maxAttempts)
    {
        public Guid UserId { get; } = userId;
        public string Email { get; } = email;
        public string TenantCode { get; } = tenantCode;
        public string CodeHash { get; } = codeHash;
        public DateTimeOffset ExpiresAt { get; } = expiresAt;
        public int Attempts { get; set; } = attempts;
        public int MaxAttempts { get; } = maxAttempts;
    }
}
