using Babimeh.Application.Billing;

namespace Babimeh.Api.IntegrationTests;

/// <summary>FR-BIZ-010: referral registration and idempotent credit.</summary>
public sealed class ReferralCreditTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ReferralCanOnlyBeCreditedOnce()
    {
        var referral = TenantReferral.Create("referrer", "referred", Now);

        referral.MarkCredited(Now.AddDays(1));
        referral.MarkCredited(Now.AddDays(2));

        Assert.Equal(ReferralStatus.Credited, referral.Status);
        Assert.Equal(Now.AddDays(1), referral.CreditedAt);
    }

    [Fact]
    public void ReferralRejectsSelfOrEmptyCodes()
    {
        Assert.Throws<ArgumentException>(() => TenantReferral.Create("demo", "demo", Now));
        Assert.Throws<ArgumentException>(() => TenantReferral.Create("", "demo", Now));
    }
}
