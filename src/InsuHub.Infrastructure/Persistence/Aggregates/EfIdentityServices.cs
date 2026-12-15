using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using InsuHub.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

/// <summary>
/// Durable customer OTP, customer profile and refresh-token service.
/// Rate-limit windows, challenges and sessions survive restarts and work across instances.
/// </summary>
public sealed class EfCustomerOtpService(
    IAggregateRepository repository,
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

    public async Task<OtpRequestResult> RequestAsync(
        OtpRequestCommand command,
        CancellationToken cancellationToken = default)
    {
        var tenant = await ResolveTenantAsync(command.TenantCode, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return OtpRequestResult.Fail("TENANT_NOT_FOUND", "کارگزاری یافت نشد.");
        }

        if (tenant.Status == TenantStatus.Suspended)
        {
            return OtpRequestResult.Fail("TENANT_SUSPENDED", "این کارگزاری در حال حاضر فعال نیست.");
        }

        if (!await quota.CanConsumeAsync(tenant.Code, ConsumptionKinds.Sms, cancellationToken).ConfigureAwait(false))
        {
            return OtpRequestResult.Fail("PLAN_SMS_QUOTA_EXCEEDED", "سهمیه پیامک این کارگزاری به پایان رسیده است.");
        }

        var phone = CustomerUser.NormalizePhone(command.PhoneNumber);
        if (!CustomerUser.IsValidIranMobile(phone))
        {
            return OtpRequestResult.Fail("AUTH_INVALID_PHONE", "شماره موبایل معتبر نیست.");
        }

        var purpose = string.IsNullOrWhiteSpace(command.Purpose) ? "customer_login" : command.Purpose.Trim();
        var now = DateTimeOffset.UtcNow;
        var windowId = AggregateMappings.StableId($"otp-window|{tenant.Code}|{purpose}|{phone}");

        var windowRecord = await repository
            .FindByNaturalKeyAsync(tenant.Code, AggregateRecordTypes.CustomerOtpWindow, null, $"{phone}|{purpose}", cancellationToken)
            .ConfigureAwait(false);

        var window = windowRecord is null
            ? new OtpRequestWindowState { TenantCode = tenant.Code, PhoneNumber = phone, Purpose = purpose }
            : AggregateMappings.ToOtpWindow(windowRecord);

        window.Requests.RemoveAll(at => now - at > RequestWindow);
        if (window.Requests.Count >= MaxRequestsPerWindow)
        {
            return OtpRequestResult.Fail(
                "AUTH_OTP_RATE_LIMIT",
                "تعداد درخواست کد تأیید بیش از حد مجاز است. کمی بعد دوباره تلاش کنید.");
        }

        window.Requests.Add(now);
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(window, windowId), cancellationToken)
            .ConfigureAwait(false);

        var code = RandomNumberGenerator
            .GetInt32(10000, 100000)
            .ToString("D5", System.Globalization.CultureInfo.InvariantCulture);

        var challenge = new CustomerOtpState
        {
            TenantCode = tenant.Code,
            PhoneNumber = phone,
            Purpose = purpose,
            CodeHash = HashCode(tenant.Code, phone, purpose, code),
            ExpiresAt = now.Add(OtpLifetime),
            CreatedAt = now,
        };

        await repository
            .UpsertAsync(
                AggregateMappings.ToRecord(challenge, AggregateMappings.StableId($"otp|{tenant.Code}|{purpose}|{phone}")),
                cancellationToken)
            .ConfigureAwait(false);

        await smsSender.SendOtpAsync(phone, code, cancellationToken).ConfigureAwait(false);
        await consumption.RecordAsync(tenant.Code, ConsumptionKinds.Sms, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return OtpRequestResult.Ok(challenge.ExpiresAt);
    }

    public async Task<CustomerSessionResult> VerifyAsync(
        OtpVerifyCommand command,
        CancellationToken cancellationToken = default)
    {
        var tenant = await ResolveTenantAsync(command.TenantCode, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return CustomerSessionResult.Fail("TENANT_NOT_FOUND", "کارگزاری یافت نشد.");
        }

        if (tenant.Status == TenantStatus.Suspended)
        {
            return CustomerSessionResult.Fail("TENANT_SUSPENDED", "این کارگزاری در حال حاضر فعال نیست.");
        }

        var phone = CustomerUser.NormalizePhone(command.PhoneNumber);
        if (!CustomerUser.IsValidIranMobile(phone))
        {
            return CustomerSessionResult.Fail("AUTH_INVALID_PHONE", "شماره موبایل معتبر نیست.");
        }

        var purpose = string.IsNullOrWhiteSpace(command.Purpose) ? "customer_login" : command.Purpose.Trim();
        var code = (command.Code ?? string.Empty).Trim();
        if (code.Length != 5 || !code.All(char.IsDigit))
        {
            return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        var now = DateTimeOffset.UtcNow;
        var challengeRecord = await repository
            .FindByNaturalKeyAsync(tenant.Code, AggregateRecordTypes.CustomerOtp, null, $"{phone}|{purpose}", cancellationToken)
            .ConfigureAwait(false);

        if (challengeRecord is null)
        {
            return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        var challenge = AggregateMappings.ToCustomerOtp(challengeRecord);
        if (challenge.ConsumedAt is not null)
        {
            return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        if (challenge.ExpiresAt <= now)
        {
            return CustomerSessionResult.Fail("AUTH_OTP_EXPIRED", "کد تأیید منقضی شده است.");
        }

        if (challenge.Attempts >= challenge.MaxAttempts)
        {
            return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "تعداد تلاش بیش از حد مجاز است.");
        }

        challenge.Attempts++;
        if (!FixedTimeEquals(challenge.CodeHash, HashCode(tenant.Code, phone, purpose, code)))
        {
            await repository
                .UpsertAsync(AggregateMappings.ToRecord(challenge, challengeRecord.RecordId), cancellationToken)
                .ConfigureAwait(false);
            return CustomerSessionResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        challenge.ConsumedAt = now;
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(challenge, challengeRecord.RecordId), cancellationToken)
            .ConfigureAwait(false);

        var user = await GetOrCreateUserAsync(tenant.Code, phone, now, cancellationToken).ConfigureAwait(false);
        await LinkGuestInquiriesAsync(tenant.Code, user, phone, cancellationToken).ConfigureAwait(false);
        var auth = jwtIssuer.Issue(user);
        var refreshToken = CustomerJwtIssuer.GenerateRefreshToken();
        var refresh = new RefreshTokenState
        {
            Id = Guid.NewGuid(),
            CustomerUserId = user.Id,
            TenantCode = tenant.Code,
            TokenHash = CustomerJwtIssuer.HashToken(refreshToken),
            ExpiresAt = now.AddDays(Math.Max(1, _jwtOptions.RefreshTokenDays)),
            CreatedAt = now,
        };

        await repository
            .InsertAsync(AggregateMappings.ToRecord(refresh), cancellationToken)
            .ConfigureAwait(false);

        return CustomerSessionResult.Ok(auth, refreshToken, refresh.ExpiresAt);
    }

    public async Task<CustomerSessionResult> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست.");
        }

        var now = DateTimeOffset.UtcNow;
        var hash = CustomerJwtIssuer.HashToken(refreshToken);

        // Refresh tokens are tenant-bound; look the token up across tenants because the caller has no tenant context.
        var record = await FindRefreshAnyTenantAsync(hash, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست.");
        }

        var existing = AggregateMappings.ToRefreshToken(record);
        if (existing.RevokedAt is not null || existing.ExpiresAt <= now)
        {
            return CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست.");
        }

        var userRecord = await repository
            .FindAsync(existing.TenantCode, AggregateRecordTypes.CustomerUser, existing.CustomerUserId, cancellationToken)
            .ConfigureAwait(false);
        if (userRecord is null)
        {
            return CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست.");
        }

        var user = AggregateMappings.ToCustomerUser(userRecord);
        if (!user.IsActive)
        {
            return CustomerSessionResult.Fail("AUTH_REFRESH_INVALID", "نشست معتبر نیست.");
        }

        var newRefreshValue = CustomerJwtIssuer.GenerateRefreshToken();
        var newRefresh = new RefreshTokenState
        {
            Id = Guid.NewGuid(),
            CustomerUserId = user.Id,
            TenantCode = user.TenantCode,
            TokenHash = CustomerJwtIssuer.HashToken(newRefreshValue),
            ExpiresAt = now.AddDays(Math.Max(1, _jwtOptions.RefreshTokenDays)),
            CreatedAt = now,
        };

        existing.RevokedAt = now;
        existing.ReplacedByTokenHash = newRefresh.TokenHash;

        await repository
            .UpsertAsync(AggregateMappings.ToRecord(existing), cancellationToken)
            .ConfigureAwait(false);
        await repository
            .InsertAsync(AggregateMappings.ToRecord(newRefresh), cancellationToken)
            .ConfigureAwait(false);

        var auth = jwtIssuer.Issue(user);
        return CustomerSessionResult.Ok(auth, newRefreshValue, newRefresh.ExpiresAt);
    }

    public async Task RevokeRefreshTokenAsync(
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = CustomerJwtIssuer.HashToken(refreshToken);
        var record = await FindRefreshAnyTenantAsync(hash, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return;
        }

        var existing = AggregateMappings.ToRefreshToken(record);
        if (existing.RevokedAt is not null)
        {
            return;
        }

        existing.RevokedAt = DateTimeOffset.UtcNow;
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(existing), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<AggregateRecord?> FindRefreshAnyTenantAsync(string hash, CancellationToken cancellationToken) =>
        await repository
            .FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.CustomerRefreshToken, hash, cancellationToken)
            .ConfigureAwait(false);

    private async Task<CustomerUser> GetOrCreateUserAsync(
        string tenantCode,
        string phone,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var record = await repository
            .FindByNaturalKeyAsync(tenantCode, AggregateRecordTypes.CustomerUser, null, phone, cancellationToken)
            .ConfigureAwait(false);

        if (record is not null)
        {
            var existing = AggregateMappings.ToCustomerUser(record);
            existing.LastLoginAt = now;
            await repository
                .UpsertAsync(AggregateMappings.ToRecord(existing), cancellationToken)
                .ConfigureAwait(false);
            return existing;
        }

        var user = new CustomerUser
        {
            TenantCode = tenantCode,
            PhoneNumber = phone,
            LastLoginAt = now,
            CreatedAt = now,
        };

        await repository
            .InsertAsync(AggregateMappings.ToRecord(user), cancellationToken)
            .ConfigureAwait(false);

        return user;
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
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        using var scope = scopeFactory.CreateScope();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantDirectory>();
        return await tenants.FindByCodeAsync(normalized, cancellationToken).ConfigureAwait(false);
    }

    private static string HashCode(string tenantCode, string phone, string purpose, string code) =>
        Convert.ToBase64String(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantCode}|{phone}|{purpose}|{code}")));

    private static bool FixedTimeEquals(string left, string right)
    {
        var l = Encoding.UTF8.GetBytes(left);
        var r = Encoding.UTF8.GetBytes(right);
        return l.Length == r.Length && CryptographicOperations.FixedTimeEquals(l, r);
    }
}

/// <summary>Durable staff device OTP challenges for login step-up.</summary>
public sealed partial class EfStaffDeviceOtpService(
    IAggregateRepository repository,
    ILogger<EfStaffDeviceOtpService> logger) : IStaffDeviceOtpService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    public async Task<StaffOtpCreateResult> CreateChallengeAsync(
        Guid userId,
        string email,
        string? tenantCode,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var code = RandomNumberGenerator
            .GetInt32(10000, 100000)
            .ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
        var challengeId = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        var state = new StaffDeviceOtpState
        {
            ChallengeId = AggregateMappings.StableId(challengeId),
            UserId = userId,
            Email = email,
            TenantCode = tenantCode ?? string.Empty,
            CodeHash = Hash(challengeId, code),
            ExpiresAt = now.Add(Lifetime),
            CreatedAt = now,
        };

        await repository
            .InsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);

        LogCode(logger, email, code);
        return StaffOtpCreateResult.Ok(challengeId, state.ExpiresAt);
    }

    public async Task<StaffOtpVerifyResult> VerifyAsync(
        string challengeId,
        Guid userId,
        string code,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        code = (code ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(challengeId) || code.Length != 5 || !code.All(char.IsDigit))
        {
            return StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        var record = await repository
            .FindAnyTenantAsync(AggregateRecordTypes.StaffDeviceOtp, AggregateMappings.StableId(challengeId), cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        var state = AggregateMappings.ToStaffDeviceOtp(record);
        if (state.UserId != userId)
        {
            return StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        if (state.ExpiresAt <= now)
        {
            return StaffOtpVerifyResult.Fail("AUTH_OTP_EXPIRED", "کد تأیید منقضی شده است.");
        }

        if (state.Attempts >= state.MaxAttempts)
        {
            return StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "تعداد تلاش بیش از حد مجاز است.");
        }

        state.Attempts++;
        if (!FixedEquals(state.CodeHash, Hash(challengeId, code)))
        {
            await repository
                .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
                .ConfigureAwait(false);
            return StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است.");
        }

        await repository
            .DeleteAsync(record.TenantCode, AggregateRecordTypes.StaffDeviceOtp, record.RecordId, cancellationToken)
            .ConfigureAwait(false);
        return StaffOtpVerifyResult.Ok(userId);
    }

    private static string Hash(string challengeId, string code) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($"{challengeId}|{code}")));

    private static bool FixedEquals(string a, string b)
    {
        var ba = Encoding.UTF8.GetBytes(a);
        var bb = Encoding.UTF8.GetBytes(b);
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }

    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Mock staff device OTP for {Email}: {Code}")]
    private static partial void LogCode(ILogger logger, string email, string code);
}
