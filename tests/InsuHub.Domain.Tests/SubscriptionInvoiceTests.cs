using InsuHub.Domain.Billing;

namespace InsuHub.Domain.Tests;

/// <summary>FR-BIZ-005/007/008/025: VAT SaaS.</summary>
public sealed class SubscriptionInvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private static SubscriptionPlan Plan() =>
        SubscriptionPlan.Create(
            "growth",
            "رشد",
            monthlyPrice: 100_000_000,
            annualPrice: 1_020_000_000,
            maxUsers: 25,
            maxCasesPerMonth: 15_000,
            ocrQuota: null,
            smsQuota: null,
            modules: "third_party");

    [Fact]
    public void MonthlyInvoiceAddsVatOnlyOnSaasFee()
    {
        var totals = SubscriptionInvoiceCalculator.Calculate(Plan(), BillingPeriods.Monthly, vatPercent: 10);

        Assert.Equal(100_000_000, totals.SubscriptionAmount);
        Assert.Equal(0, totals.PeriodDiscount);
        Assert.Equal(10_000_000, totals.VatAmount);
        Assert.Equal(110_000_000, totals.TotalAmount);
        Assert.Equal(totals.TotalAmount, totals.Lines.Sum(line => line.Amount));
    }

    [Fact]
    public void QuarterlyInvoiceAppliesFivePercentDiscount()
    {
        var totals = SubscriptionInvoiceCalculator.Calculate(
            Plan(),
            BillingPeriods.Quarterly,
            vatPercent: 10,
            consumptionAmount: 2_000_000);

        Assert.Equal(300_000_000, totals.SubscriptionAmount);
        Assert.Equal(15_000_000, totals.PeriodDiscount);
        Assert.Equal(2_000_000, totals.ConsumptionAmount);
        // (300M − 15M + 2M) × 10 = 28.7M
        Assert.Equal(28_700_000, totals.VatAmount);
        Assert.Equal(315_700_000, totals.TotalAmount);
        Assert.Equal(totals.TotalAmount, totals.Lines.Sum(line => line.Amount));
    }

    [Fact]
    public void YearlyInvoiceUsesAnnualPriceAndFifteenPercentDiscount()
    {
        var totals = SubscriptionInvoiceCalculator.Calculate(Plan(), BillingPeriods.Yearly, vatPercent: 10);

        Assert.Equal(1_020_000_000, totals.SubscriptionAmount);
        Assert.Equal(153_000_000, totals.PeriodDiscount);
        Assert.Equal(86_700_000, totals.VatAmount);
        Assert.Equal(953_700_000, totals.TotalAmount);
    }

    [Fact]
    public void PeriodDiscountsComeFromThePlanInsteadOfHardCodedRates()
    {
        var plan = SubscriptionPlan.Create(
            "custom",
            "سفارشی",
            monthlyPrice: 100_000_000,
            annualPrice: 1_200_000_000,
            maxUsers: 25,
            maxCasesPerMonth: 15_000,
            ocrQuota: null,
            smsQuota: null,
            modules: "third_party",
            quarterlyDiscountPercent: 20,
            yearlyDiscountPercent: 30);

        var quarterly = SubscriptionInvoiceCalculator.Calculate(plan, BillingPeriods.Quarterly, vatPercent: 0);
        var yearly = SubscriptionInvoiceCalculator.Calculate(plan, BillingPeriods.Yearly, vatPercent: 0);

        Assert.Equal(60_000_000, quarterly.PeriodDiscount);
        Assert.Equal(360_000_000, yearly.PeriodDiscount);
        Assert.Equal(20, plan.DiscountPercentFor(BillingPeriods.Quarterly));
        Assert.Equal(30, plan.DiscountPercentFor(BillingPeriods.Yearly));
        Assert.Equal(0, plan.DiscountPercentFor(BillingPeriods.Monthly));
    }

    [Fact]
    public void YearlyFallsBackToTwelveMonthsWhenAnnualPriceIsUnset()
    {
        var plan = SubscriptionPlan.Create("basic", "پایه", 10_000_000, 0, null, null, null, null, null);
        var totals = SubscriptionInvoiceCalculator.Calculate(plan, BillingPeriods.Yearly, vatPercent: 0);

        Assert.Equal(120_000_000, totals.SubscriptionAmount);
        Assert.Equal(18_000_000, totals.PeriodDiscount);
        Assert.Equal(102_000_000, totals.TotalAmount);
    }

    [Fact]
    public void InvoiceEntityRebuildsSameLinesAndPeriodEnd()
    {
        var totals = SubscriptionInvoiceCalculator.Calculate(Plan(), BillingPeriods.Quarterly, 10);
        var start = new DateOnly(2026, 3, 15);

        var invoice = SubscriptionInvoice.Issue(
            7,
            "Demo-Broker",
            Plan(),
            BillingPeriods.Quarterly,
            start,
            totals,
            vatPercent: 10,
            issuedAt: Now);

        Assert.Equal("INV-000007", invoice.InvoiceNo);
        Assert.Equal("demo-broker", invoice.TenantCode);
        Assert.Equal(new DateOnly(2026, 6, 14), invoice.PeriodEnd);
        Assert.Equal(totals.TotalAmount, invoice.TotalAmount);
        Assert.Equal(invoice.TotalAmount, invoice.Lines.Sum(line => line.Amount));
        Assert.Contains(invoice.Lines, line => line.Kind == InvoiceLineKinds.PeriodDiscount && line.Amount == -15_000_000);
        Assert.Contains(invoice.Lines, line => line.Kind == InvoiceLineKinds.Vat && line.Amount == 28_500_000);
    }

    [Fact]
    public void RejectsUnsupportedPeriodAndNegativeInputs()
    {
        Assert.Throws<ArgumentException>(() =>
            SubscriptionInvoiceCalculator.Calculate(Plan(), "weekly", 10));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SubscriptionInvoiceCalculator.Calculate(Plan(), BillingPeriods.Monthly, 10, consumptionAmount: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SubscriptionInvoiceCalculator.Calculate(Plan(), BillingPeriods.Monthly, vatPercent: 101));
    }
}
