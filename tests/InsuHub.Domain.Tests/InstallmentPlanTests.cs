using InsuHub.Domain.Billing;

namespace InsuHub.Domain.Tests;

public sealed class InstallmentPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ValidPlanIsCreatedActive()
    {
        var plan = new InstallmentPlan(Guid.NewGuid(), "demo", "پلن 3 قسط", 3, 30, 20, 5, 1000, 100000, Now);
        Assert.True(plan.IsActive);
        Assert.Equal(3, plan.NumberOfInstallments);
        Assert.True(plan.AppliesTo(5000));
    }

    [Fact]
    public void AppliesToRespectsMinMaxAndActive()
    {
        var plan = new InstallmentPlan(Guid.NewGuid(), "demo", "p", 2, 15, 10, 0, 5000, 20000, Now);
        Assert.False(plan.AppliesTo(1000));
        Assert.True(plan.AppliesTo(5000));
        Assert.True(plan.AppliesTo(20000));
        Assert.False(plan.AppliesTo(20001));
        plan.Deactivate();
        Assert.False(plan.AppliesTo(10000));
    }

    [Fact]
    public void MaxAmountZeroMeansUnbounded()
    {
        var plan = new InstallmentPlan(Guid.NewGuid(), "demo", "p", 2, 15, 10, 0, 0, 0, Now);
        Assert.True(plan.AppliesTo(999_999_999));
    }

    [Fact]
    public void InvalidTermsThrow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new InstallmentPlan(Guid.NewGuid(), "demo", "p", 0, 15, 10, 0, 0, 0, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InstallmentPlan(Guid.NewGuid(), "demo", "p", 2, 0, 10, 0, 0, 0, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InstallmentPlan(Guid.NewGuid(), "demo", "p", 2, 15, 101, 0, 0, 0, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InstallmentPlan(Guid.NewGuid(), "demo", "p", 2, 15, 10, -1, 0, 0, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InstallmentPlan(Guid.NewGuid(), "demo", "p", 2, 15, 10, 0, 5, 4, Now));
    }

    [Fact]
    public void UpdateTermsValidates()
    {
        var plan = new InstallmentPlan(Guid.NewGuid(), "demo", "p", 2, 15, 10, 0, 0, 0, Now);
        Assert.Throws<ArgumentOutOfRangeException>(() => plan.UpdateTerms(2, 15, 10, 0, 5, 4));
        plan.UpdateTerms(3, 30, 20, 5, 0, 0);
        Assert.Equal(3, plan.NumberOfInstallments);
    }
}