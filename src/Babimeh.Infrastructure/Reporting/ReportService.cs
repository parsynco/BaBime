using System.Globalization;
using System.Text;
using Babimeh.Application.Auditing;
using Babimeh.Application.Billing;
using Babimeh.Application.Inquiries;
using Babimeh.Application.Orders;
using Babimeh.Application.Pricing;
using Babimeh.Application.Reporting;
using Babimeh.Application.Tenancy;
using Babimeh.Domain.Billing;
using Babimeh.Domain.Inquiries;
using Babimeh.Domain.Orders;
using Babimeh.Domain.Tenancy;

namespace Babimeh.Infrastructure.Reporting;

/// <summary>
/// (FR-REP-001/004)
/// tenant. CSV PII.
/// </summary>
public sealed class ReportService(
    IOrderStore orders,
    IInquiryStore inquiries,
    IQuoteStore quotes,
    IAuditLog audit,
    IPlanService plans,
    IInvoiceService invoices,
    ITenantDirectory tenants) : IReportService
{
    public const int MaxPageSize = 100;

    /// <summary>.</summary>
    private static readonly OrderStatus[] PaidStatuses =
    [
        OrderStatus.Paid,
        OrderStatus.Issuing,
        OrderStatus.Issued,
        OrderStatus.PendingReview,
        OrderStatus.PendingDocuments,
    ];

    public async Task<CaseReportPage> GetCaseReportAsync(
        CaseReportFilter filter,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var pageSizeClamped = Math.Clamp(pageSize, 1, MaxPageSize);
        var rows = await LoadRowsAsync(filter, cancellationToken).ConfigureAwait(false);

        var pageCount = rows.Length == 0 ? 1 : ((rows.Length - 1) / pageSizeClamped) + 1;
        var currentPage = Math.Clamp(page, 1, pageCount);

        var mapped = rows
            .Skip((currentPage - 1) * pageSizeClamped)
            .Take(pageSizeClamped)
            .Select(order => new CaseReportRow(
                order.OrderNo,
                order.CompanyCode,
                order.CompanyName,
                order.Status.ToString(),
                OrderStatusLabels.Of(order.Status),
                order.TotalAmount,
                order.CreatedAt))
            .ToArray();

        var issued = rows.Where(order => order.Status == OrderStatus.Issued).ToArray();

        return new CaseReportPage(
            mapped,
            rows.Length,
            issued.Length,
            issued.Sum(order => order.TotalAmount),
            currentPage,
            pageSizeClamped);
    }

    public async Task<ReliabilityReport> GetReliabilityAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var (start, end) = NormalizeRange(from, until);

        var items = (await inquiries.ListForTenantAsync(code, cancellationToken).ConfigureAwait(false))
            .Where(inquiry => InRange(inquiry.CreatedAt, start, end))
            .ToArray();

        var services = Enum.GetValues<VerificationServiceKind>()
            .Select(kind =>
            {
                var results = items.Select(inquiry => inquiry.ServiceOf(kind)).ToArray();
                return new ServiceReliability(
                    kind.ToString(),
                    ServiceLabel(kind),
                    items.Length,
                    results.Count(result => result.State == VerificationServiceState.Success),
                    results.Count(result => result.State == VerificationServiceState.Unavailable),
                    results.Count(result => result.State == VerificationServiceState.Failed));
            })
            .ToArray();

        var outcomes = items
            .Where(inquiry => inquiry.Status == InquiryStatus.Completed && inquiry.Decision is not null)
            .Select(inquiry => inquiry.Decision!.Outcome)
            .ToArray();

        return new ReliabilityReport(
            items.Length,
            outcomes.Count(outcome => outcome == InquiryDecisionOutcome.Approved),
            outcomes.Count(outcome => outcome == InquiryDecisionOutcome.Referred),
            outcomes.Count(outcome => outcome is InquiryDecisionOutcome.Rejected or InquiryDecisionOutcome.NeedsCorrection),
            services);
    }

    public async Task<IntegrationHealthReport> GetIntegrationHealthAsync(
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var (start, end) = NormalizeRange(from, until);
        var tenantsList = await tenants.ListAsync(cancellationToken).ConfigureAwait(false);
        var items = new List<Inquiry>();
        foreach (var tenant in tenantsList)
        {
            var tenantItems = await inquiries
                .ListForTenantAsync(tenant.Code, cancellationToken)
                .ConfigureAwait(false);
            items.AddRange(tenantItems.Where(inquiry => InRange(inquiry.CreatedAt, start, end)));
        }

        var services = Enum.GetValues<VerificationServiceKind>()
            .Select(kind =>
            {
                var results = items.Select(inquiry => inquiry.ServiceOf(kind)).ToArray();
                return new ServiceReliability(
                    kind.ToString(),
                    ServiceLabel(kind),
                    items.Count,
                    results.Count(result => result.State == VerificationServiceState.Success),
                    results.Count(result => result.State == VerificationServiceState.Unavailable),
                    results.Count(result => result.State == VerificationServiceState.Failed));
            })
            .ToArray();

        return new IntegrationHealthReport(
            services,
            services.Sum(service => service.Failed),
            services.Sum(service => service.Unavailable),
            DateTimeOffset.UtcNow);
    }

    public async Task<ConversionFunnel> GetFunnelAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var (start, end) = NormalizeRange(from, until);

        var cohort = (await inquiries.ListForTenantAsync(code, cancellationToken).ConfigureAwait(false))
            .Where(inquiry => InRange(inquiry.CreatedAt, start, end))
            .Select(inquiry => inquiry.Id)
            .ToHashSet();

        var quoteSets = (await quotes.ListForTenantAsync(code, cancellationToken).ConfigureAwait(false))
            .Where(set => set.Quotes.Count > 0 && cohort.Contains(set.InquiryId))
            .Select(set => set.InquiryId)
            .Distinct()
            .Count();

        var tenantOrders = (await orders.ListForTenantAsync(code, cancellationToken).ConfigureAwait(false))
            .Where(order => cohort.Contains(order.InquiryId))
            .ToArray();

        return new ConversionFunnel(
            cohort.Count,
            quoteSets,
            tenantOrders.Select(order => order.InquiryId).Distinct().Count(),
            tenantOrders.Where(order => PaidStatuses.Contains(order.Status))
                .Select(order => order.InquiryId).Distinct().Count(),
            tenantOrders.Where(order => order.Status == OrderStatus.Issued)
                .Select(order => order.InquiryId).Distinct().Count());
    }

    public async Task<ExpertPerformanceReport> GetExpertPerformanceAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var (start, end) = NormalizeRange(from, until);

        var tenantOrders = await orders.ListForTenantAsync(code, cancellationToken).ConfigureAwait(false);

        var experts = tenantOrders
            .Where(order => order.AssignedExpertId is not null
                && order.AssignedAt is { } assigned
                && InRange(assigned, start, end))
            .GroupBy(order => order.AssignedExpertId!.Value)
            .Select(group =>
            {
                var decided = group
                    .Where(order => order.Status is OrderStatus.Issued or OrderStatus.Rejected)
                    .Select(order => (order.UpdatedAt - order.AssignedAt!.Value).TotalMinutes)
                    .ToArray();

                return new ExpertPerformanceRow(
                    group.Key,
                    group.Select(order => order.AssignedExpertName)
                        .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? "کارشناس",
                    group.Count(),
                    group.Count(order => order.Status == OrderStatus.Issued),
                    group.Count(order => order.Status == OrderStatus.Rejected),
                    group.Count(order => order.SlaBreachedAt is not null),
                    decided.Length,
                    decided.Length == 0
                        ? null
                        : (long)Math.Round(decided.Average(), MidpointRounding.AwayFromZero));
            })
            .OrderByDescending(row => row.Assigned)
            .ThenBy(row => row.ExpertName, StringComparer.Ordinal)
            .ToArray();

        var unassignedPending = tenantOrders.Count(order =>
            order.AssignedExpertId is null
            && order.Status is OrderStatus.PendingReview or OrderStatus.PendingDocuments
            && InRange(order.CreatedAt, start, end));

        return new ExpertPerformanceReport(experts, unassignedPending);
    }

    public async Task<UsageBillingReport> GetUsageBillingAsync(
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var (start, end) = NormalizeRange(from, until);

        var usage = await plans.GetUsageAsync(code, cancellationToken).ConfigureAwait(false);
        var plan = usage is null
            ? null
            : (await plans.ListPlansAsync(cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(item => string.Equals(item.Code, usage.PlanCode, StringComparison.Ordinal));

        var invoicesInRange = (await invoices.ListAsync(code, cancellationToken).ConfigureAwait(false))
            .Where(invoice => InRange(invoice.IssuedAt, start, end))
            .OrderByDescending(invoice => invoice.IssuedAt)
            .ThenByDescending(invoice => invoice.Number)
            .ToArray();

        var rows = invoicesInRange
            .Select(invoice => new UsageInvoiceRow(
                invoice.InvoiceNo,
                invoice.PlanName,
                invoice.BillingPeriod,
                BillingPeriods.DisplayName(invoice.BillingPeriod),
                invoice.PeriodStart,
                invoice.PeriodEnd,
                invoice.SubscriptionAmount,
                invoice.ConsumptionAmount,
                invoice.AddOnAmount,
                invoice.VatAmount,
                invoice.TotalAmount,
                invoice.IssuedAt))
            .ToArray();

        return new UsageBillingReport(
            code,
            usage?.PlanName,
            usage?.BillingPeriod,
            usage is null ? null : BillingPeriods.DisplayName(usage.BillingPeriod),
            PeriodPriceOf(plan, usage?.BillingPeriod),
            usage?.ActiveUsers ?? 0,
            usage?.MaxUsers,
            usage?.CasesThisMonth ?? 0,
            usage?.MaxCasesPerMonth,
            usage?.OcrUsed ?? 0,
            usage?.OcrQuota,
            usage?.SmsUsed ?? 0,
            usage?.SmsQuota,
            invoicesInRange.Sum(invoice => invoice.SubscriptionAmount - invoice.PeriodDiscount),
            invoicesInRange.Sum(invoice => invoice.VatAmount),
            invoicesInRange.Sum(invoice => invoice.TotalAmount),
            rows);
    }

    public async Task<PlatformReport> GetPlatformReportAsync(
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var (start, end) = NormalizeRange(from, until);
        var length = end.DayNumber - start.DayNumber + 1;
        var previousEnd = start.AddDays(-1);
        var previousStart = previousEnd.AddDays(-(length - 1));

        var tenantsList = (await tenants.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(tenant => tenant.IsActive)
            .OrderBy(tenant => tenant.Branding.DisplayName, StringComparer.Ordinal)
            .ToArray();

        var allInvoices = await invoices.ListAsync(null, cancellationToken).ConfigureAwait(false);
        var rows = new List<PlatformTenantRow>(tenantsList.Length);

        foreach (var tenant in tenantsList)
        {
            var tenantOrders = await orders
                .ListForTenantAsync(tenant.Code, cancellationToken)
                .ConfigureAwait(false);

            var current = tenantOrders
                .Where(order => InRange(order.CreatedAt, start, end))
                .ToArray();
            var issued = current.Where(order => order.Status == OrderStatus.Issued).ToArray();
            var previousCases = tenantOrders.Count(order => InRange(order.CreatedAt, previousStart, previousEnd));

            var tenantInvoices = allInvoices
                .Where(invoice => string.Equals(invoice.TenantCode, tenant.Code, StringComparison.Ordinal))
                .ToArray();
            var revenue = tenantInvoices
                .Where(invoice => InRange(invoice.IssuedAt, start, end))
                .Sum(invoice => invoice.TotalAmount);
            var previousRevenue = tenantInvoices
                .Where(invoice => InRange(invoice.IssuedAt, previousStart, previousEnd))
                .Sum(invoice => invoice.TotalAmount);

            var usage = await plans.GetUsageAsync(tenant.Code, cancellationToken).ConfigureAwait(false);

            rows.Add(new PlatformTenantRow(
                tenant.Code,
                tenant.Branding.DisplayName,
                usage?.PlanName,
                usage?.ActiveUsers ?? 0,
                current.Length,
                issued.Length,
                issued.Sum(order => order.TotalAmount),
                revenue,
                previousCases,
                previousRevenue));
        }

        return new PlatformReport(
            start,
            end,
            previousStart,
            previousEnd,
            rows,
            rows.Sum(row => row.Cases),
            rows.Sum(row => row.Issued),
            rows.Sum(row => row.IssuedAmount),
            rows.Sum(row => row.Revenue),
            rows.Sum(row => row.PreviousCases),
            rows.Sum(row => row.PreviousRevenue));
    }

    public async Task<string> ExportCasesCsvAsync(
        string actorEmail,
        Guid? actorId,
        CaseReportFilter filter,
        CancellationToken cancellationToken = default)
    {
        var (tenantCode, from, to) = Normalize(filter);
        var rows = await LoadRowsAsync(filter, cancellationToken).ConfigureAwait(false);

        var csv = new StringBuilder();
        csv.AppendLine("شماره سفارش,شرکت بیمه,وضعیت,مبلغ (ریال),تاریخ ایجاد");
        foreach (var order in rows)
        {
            csv.Append(Escape(order.OrderNo.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(order.CompanyName)).Append(',')
                .Append(Escape(OrderStatusLabels.Of(order.Status))).Append(',')
                .Append(Escape(order.TotalAmount.ToString(CultureInfo.InvariantCulture))).Append(',')
                .AppendLine(Escape(order.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
        }

        await audit.RecordAsync(
            new AuditEntry(
                "report.export",
                $"گزارش پرونده‌های {tenantCode} در بازه {from:yyyy-MM-dd} تا {to:yyyy-MM-dd} ({rows.Length} ردیف) به CSV صادر شد.",
                TenantCode: tenantCode,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "report"),
            cancellationToken).ConfigureAwait(false);

        return csv.ToString();
    }

    public async Task<string> ExportUsageCsvAsync(
        string actorEmail,
        Guid? actorId,
        string tenantCode,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var report = await GetUsageBillingAsync(tenantCode, from, until, cancellationToken)
            .ConfigureAwait(false);
        var (start, end) = NormalizeRange(from, until);

        var csv = new StringBuilder();
        csv.AppendLine("شماره فاکتور,پلن,دوره,شروع دوره,پایان دوره,اشتراک (ریال),مصرف (ریال),ارزش افزوده (ریال),مبلغ کل (ریال),تاریخ صدور");
        foreach (var invoice in report.Invoices)
        {
            csv.Append(Escape(invoice.InvoiceNo)).Append(',')
                .Append(Escape(invoice.PlanName)).Append(',')
                .Append(Escape(invoice.BillingPeriodLabel)).Append(',')
                .Append(Escape(invoice.PeriodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(invoice.PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(invoice.SubscriptionAmount.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape((invoice.ConsumptionAmount + invoice.AddOnAmount).ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(invoice.VatAmount.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(invoice.TotalAmount.ToString(CultureInfo.InvariantCulture))).Append(',')
                .AppendLine(Escape(invoice.IssuedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
        }

        await audit.RecordAsync(
            new AuditEntry(
                "report.export",
                $"گزارش مصرف/صورتحساب {report.TenantCode} در بازه {start:yyyy-MM-dd} تا {end:yyyy-MM-dd} ({report.Invoices.Count} فاکتور) به CSV صادر شد.",
                TenantCode: report.TenantCode,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "report"),
            cancellationToken).ConfigureAwait(false);

        return csv.ToString();
    }

    public async Task<string> ExportPlatformCsvAsync(
        string actorEmail,
        Guid? actorId,
        DateOnly from,
        DateOnly until,
        CancellationToken cancellationToken = default)
    {
        var report = await GetPlatformReportAsync(from, until, cancellationToken).ConfigureAwait(false);

        var csv = new StringBuilder();
        csv.AppendLine("کارگزاری,کد,پلن,کاربر فعال,پرونده,صادرشده,حق بیمه صدور (ریال),درآمد (ریال),رشد پرونده (٪),رشد درآمد (٪)");
        foreach (var row in report.Tenants)
        {
            csv.Append(Escape(row.TenantName)).Append(',')
                .Append(Escape(row.TenantCode)).Append(',')
                .Append(Escape(row.PlanName)).Append(',')
                .Append(Escape(row.ActiveUsers.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(row.Cases.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(row.Issued.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(row.IssuedAmount.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(row.Revenue.ToString(CultureInfo.InvariantCulture))).Append(',')
                .Append(Escape(row.CasesGrowthPercent?.ToString(CultureInfo.InvariantCulture) ?? string.Empty)).Append(',')
                .AppendLine(Escape(row.RevenueGrowthPercent?.ToString(CultureInfo.InvariantCulture) ?? string.Empty));
        }

        await audit.RecordAsync(
            new AuditEntry(
                "report.export",
                $"گزارش سراسری کارگزاری‌ها برای بازه {report.From:yyyy-MM-dd} تا {report.To:yyyy-MM-dd} ({report.Tenants.Count} کارگزاری) به CSV صادر شد.",
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "report"),
            cancellationToken).ConfigureAwait(false);

        return csv.ToString();
    }

    private async Task<Order[]> LoadRowsAsync(
        CaseReportFilter filter,
        CancellationToken cancellationToken)
    {
        var (tenantCode, from, to) = Normalize(filter);

        return (await orders.ListForTenantAsync(tenantCode, cancellationToken).ConfigureAwait(false))
            .Where(order => InRange(order.CreatedAt, from, to))
            .Where(order => string.IsNullOrWhiteSpace(filter.Status)
                || string.Equals(order.Status.ToString(), filter.Status.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(order => string.IsNullOrWhiteSpace(filter.CompanyCode)
                || string.Equals(order.CompanyCode, filter.CompanyCode.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.OrderNo)
            .ToArray();
    }

    private static long? PeriodPriceOf(SubscriptionPlan? plan, string? billingPeriod)
    {
        if (plan is null || !TenantSubscription.IsValidPeriod(billingPeriod))
        {
            return null;
        }

        var price = billingPeriod!.Trim().ToLowerInvariant() switch
        {
            BillingPeriods.Quarterly => plan.MonthlyPrice * 3,
            BillingPeriods.Yearly => plan.AnnualPrice > 0 ? plan.AnnualPrice : plan.MonthlyPrice * 12,
            _ => plan.MonthlyPrice,
        };

        return price > 0 ? price : null;
    }

    private static string ServiceLabel(VerificationServiceKind kind) => kind switch
    {
        VerificationServiceKind.Identity => "هویت مالک (VER-01)",
        VerificationServiceKind.PostalCode => "کدپستی (VER-02)",
        _ => "سابقه بیمه (VER-03)",
    };

    private static (string TenantCode, DateOnly From, DateOnly To) Normalize(CaseReportFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var code = Tenant.NormalizeCode(filter.TenantCode);
        var (from, to) = NormalizeRange(filter.From, filter.To);
        return (code, from, to);
    }

    private static (DateOnly From, DateOnly To) NormalizeRange(DateOnly from, DateOnly to) =>
        from <= to ? (from, to) : (to, from);

    private static bool InRange(DateTimeOffset value, DateOnly from, DateOnly to)
    {
        var date = DateOnly.FromDateTime(value.UtcDateTime);
        return date >= from && date <= to;
    }

    private static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Contains('"', StringComparison.Ordinal)
            || text.Contains(',', StringComparison.Ordinal)
            || text.Contains('\n', StringComparison.Ordinal))
        {
            return "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        }

        return text;
    }
}
