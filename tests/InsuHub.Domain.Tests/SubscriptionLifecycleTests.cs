using InsuHub.Domain.Billing;

namespace InsuHub.Domain.Tests;

/// <summary>FR-BIZ-010/011/014/016/017: billing lifecycle rules.</summary>
public sealed class SubscriptionLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ContractDiscountIsCappedAtThirtyPercent()
    {
        var subscription = TenantSubscription.Create("demo", "growth", BillingPeriods.Monthly, Now);

        subscription.SetContractDiscount(30, Now);
        Assert.Equal(30, subscription.ContractDiscountPercent);
        Assert.Throws<ArgumentOutOfRangeException>(() => subscription.SetContractDiscount(31, Now));
    }

    [Fact]
    public void ExpiredTrialConvertsIntoAnImmediateBillingPeriod()
    {
        var subscription = TenantSubscription.Create("demo", "growth", BillingPeriods.Monthly, Now);
        subscription.StartTrial(Now.AddDays(14), Now);

        subscription.EndTrial(Now.AddDays(14));

        Assert.Null(subscription.TrialEndsAt);
        Assert.Equal(DateOnly.FromDateTime(Now.AddDays(14).UtcDateTime), subscription.CurrentPeriodEnd);
    }

    [Fact]
    public void FreeMonthExtendsTheCurrentPeriodByThirtyDays()
    {
        var subscription = TenantSubscription.Create("demo", "growth", BillingPeriods.Monthly, Now);
        var before = subscription.CurrentPeriodEnd;

        subscription.GrantFreeMonth(Now);

        Assert.Equal(before!.Value.AddDays(30), subscription.CurrentPeriodEnd);
    }

    [Fact]
    public void ReminderStagesAndPeriodAdvanceResetReminderState()
    {
        var subscription = TenantSubscription.Create("demo", "growth", BillingPeriods.Monthly, Now);

        subscription.RecordReminder(Now, 14);
        Assert.Equal(14, subscription.ReminderStage);

        subscription.AdvancePeriod(Now);
        Assert.Null(subscription.ReminderStage);
        Assert.Null(subscription.LastReminderAt);
    }
}
