using InsuHub.Application.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuHub.Api.IntegrationTests;

public class InsuHubWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly bool _requirePlatformAdminTotp;

    public InsuHubWebApplicationFactory()
        : this(requirePlatformAdminTotp: false)
    {
    }

    internal InsuHubWebApplicationFactory(bool requirePlatformAdminTotp)
    {
        _requirePlatformAdminTotp = requirePlatformAdminTotp;
    }

    public CapturingStaffDeviceOtpService StaffOtp { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = null,
                ["StaffMfa:RequirePlatformAdminTotp"] = _requirePlatformAdminTotp.ToString(),
                ["Platform:Staff:0:Email"] = "admin@insuhub.local",
                ["Platform:Staff:0:Password"] = "Admin!23456",
                ["Platform:Staff:0:DisplayName"] = "مدیر کل سیستم",
                ["Platform:Staff:0:Role"] = "platform_admin",
                ["Platform:Staff:1:Email"] = "tenant@demo.local",
                ["Platform:Staff:1:Password"] = "Tenant!23456",
                ["Platform:Staff:1:DisplayName"] = "مدیر کارگزاری نمونه",
                ["Platform:Staff:1:Role"] = "tenant_admin",
                ["Platform:Staff:1:TenantCode"] = "demo-broker",
                ["Platform:Staff:2:Email"] = "admin@insuhub.ir",
                ["Platform:Staff:2:Password"] = "Parsyn@2030",
                ["Platform:Staff:2:DisplayName"] = "Super Admin",
                ["Platform:Staff:2:Role"] = "platform_admin",
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IStaffDeviceOtpService>();
            services.AddSingleton<IStaffDeviceOtpService>(StaffOtp);
        });
    }
}

public sealed class EnforcedMfaWebApplicationFactory : InsuHubWebApplicationFactory
{
    public EnforcedMfaWebApplicationFactory()
        : base(requirePlatformAdminTotp: true)
    {
    }
}

public sealed class CapturingStaffDeviceOtpService : IStaffDeviceOtpService
{
    private readonly Dictionary<string, (Guid UserId, string Code)> _challenges = new();
    private readonly object _gate = new();
    public string? LastCode { get; private set; }
    public string? LastChallengeId { get; private set; }

    public Task<StaffOtpCreateResult> CreateChallengeAsync(Guid userId, string email, string? tenantCode, CancellationToken cancellationToken = default)
    {
        var code = Random.Shared.Next(10000, 100000).ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
        var challengeId = Guid.NewGuid().ToString("N");
        lock (_gate) { _challenges[challengeId] = (userId, code); LastCode = code; LastChallengeId = challengeId; }
        return Task.FromResult(StaffOtpCreateResult.Ok(challengeId, DateTimeOffset.UtcNow.AddMinutes(2)));
    }

    public Task<StaffOtpVerifyResult> VerifyAsync(string challengeId, Guid userId, string code, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_challenges.TryGetValue(challengeId, out var c) || c.UserId != userId || c.Code != code)
                return Task.FromResult(StaffOtpVerifyResult.Fail("AUTH_OTP_INVALID", "کد تأیید نامعتبر است."));
            _challenges.Remove(challengeId);
            return Task.FromResult(StaffOtpVerifyResult.Ok(userId));
        }
    }
}
