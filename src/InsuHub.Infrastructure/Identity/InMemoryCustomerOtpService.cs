using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Identity;

public sealed class InMemoryCustomerOtpService(
    IServiceScopeFactory scopeFactory,
    ISmsSender smsSender,
    IConsumptionCounter consumption,
    IQuotaGuard quota,
    CustomerJwtIssuer jwtIssuer,
    IOptions<CustomerJwtOptions> jwtOptions) : ICustomerOtpService
{
    private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan RequestWindow = TimeSpan.FromMinutes(30);
    private const int MaxRequestsPerWindow = 5;

    private readonly CustomerJwtOptions _jwtOptions = jwtOptions.Value;
    private readonly ConcurrentDictionary<string, OtpChallenge> _challenges = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> _requestWindows = new();
    private readonly ConcurrentDictionary<string, CustomerUser> _users = new();
    private readonly ConcurrentDictionary<string, CustomerRefreshToken> _refreshTokens = new();
    private readonly object _gate = new();

    public async Task<OtpRequestResult> RequestAsync(OtpRequestCommand command, CancellationToken cancellationToken = default)
    {
        var tenant = await ResolveTenantAsync(command.TenantCode, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return OtpRequestResult.Fail("TENANT_NOT_FOUND", "کارگزاری یافت نشد.");
        if (tenant.Status == TenantStatus.Suspended)
            return OtpRequestResult.Fail("TENANT_SUSPENDED", "این کارگزاری در حال حاضر فعال نیست.");
        if (!await quota.CanConsumeAsync(tenant.Code, ConsumptionKinds.Sms, cancellationToken).ConfigureAwait(false))
            return OtpRequestResult.Fail("PLAN_SMS_QUOTA_EXCEEDED", "سهمیه پیامک این کارگزاری به پایان رسیده است.");

        var phone = CustomerUser.NormalizePhone(command.PhoneNumber);
        if (!CustomerUser.IsValidIranMobile(phone))
            return OtpRequestResult.Fail("AUTH_INVALID_PHONE", "شماره موبایل معتبر نیست.");

        var purpose = string.IsNullOrWhiteSpace(command.Purpose) ? "customer_login" : command.Purpose.Trim();
        var now = DateTimeOffset.UtcNow;
        var windowKey = $"{tenant.Code}:{purpose}:{phone}";
        lock (_gate)
        {
            var queue = _requestWindows.GetOrAdd(windowKey, _ => new ConcurrentQueue<DateTimeOffset>());
            while (queue.TryPeek(out var oldest) && now - oldest > RequestWindow)
                queue.TryDequeue(out _);
            if (queue.Count >= MaxRequestsPerWindow)
                return OtpRequestResult.Fail("AUTH_OTP_RATE_LIMIT", "تعداد درخواست کد تأیید بیش از حد مجاز است. کمی بعد دوباره تلاش کنید.");
            queue.Enqueue(now);
        }

        var code = RandomNumberGenerator.GetInt32(10000, 100000).ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
        var challenge = new OtpChallenge
        {
            TenantCode = tenant.Code,
            PhoneNumber = phone,
            Purpose = purpose,
            CodeHash = HashCode(tenant.Code, phone, purpose, code),
            ExpiresAt = now.Add(OtpLifetime),
        };
        lock (_gate)
        {
            _challenges[ChallengeKey(tenant.Code, phone, purpose)] = challenge;
        }

        await smsSender.SendOtpAsync(phone, code, cancellationToken).ConfigureAwait(false);
        await consumption.RecordAsync(tenant.Code, ConsumptionKinds.Sms, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return OtpRequestResult.Ok(challenge.ExpiresAt);
    }

    public async Task<CustomerSessionResult> VerifyAsync(OtpVerifyCommand command, CancellationToken cancellationToken = default)
    {
        var tenant = await ResolveTenantAsync(command.TenantCode, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
            return CustomerSessionResult.Fail("TENANT_NOT_FOUND", "کارگزاری یافت نشد.");
        if (tenant.Status == TenantStatus.Suspended)
            return CustomerSessionResult.Fail("TENANT_SUSPENDED", "این کارگزاری در حال حاضر فعال نیست.");

        var phone = CustomerUser.NormalizePhone(command.PhoneNumber);
        if (!CustomerUser.IsValidIranMobile(phone))
            return CustomerSessionResult.Fail("AUTH_INVALID_PHONE", "شماره موبایل معتبر نیست.");

        var purpose = string.IsNullOrWhiteSpace(command.Purpose) ? "customer_login" : command.Purpose.Trim();
        var code = (command.Code ?? string.Empty).Trim();
        if (code.Length != 5 || !code.All(char.IsDigit))
            return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");

        var now = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            if (!_challenges.TryGetValue(ChallengeKey(tenant.Code, phone, purpose), out var challenge))
                return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
            if (challenge.IsConsumed)
                return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
            if (challenge.IsExpired(now))
                return CustomerSessionResult.Fail("AUTH_OTP_EXPIRED", "کد تأیید منقضی شده است.");
            if (challenge.Attempts >= challenge.MaxAttempts)
                return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "تعداد تلاش بیش از حد مجاز است.");

            challenge.Attempts++;
            if (!FixedTimeEquals(challenge.CodeHash, HashCode(tenant.Code, phone, purpose, code)))
                return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");

            challenge.ConsumedAt = now;
        }

        var user = GetOrCreateUser(tenant.Code, phone, now);
        await LinkGuestInquiriesAsync(tenant.Code, user, phone, cancellationToken).ConfigureAwait(false);
        var auth = jwtIssuer.Issue(user);
        var refreshToken = CustomerJwtIssuer.GenerateRefreshToken();
        var refresh = new CustomerRefreshToken
        {
            CustomerUserId = user.Id,
            TenantCode = tenant.Code,
            TokenHash = CustomerJwtIssuer.HashToken(refreshToken),
            ExpiresAt = now.AddDays(Math.Max(1, _jwtOptions.RefreshTokenDays)),
        };
        lock (_gate) { _refreshTokens[refresh.TokenHash] = refresh; }
        return CustomerSessionResult.Ok(auth, refreshToken, refresh.ExpiresAt);
    }

    public Task<CustomerSessionResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return Task.FromResult(CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست."));

        var now = DateTimeOffset.UtcNow;
        var hash = CustomerJwtIssuer.HashToken(refreshToken);
        lock (_gate)
        {
            if (!_refreshTokens.TryGetValue(hash, out var existing) || !existing.IsActive(now))
                return Task.FromResult(CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست."));

            if (!_users.TryGetValue(UserKey(existing.TenantCode, existing.CustomerUserId), out var user) || !user.IsActive)
                return Task.FromResult(CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست."));

            var newRefreshValue = CustomerJwtIssuer.GenerateRefreshToken();
            var newRefresh = new CustomerRefreshToken
            {
                CustomerUserId = user.Id,
                TenantCode = user.TenantCode,
                TokenHash = CustomerJwtIssuer.HashToken(newRefreshValue),
                ExpiresAt = now.AddDays(Math.Max(1, _jwtOptions.RefreshTokenDays)),
            };

            existing.RevokedAt = now;
            existing.ReplacedByTokenHash = newRefresh.TokenHash;
            _refreshTokens[newRefresh.TokenHash] = newRefresh;

            var auth = jwtIssuer.Issue(user);
            return Task.FromResult(CustomerSessionResult.Ok(auth, newRefreshValue, newRefresh.ExpiresAt));
        }
    }

    public Task RevokeRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return Task.CompletedTask;
        var hash = CustomerJwtIssuer.HashToken(refreshToken);
        lock (_gate)
        {
            if (_refreshTokens.TryGetValue(hash, out var existing) && existing.RevokedAt is null)
                existing.RevokedAt = DateTimeOffset.UtcNow;
        }
        return Task.CompletedTask;
    }


    // FR-CUST-009: guest inquiries filed with this mobile become owned once the customer logs in.
    private async Task LinkGuestInquiriesAsync(string tenantCode, CustomerUser user, string phone, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var inquiries = scope.ServiceProvider.GetRequiredService<InsuHub.Application.Inquiries.IInquiryStore>();
        var guests = await inquiries.ListGuestForMobileAsync(tenantCode, phone, cancellationToken).ConfigureAwait(false);
        foreach (var guest in guests)
        {
            guest.AssignCustomer(user.Id);
            await inquiries.SaveAsync(guest, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<Tenant?> ResolveTenantAsync(string tenantCode, CancellationToken cancellationToken)
    {
        var normalized = Tenant.NormalizeCode(tenantCode);
        if (string.IsNullOrWhiteSpace(normalized)) return null;
        using var scope = scopeFactory.CreateScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantDirectory>();
        return await tenants.FindByCodeAsync(normalized, cancellationToken).ConfigureAwait(false);
    }

    private CustomerUser GetOrCreateUser(string tenantCode, string phone, DateTimeOffset now)
    {
        lock (_gate)
        {
            var existing = _users.Values.FirstOrDefault(u =>
                string.Equals(u.TenantCode, tenantCode, StringComparison.Ordinal)
                && string.Equals(u.PhoneNumber, phone, StringComparison.Ordinal));
            if (existing is not null) { existing.LastLoginAt = now; return existing; }

            var user = new CustomerUser { TenantCode = tenantCode, PhoneNumber = phone, LastLoginAt = now };
            _users[UserKey(tenantCode, user.Id)] = user;
            return user;
        }
    }

    private static string ChallengeKey(string tenantCode, string phone, string purpose) =>
        $"{tenantCode}:{purpose}:{phone}".ToUpperInvariant();
    private static string UserKey(string tenantCode, Guid userId) => $"{tenantCode}:{userId:N}".ToUpperInvariant();
    private static string HashCode(string tenantCode, string phone, string purpose, string code) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantCode}|{phone}|{purpose}|{code}")));
    private static bool FixedTimeEquals(string left, string right)
    {
        var l = Encoding.UTF8.GetBytes(left); var r = Encoding.UTF8.GetBytes(right);
        return l.Length == r.Length && CryptographicOperations.FixedTimeEquals(l, r);
    }
}
