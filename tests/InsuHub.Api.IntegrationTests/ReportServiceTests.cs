using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Application.Identity;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Orders;
using InsuHub.Application.Reporting;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Inquiries;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Tenancy;
using InsuHub.Infrastructure.Auditing;
using InsuHub.Infrastructure.Billing;
using InsuHub.Infrastructure.Identity;
using InsuHub.Infrastructure.Inquiries;
using InsuHub.Infrastructure.Orders;
using InsuHub.Infrastructure.Pricing;
using InsuHub.Infrastructure.Reporting;
using InsuHub.Infrastructure.Tenancy;
using Microsoft.Extensions.Options;

namespace InsuHub.Api.IntegrationTests;

/// <summary>
/// FR-REP-002/003/005/006: /
/// tenant.
/// </summary>
public sealed class ReportServiceTests
{
    private const string Tenant = "demo-broker";
    private const string OtherTenant = "alborz";
    private static readonly DateOnly Day = new(2026, 11, 20);
    private static readonly DateTimeOffset DayStart = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid ExpertId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string ExpertName = "سارا احمدی";
    private const string ActorEmail = "admin@insuhub.local";

    [Fact]
    public async Task ExpertPerformanceAggregatesAssignmentsAndDecisions()
    {
        var fixture = new BillingFixture();
        var orders = fixture.Orders;
        await orders.AddAsync(IssuedByExpert(orderNo: 1));
        await orders.AddAsync(RejectedByExpert(orderNo: 2));
        await orders.AddAsync(PendingWithoutExpert(orderNo: 3));
        await orders.AddAsync(AssignedOutsideRange(orderNo: 4));
        await orders.AddAsync(AssignedInOtherTenant(orderNo: 1, OtherTenant));

        var report = await fixture.CreateService()
            .GetExpertPerformanceAsync(Tenant, Day, Day, CancellationToken.None);

        var row = Assert.Single(report.Experts);
        Assert.Equal(ExpertId, row.ExpertId);
        Assert.Equal(ExpertName, row.ExpertName);
        Assert.Equal(2, row.Assigned);
        Assert.Equal(1, row.Issued);
        Assert.Equal(1, row.Rejected);
        Assert.Equal(1, row.SlaBreached);
        Assert.Equal(2, row.Decided);
        Assert.Equal(20, row.AverageDecisionMinutes);
        Assert.Equal(1, report.UnassignedPending);
    }

    [Fact]
    public async Task FunnelCountsOnlyInquiriesCreatedInRange()
    {
        var fixture = new BillingFixture();
        var inquiries = new InMemoryInquiryStore();

        var first = NewInquiry(DayStart);
        var second = NewInquiry(DayStart.AddHours(1));
        var outside = NewInquiry(DayStart.AddDays(-40));
        await inquiries.AddAsync(first);
        await inquiries.AddAsync(second);
        await inquiries.AddAsync(outside);

        await fixture.Orders.AddAsync(PendingWithoutExpert(orderNo: 1, first.Id, DayStart.AddMinutes(5)));
        await fixture.Orders.AddAsync(PendingWithoutExpert(orderNo: 2, outside.Id, DayStart.AddDays(-40)));

        var funnel = await fixture.CreateService(inquiries)
            .GetFunnelAsync(Tenant, Day, Day, CancellationToken.None);

        Assert.Equal(2, funnel.Inquiries);
        Assert.Equal(0, funnel.Quoted);
        Assert.Equal(1, funnel.Ordered);
        Assert.Equal(1, funnel.Paid);
        Assert.Equal(0, funnel.Issued);
        Assert.Equal(50, funnel.OrderedPercent);
        Assert.Equal(0, funnel.IssuedPercent);
    }

    [Fact]
    public async Task UsageBillingReportsPlanLimitsAndIssuedInvoices()
    {
        var fixture = new BillingFixture();
        await fixture.AssignPricedPlanAsync(Tenant, BillingPeriods.Quarterly);
        await fixture.Orders.AddAsync(PendingWithoutExpert(orderNo: 1, InquiryId(), DateTimeOffset.UtcNow));
        await fixture.RecordConsumptionAsync(Tenant, ConsumptionKinds.Ocr, 3);
        await fixture.RecordConsumptionAsync(Tenant, ConsumptionKinds.Sms, 12);

        var issue = await fixture.Invoices.IssueAsync(ActorEmail, null, Tenant);
        Assert.True(issue.Succeeded, issue.ErrorMessage);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var report = await fixture.CreateService()
            .GetUsageBillingAsync(Tenant, today, today, CancellationToken.None);

        Assert.True(report.HasSubscription);
        Assert.Equal("حرفه‌ای", report.PlanName);
        Assert.Equal("فصلی", report.BillingPeriodLabel);
        Assert.Equal(6_000_000, report.PeriodPrice);
        Assert.Equal(20, report.MaxUsers);
        Assert.Equal(10_000, report.MaxCasesPerMonth);
        Assert.Equal(1, report.CasesThisMonth);
        Assert.Equal(3, report.OcrUsed);
        Assert.Equal(5_000, report.OcrQuota);
        Assert.Equal(12, report.SmsUsed);
        Assert.Equal(10_000, report.SmsQuota);
        var invoice = Assert.Single(report.Invoices);
        Assert.Equal("INV-000001", invoice.InvoiceNo);
        Assert.Equal(5_700_000, report.InvoicedSubscription);
        Assert.Equal(513_000, report.InvoicedVat);
        Assert.Equal(6_213_000, report.InvoicedTotal);

        var tenantOnly = await fixture.CreateService()
            .GetUsageBillingAsync(OtherTenant, today, today, CancellationToken.None);
        Assert.False(tenantOnly.HasSubscription);
        Assert.Empty(tenantOnly.Invoices);
    }

    [Fact]
    public async Task PlatformReportAggregatesTenantsAndComparesWithPreviousPeriod()
    {
        var fixture = new BillingFixture();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var previous = today.AddDays(-1);
        var currentAt = new DateTimeOffset(today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);
        var previousAt = new DateTimeOffset(previous.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);

        await fixture.Orders.AddAsync(IssuedOrder(orderNo: 1, Tenant, currentAt, 10_000_000, InquiryId()));
        await fixture.Orders.AddAsync(PendingWithoutExpert(orderNo: 2, InquiryId(), currentAt.AddHours(1)));
        await fixture.Orders.AddAsync(PendingWithoutExpert(orderNo: 3, InquiryId(), previousAt));
        await fixture.Orders.AddAsync(IssuedOrder(orderNo: 1, OtherTenant, currentAt, 5_000_000, InquiryId()));

        await fixture.AddInvoiceAsync(Tenant, today, 6_213_000);
        await fixture.AddInvoiceAsync(Tenant, previous, 3_000_000);

        var report = await fixture.CreateService()
            .GetPlatformReportAsync(today, today, CancellationToken.None);

        Assert.Equal(previous, report.PreviousFrom);
        Assert.Equal(previous, report.PreviousTo);

        var demo = Assert.Single(report.Tenants, row => row.TenantCode == Tenant);
        Assert.Equal(2, demo.Cases);
        Assert.Equal(1, demo.Issued);
        Assert.Equal(10_000_000, demo.IssuedAmount);
        Assert.Equal(6_213_000, demo.Revenue);
        Assert.Equal(1, demo.PreviousCases);
        Assert.Equal(3_000_000, demo.PreviousRevenue);
        Assert.Equal(100, demo.CasesGrowthPercent);
        Assert.Equal(107, demo.RevenueGrowthPercent);

        var other = Assert.Single(report.Tenants, row => row.TenantCode == OtherTenant);
        Assert.Equal(1, other.Cases);
        Assert.Equal(0, other.Revenue);
        Assert.Null(other.CasesGrowthPercent);

        Assert.Equal(3, report.TotalCases);
        Assert.Equal(2, report.TotalIssued);
        Assert.Equal(15_000_000, report.TotalIssuedAmount);
        Assert.Equal(6_213_000, report.TotalRevenue);
        Assert.Equal(1, report.PreviousTotalCases);
        Assert.Equal(3_000_000, report.PreviousTotalRevenue);
        Assert.Equal(200, report.CasesGrowthPercent);
        Assert.Equal(107, report.RevenueGrowthPercent);
    }

    private static Guid InquiryId() => Guid.NewGuid();

    private static Inquiry NewInquiry(DateTimeOffset createdAt) =>
        new(
            Guid.NewGuid(),
            Tenant,
            Guid.NewGuid(),
            InquiryInput.Create("12ب345-67", "0012345679", "1990-05-12", "09124440001", "1234567890"),
            createdAt);

    private static Order OrderAt(long orderNo, DateTimeOffset createdAt, string tenant = Tenant) =>
        new(
            Guid.NewGuid().ToString(),
            orderNo,
            tenant,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "alborz",
            "بیمه البرز",
            5_000_000,
            createdAt);

    private static Order PaidPendingReview(long orderNo, DateTimeOffset createdAt, string tenant = Tenant)
    {
        var order = OrderAt(orderNo, createdAt, tenant);
        order.Accept(createdAt, TimeSpan.FromMinutes(30));
        order.MarkPaid(Guid.NewGuid(), createdAt.AddMinutes(5));
        order.RequireReview(createdAt.AddMinutes(6), "ISSUER_DOWN");
        return order;
    }

    private static Order IssuedOrder(
        long orderNo,
        string tenant,
        DateTimeOffset createdAt,
        long amount,
        Guid inquiryId)
    {
        var order = new Order(
            Guid.NewGuid().ToString(),
            orderNo,
            tenant,
            Guid.NewGuid(),
            inquiryId,
            Guid.NewGuid(),
            "alborz",
            "بیمه البرز",
            amount,
            createdAt);
        order.Accept(createdAt, TimeSpan.FromMinutes(30));
        order.MarkPaid(Guid.NewGuid(), createdAt.AddMinutes(5));
        order.StartIssuing(createdAt.AddMinutes(10), "staff");
        order.MarkIssued(Guid.NewGuid(), createdAt.AddMinutes(20));
        return order;
    }

    private static Order IssuedByExpert(long orderNo)
    {
        var order = PaidPendingReview(orderNo, DayStart);
        order.AssignTo(ExpertId, ExpertName, DayStart.AddMinutes(10));
        order.StartIssuing(DayStart.AddMinutes(20), "staff");
        order.MarkIssued(Guid.NewGuid(), DayStart.AddMinutes(40));
        return order;
    }

    private static Order RejectedByExpert(long orderNo)
    {
        var order = PaidPendingReview(orderNo, DayStart);
        order.AssignTo(ExpertId, ExpertName, DayStart.AddMinutes(10));
        order.MarkSlaBreached(DayStart.AddMinutes(15));
        order.Reject(DayStart.AddMinutes(20), "DOC_MISMATCH", "مدرک ناخوانا");
        return order;
    }

    private static Order PendingWithoutExpert(
        long orderNo,
        Guid? inquiryId = null,
        DateTimeOffset? createdAt = null) =>
        inquiryId is null || createdAt is null
            ? PaidPendingReview(orderNo, DayStart)
            : PaidOrder(orderNo, inquiryId.Value, createdAt.Value);

    private static Order PaidOrder(long orderNo, Guid inquiryId, DateTimeOffset createdAt)
    {
        var order = new Order(
            Guid.NewGuid().ToString(),
            orderNo,
            Tenant,
            Guid.NewGuid(),
            inquiryId,
            Guid.NewGuid(),
            "alborz",
            "بیمه البرز",
            5_000_000,
            createdAt);
        order.Accept(createdAt, TimeSpan.FromMinutes(30));
        order.MarkPaid(Guid.NewGuid(), createdAt.AddMinutes(5));
        order.RequireReview(createdAt.AddMinutes(6), "ISSUER_DOWN");
        return order;
    }

    private static Order AssignedOutsideRange(long orderNo)
    {
        var order = PaidPendingReview(orderNo, DayStart);
        order.AssignTo(ExpertId, ExpertName, DayStart.AddDays(-10));
        return order;
    }

    private static Order AssignedInOtherTenant(long orderNo, string tenant)
    {
        var order = PaidPendingReview(orderNo, DayStart, tenant);
        order.AssignTo(ExpertId, ExpertName, DayStart.AddMinutes(10));
        order.StartIssuing(DayStart.AddMinutes(20), "staff");
        order.MarkIssued(Guid.NewGuid(), DayStart.AddMinutes(30));
        return order;
    }

    /// <summary> / ReportService in-memory.</summary>
    private sealed class BillingFixture
    {
        private readonly TimeProvider _clock = TimeProvider.System;
        private readonly InMemoryTenantDirectory _tenants;
        private readonly InMemorySubscriptionPlanStore _plans;
        private readonly InMemoryTenantSubscriptionStore _subscriptions = new();
        private readonly InMemoryInvoiceStore _invoiceStore = new();
        private readonly InMemoryAuditStore _audit = new();
        private readonly ITenantContext _context = new TestTenantContext();
        private readonly InMemoryStaffDirectory _staff;
        private readonly InMemoryConsumptionCounter _consumption;

        public BillingFixture()
        {
            _tenants = new InMemoryTenantDirectory(Options.Create(new TenantSeedOptions
            {
                Tenants =
                [
                    new TenantSeed { Code = Tenant, DisplayName = "کارگزاری دمو" },
                    new TenantSeed { Code = OtherTenant, DisplayName = "کارگزاری البرز" },
                ],
            }));

            _staff = new InMemoryStaffDirectory(
                new InMemoryStaffStore(
                    Options.Create(new StaffSeedOptions()),
                    new PassThroughPasswordHasher()),
                _context);

            _plans = new InMemorySubscriptionPlanStore(_clock);
            _consumption = new InMemoryConsumptionCounter(_clock);
            Plans = new PlanService(
                _plans,
                _subscriptions,
                _tenants,
                _staff,
                Orders,
                new InMemoryAuditLog(_audit, _context),
                _consumption,
                new InvoiceOptions(),
                _clock);
            Invoices = new InvoiceService(
                _subscriptions,
                _plans,
                _invoiceStore,
                new InMemoryAuditLog(_audit, _context),
                new InvoiceOptions { VatPercent = 9 },
                _clock);
        }

        public InMemoryOrderStore Orders { get; } = new();

        public PlanService Plans { get; }

        public InvoiceService Invoices { get; }

        public Task RecordConsumptionAsync(string tenantCode, string kind, int amount = 1) =>
            _consumption.RecordAsync(tenantCode, kind, amount);

        public async Task AssignPricedPlanAsync(string tenantCode, string billingPeriod)
        {
            var priced = await Plans.UpdatePlanAsync(
                ActorEmail,
                null,
                "pro",
                new PlanInput(
                    "حرفه‌ای",
                    MonthlyPrice: 2_000_000,
                    AnnualPrice: 0,
                    MaxUsers: 20,
                    MaxCasesPerMonth: 10_000,
                    OcrQuota: 5_000,
                    SmsQuota: 10_000,
                    Modules: "third_party,body"));
            Assert.True(priced.Succeeded, priced.ErrorMessage);

            var assigned = await Plans.AssignSubscriptionAsync(
                ActorEmail,
                null,
                tenantCode,
                "pro",
                billingPeriod);
            Assert.True(assigned.Succeeded, assigned.ErrorMessage);
        }

        public async Task AddInvoiceAsync(string tenantCode, DateOnly issuedOn, long total)
        {
            var plan = await _plans.FindAsync("pro") ?? throw new InvalidOperationException("Plan missing.");
            var totals = SubscriptionInvoiceCalculator.Calculate(plan, BillingPeriods.Monthly, 9);
            var invoice = SubscriptionInvoice.Issue(
                await _invoiceStore.NextNumberAsync(),
                tenantCode,
                plan,
                BillingPeriods.Monthly,
                issuedOn,
                totals with { SubscriptionAmount = total, PeriodDiscount = 0, VatAmount = 0, TotalAmount = total, Lines = [] },
                9,
                new DateTimeOffset(issuedOn.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
            await _invoiceStore.AddAsync(invoice);
        }

        public ReportService CreateService(InMemoryInquiryStore? inquiries = null) =>
            new(
                Orders,
                inquiries ?? new InMemoryInquiryStore(),
                new InMemoryQuoteStore(),
                new InMemoryAuditLog(_audit, _context),
                Plans,
                Invoices,
                _tenants);
    }

    private sealed class TestTenantContext : ITenantContext
    {
        public bool IsAuthenticated => true;

        public string? TenantCode => Tenant;

        public Guid? UserId => null;

        public bool IsPlatformAdmin => false;
    }

    /// <summary> seed.</summary>
    private sealed class PassThroughPasswordHasher : IStaffPasswordHasher
    {
        public string Hash(string password) => password;

        public bool Verify(string passwordHash, string password) =>
            string.Equals(passwordHash, password, StringComparison.Ordinal);
    }
}
