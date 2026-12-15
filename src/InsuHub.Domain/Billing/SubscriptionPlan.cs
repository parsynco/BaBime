namespace InsuHub.Domain.Billing;

/// <summary>
/// (FR-ADM-006.).
/// « » (O7).
/// </summary>
public sealed class SubscriptionPlan
{
    private SubscriptionPlan()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public long MonthlyPrice { get; private set; }

    public long AnnualPrice { get; private set; }

    /// <summary>null.</summary>
    public int? MaxUsers { get; private set; }

    /// <summary>null.</summary>
    public int? MaxCasesPerMonth { get; private set; }

    public int? OcrQuota { get; private set; }

    public int? SmsQuota { get; private set; }

    /// <summary>.</summary>
    public string Modules { get; private set; } = string.Empty;

    /// <summary>Configurable discount for a quarterly commitment (FR-BIZ-008).</summary>
    public int QuarterlyDiscountPercent { get; private set; } = 5;

    /// <summary>Configurable discount for a yearly commitment (FR-BIZ-008).</summary>
    public int YearlyDiscountPercent { get; private set; } = 15;

    /// <summary>One-time setup fee applied on the first subscription invoice (FR-BIZ-021).</summary>
    public long SetupFee { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool HasPrice => MonthlyPrice > 0 || AnnualPrice > 0;

    public IReadOnlyList<string> ModuleList =>
        Modules.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static SubscriptionPlan Create(
        string code,
        string name,
        long monthlyPrice,
        long annualPrice,
        int? maxUsers,
        int? maxCasesPerMonth,
        int? ocrQuota,
        int? smsQuota,
        string? modules,
        bool isActive = true,
        DateTimeOffset? createdAt = null,
        int quarterlyDiscountPercent = 5,
        int yearlyDiscountPercent = 15,
        long setupFee = 0)
    {
        var now = createdAt ?? DateTimeOffset.UtcNow;

        return new SubscriptionPlan
        {
            Code = NormalizeCode(code),
            Name = NormalizeName(name),
            MonthlyPrice = ValidatePrice(monthlyPrice),
            AnnualPrice = ValidatePrice(annualPrice),
            MaxUsers = ValidateLimit(maxUsers),
            MaxCasesPerMonth = ValidateLimit(maxCasesPerMonth),
            OcrQuota = ValidateLimit(ocrQuota),
            SmsQuota = ValidateLimit(smsQuota),
            Modules = NormalizeModules(modules),
            QuarterlyDiscountPercent = ValidateDiscountPercent(quarterlyDiscountPercent),
            YearlyDiscountPercent = ValidateDiscountPercent(yearlyDiscountPercent),
            SetupFee = ValidatePrice(setupFee),
            IsActive = isActive,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void Update(
        string name,
        long monthlyPrice,
        long annualPrice,
        int? maxUsers,
        int? maxCasesPerMonth,
        int? ocrQuota,
        int? smsQuota,
        string? modules,
        DateTimeOffset? updatedAt = null,
        int quarterlyDiscountPercent = 5,
        int yearlyDiscountPercent = 15,
        long setupFee = 0)
    {
        Name = NormalizeName(name);
        MonthlyPrice = ValidatePrice(monthlyPrice);
        AnnualPrice = ValidatePrice(annualPrice);
        MaxUsers = ValidateLimit(maxUsers);
        MaxCasesPerMonth = ValidateLimit(maxCasesPerMonth);
        OcrQuota = ValidateLimit(ocrQuota);
        SmsQuota = ValidateLimit(smsQuota);
        Modules = NormalizeModules(modules);
        QuarterlyDiscountPercent = ValidateDiscountPercent(quarterlyDiscountPercent);
        YearlyDiscountPercent = ValidateDiscountPercent(yearlyDiscountPercent);
        SetupFee = ValidatePrice(setupFee);
        UpdatedAt = updatedAt ?? DateTimeOffset.UtcNow;
    }

    /// <summary>Period discount is a plan setting, not a hard-coded billing constant.</summary>
    public int DiscountPercentFor(string? period) => (period ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        BillingPeriods.Quarterly => QuarterlyDiscountPercent,
        BillingPeriods.Yearly => YearlyDiscountPercent,
        _ => 0,
    };

    public void SetActive(bool active, DateTimeOffset? updatedAt = null)
    {
        IsActive = active;
        UpdatedAt = updatedAt ?? DateTimeOffset.UtcNow;
    }

    public static string NormalizeCode(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 40
            || !normalized.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
        {
            throw new ArgumentException("Plan code must be 2-40 lowercase letters, digits or dashes.", nameof(code));
        }

        return normalized;
    }

    private static string NormalizeName(string? name)
    {
        var normalized = (name ?? string.Empty).Trim();
        if (normalized.Length is < 2 or > 120)
        {
            throw new ArgumentException("Plan name must be 2-120 characters.", nameof(name));
        }

        return normalized;
    }

    private static long ValidatePrice(long price)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(price);
        return price;
    }

    private static int? ValidateLimit(int? limit)
    {
        if (limit is null)
        {
            return null;
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit.Value);
        return limit;
    }

    private static int ValidateDiscountPercent(int percent)
    {
        if (percent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(percent), "Discount percent must be between 0 and 100.");
        }

        return percent;
    }

    private static string NormalizeModules(string? modules)
    {
        var list = (modules ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(module => module.ToLowerInvariant())
            .Where(module => module.Length is > 0 and <= 40)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        return string.Join(',', list);
    }
}

/// <summary>
/// tenant (FR-BIZ-001). per tenant
/// T4 wizard onboarding.
/// </summary>
public sealed class TenantSubscription
{
    private TenantSubscription()
    {
    }

    public string TenantCode { get; private set; } = string.Empty;

    public string PlanCode { get; private set; } = string.Empty;

    public string BillingPeriod { get; private set; } = BillingPeriods.Monthly;

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>FR-BIZ-011: negotiated tenant discount applied after the public period discount.</summary>
    public int ContractDiscountPercent { get; private set; }

    /// <summary>FR-BIZ-016: free trial end; null means this subscription has no trial.</summary>
    public DateTimeOffset? TrialEndsAt { get; private set; }

    /// <summary>FR-BIZ-013: whether the next period is invoiced automatically.</summary>
    public bool AutoRenew { get; private set; } = true;

    public DateOnly? CurrentPeriodEnd { get; private set; }

    /// <summary>FR-BIZ-017: number of consecutive failed invoices.</summary>
    public int FailedInvoiceCount { get; private set; }

    public DateTimeOffset? SuspendedAt { get; private set; }

    public DateTimeOffset? LastReminderAt { get; private set; }

    /// <summary>FR-BIZ-014: last reminder threshold sent (30, 14 or 7 days).</summary>
    public int? ReminderStage { get; private set; }

    /// <summary>FR-BIZ-009: unused prepaid time credit carried to the next invoice after a mid-period plan change.</summary>
    public long PendingProRataCredit { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;

    public bool IsTrialActive(DateTimeOffset now) => TrialEndsAt is { } end && now < end;

    public static TenantSubscription Create(
        string tenantCode,
        string planCode,
        string billingPeriod,
        DateTimeOffset? startedAt = null)
    {
        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        if (code.Length == 0)
        {
            throw new ArgumentException("Tenant code is required.", nameof(tenantCode));
        }

        var normalizedPeriod = NormalizePeriod(billingPeriod);
        var now = startedAt ?? DateTimeOffset.UtcNow;

        return new TenantSubscription
        {
            TenantCode = code,
            PlanCode = SubscriptionPlan.NormalizeCode(planCode),
            BillingPeriod = normalizedPeriod,
            StartedAt = now,
            UpdatedAt = now,
            CurrentPeriodEnd = SubscriptionInvoice.PeriodEndOf(DateOnly.FromDateTime(now.UtcDateTime), normalizedPeriod),
        };
    }

    public void ChangePlan(string planCode, string billingPeriod, DateTimeOffset? updatedAt = null)
    {
        PlanCode = SubscriptionPlan.NormalizeCode(planCode);
        BillingPeriod = NormalizePeriod(billingPeriod);
        CurrentPeriodEnd ??= SubscriptionInvoice.PeriodEndOf(
            DateOnly.FromDateTime((updatedAt ?? DateTimeOffset.UtcNow).UtcDateTime),
            BillingPeriod);
        UpdatedAt = updatedAt ?? DateTimeOffset.UtcNow;
    }

    /// <summary>FR-BIZ-023: plan changes apply immediately to quota and module checks.</summary>
    public void Upgrade(string planCode, DateTimeOffset now) =>
        ChangePlan(planCode, BillingPeriod, now);

    /// <summary>FR-BIZ-009: adds a pro-rata credit left over from a mid-period plan change.</summary>
    public void AddProRataCredit(long credit, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(credit);
        PendingProRataCredit += credit;
        UpdatedAt = now;
    }

    /// <summary>Takes the pending pro-rata credit so the next invoice consumes it exactly once.</summary>
    public long TakeProRataCredit(DateTimeOffset now)
    {
        var credit = PendingProRataCredit;
        PendingProRataCredit = 0;
        UpdatedAt = now;
        return credit;
    }

    /// <summary>FR-BIZ-012: loyalty discount applies once the subscription is at least 12 months old.</summary>
    public bool IsLoyaltyEligible(DateTimeOffset now) => now >= StartedAt.AddMonths(12);

    public void SetContractDiscount(int percent, DateTimeOffset now)
    {
        // FR-BIZ-011: the accumulated contract discount is capped at 30 percent.
        if (percent is < 0 or > 30)
        {
            throw new ArgumentOutOfRangeException(nameof(percent), "Contract discount must be between 0 and 30.");
        }

        ContractDiscountPercent = percent;
        UpdatedAt = now;
    }

    public void StartTrial(DateTimeOffset endsAt, DateTimeOffset now)
    {
        if (endsAt <= now)
        {
            throw new ArgumentOutOfRangeException(nameof(endsAt), "Trial must end in the future.");
        }

        TrialEndsAt = endsAt;
        UpdatedAt = now;
    }

    /// <summary>FR-BIZ-016: converts an expired trial into a billable period immediately.</summary>
    public void EndTrial(DateTimeOffset now)
    {
        if (TrialEndsAt is null)
        {
            return;
        }

        TrialEndsAt = null;
        CurrentPeriodEnd = DateOnly.FromDateTime(now.UtcDateTime);
        UpdatedAt = now;
    }

    public void SetAutoRenew(bool enabled, DateTimeOffset now)
    {
        AutoRenew = enabled;
        UpdatedAt = now;
    }

    public void AdvancePeriod(DateTimeOffset now)
    {
        var start = CurrentPeriodEnd?.AddDays(1)
            ?? DateOnly.FromDateTime(now.UtcDateTime);
        CurrentPeriodEnd = SubscriptionInvoice.PeriodEndOf(start, BillingPeriod);
        ReminderStage = null;
        LastReminderAt = null;
        UpdatedAt = now;
    }

    public void RecordInvoicePaid(DateTimeOffset now)
    {
        FailedInvoiceCount = 0;
        SuspendedAt = null;
        UpdatedAt = now;
    }

    /// <summary>FR-BIZ-010: one free month for referral credit.</summary>
    public void GrantFreeMonth(DateTimeOffset now)
    {
        CurrentPeriodEnd = (CurrentPeriodEnd ?? DateOnly.FromDateTime(now.UtcDateTime)).AddDays(30);
        UpdatedAt = now;
    }

    /// <summary>FR-BIZ-017: suspends the subscription after the configured consecutive failures.</summary>
    public void RecordInvoiceFailed(DateTimeOffset now, int suspensionThreshold = 3)
    {
        FailedInvoiceCount++;
        if (FailedInvoiceCount >= Math.Max(1, suspensionThreshold))
        {
            SuspendedAt = now;
        }

        UpdatedAt = now;
    }

    public void Resume(DateTimeOffset now)
    {
        SuspendedAt = null;
        FailedInvoiceCount = 0;
        UpdatedAt = now;
    }

    public void RecordReminder(DateTimeOffset now, int? stage = null)
    {
        LastReminderAt = now;
        ReminderStage = stage ?? ReminderStage;
        UpdatedAt = now;
    }

    public static bool IsValidPeriod(string? period) =>
        BillingPeriods.All.Contains((period ?? string.Empty).Trim().ToLowerInvariant(), StringComparer.Ordinal);

    private static string NormalizePeriod(string? period)
    {
        var normalized = (period ?? string.Empty).Trim().ToLowerInvariant();
        if (!IsValidPeriod(normalized))
        {
            throw new ArgumentException("Billing period must be monthly, quarterly or yearly.", nameof(period));
        }

        return normalized;
    }
}

public static class BillingPeriods
{
    public const string Monthly = "monthly";
    public const string Quarterly = "quarterly";
    public const string Yearly = "yearly";

    public static readonly string[] All = [Monthly, Quarterly, Yearly];

    public static string DisplayName(string? period) => period switch
    {
        Monthly => "ماهانه",
        Quarterly => "فصلی",
        Yearly => "سالانه",
        _ => "—",
    };


}
