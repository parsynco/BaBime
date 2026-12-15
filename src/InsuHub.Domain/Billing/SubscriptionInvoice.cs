namespace InsuHub.Domain.Billing;

/// <summary> (FR-BIZ-005).</summary>
public static class InvoiceLineKinds
{
    public const string Subscription = "subscription";
    public const string PeriodDiscount = "period_discount";
    public const string ContractDiscount = "contract_discount";
    public const string Consumption = "consumption";
    public const string AddOn = "add_on";
    public const string Vat = "vat";
    public const string SetupFee = "setup_fee";
    public const string LoyaltyDiscount = "loyalty_discount";
    public const string ProRataCredit = "prorata_credit";
}

/// <summary>.</summary>
public sealed record InvoiceLine(string Kind, string Title, long Amount);

/// <summary>
///: +.
/// () invariant « = ».
/// </summary>
public sealed record InvoiceTotals(
    IReadOnlyList<InvoiceLine> Lines,
    long SubscriptionAmount,
    long PeriodDiscount,
    long ConsumptionAmount,
    long AddOnAmount,
    long VatAmount,
    long TotalAmount,
    long ContractDiscount = 0,
    long SetupFeeAmount = 0,
    long LoyaltyDiscount = 0,
    long ProRataCredit = 0);

/// <summary>
/// Subscription invoice (FR-BIZ-005/007/008/025):
/// / SaaS.
/// bigint float.
/// </summary>
public static class SubscriptionInvoiceCalculator
{
    public static InvoiceTotals Calculate(
        SubscriptionPlan plan,
        string billingPeriod,
        int vatPercent,
        long consumptionAmount = 0,
        long addOnAmount = 0,
        int contractDiscountPercent = 0,
        long setupFeeAmount = 0,
        long proRataCredit = 0,
        int loyaltyDiscountPercent = 0)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (!TenantSubscription.IsValidPeriod(billingPeriod))
        {
            throw new ArgumentException("Billing period is not supported.", nameof(billingPeriod));
        }

        if (vatPercent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(vatPercent), "VAT percent must be between 0 and 100.");
        }

        if (consumptionAmount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(consumptionAmount), "Consumption amount cannot be negative.");
        }

        if (addOnAmount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(addOnAmount), "Add-on amount cannot be negative.");
        }

        if (setupFeeAmount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(setupFeeAmount), "Setup fee cannot be negative.");
        }

        if (proRataCredit < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(proRataCredit), "Pro-rata credit cannot be negative.");
        }

        if (loyaltyDiscountPercent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(loyaltyDiscountPercent), "Loyalty discount must be 0-100.");
        }

        var period = billingPeriod.Trim().ToLowerInvariant();
        var subscriptionAmount = period switch
        {
            BillingPeriods.Quarterly => plan.MonthlyPrice * 3,
            BillingPeriods.Yearly => plan.AnnualPrice > 0 ? plan.AnnualPrice : plan.MonthlyPrice * 12,
            _ => plan.MonthlyPrice,
        };

        if (contractDiscountPercent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(contractDiscountPercent), "Contract discount must be between 0 and 100.");
        }

        var discountPercent = (long)plan.DiscountPercentFor(period);
        var periodDiscount = subscriptionAmount * discountPercent / 100;
        var contractDiscount = (subscriptionAmount - periodDiscount) * contractDiscountPercent / 100;
        // FR-BIZ-011: period + contract + loyalty accumulated discount is capped at 30 percent of the subscription amount.
        var cap = subscriptionAmount * 30 / 100;
        var loyaltyBudget = Math.Max(0, cap - periodDiscount - contractDiscount);
        var loyaltyDiscount = Math.Min(
            (subscriptionAmount - periodDiscount - contractDiscount) * loyaltyDiscountPercent / 100,
            loyaltyBudget);
        var effectiveProRataCredit = Math.Min(proRataCredit, Math.Max(0,
            subscriptionAmount - periodDiscount - contractDiscount - loyaltyDiscount + consumptionAmount + addOnAmount + setupFeeAmount));
        var taxableBase = subscriptionAmount - periodDiscount - contractDiscount - loyaltyDiscount + consumptionAmount + addOnAmount + setupFeeAmount - effectiveProRataCredit;
        var vatAmount = taxableBase * vatPercent / 100;
        var totalAmount = taxableBase + vatAmount;

        var lines = new List<InvoiceLine>
        {
            new(
                InvoiceLineKinds.Subscription,
                $"اشتراک پلن «{plan.Name}» ({BillingPeriods.DisplayName(period)})",
                subscriptionAmount),
        };

        if (periodDiscount > 0)
        {
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.PeriodDiscount,
                $"تخفیف دوره {BillingPeriods.DisplayName(period)} ({discountPercent}٪)",
                -periodDiscount));
        }

        if (contractDiscount > 0)
        {
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.ContractDiscount,
                $"تخفیف قراردادی ({contractDiscountPercent}٪)",
                -contractDiscount));
        }

        if (loyaltyDiscount > 0)
        {
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.LoyaltyDiscount,
                $"تخفیف وفاداری ({loyaltyDiscountPercent}٪)",
                -loyaltyDiscount));
        }

        if (effectiveProRataCredit > 0)
        {
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.ProRataCredit,
                "اعتبار نسبی دوره قبل",
                -effectiveProRataCredit));
        }

        if (consumptionAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.Consumption, "مصرف مازاد بر سقف پلن", consumptionAmount));
        }

        if (addOnAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.AddOn, "خدمات ارزش‌افزوده", addOnAmount));
        }

        if (setupFeeAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.SetupFee, "هزینه راه‌اندازی", setupFeeAmount));
        }

        if (vatAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.Vat, $"مالیات بر ارزش افزوده ({vatPercent}٪)", vatAmount));
        }

        if (lines.Sum(line => line.Amount) != totalAmount)
        {
            throw new InvalidOperationException("Invoice lines do not add up to the total amount.");
        }

        return new InvoiceTotals(
            lines,
            subscriptionAmount,
            periodDiscount,
            consumptionAmount,
            addOnAmount,
            vatAmount,
            totalAmount,
            contractDiscount,
            setupFeeAmount,
            loyaltyDiscount,
            effectiveProRataCredit);
    }
}

public enum SubscriptionInvoiceStatus
{
    Issued = 0,
    Paid = 1,
    Failed = 2,
    Void = 3,
}

/// <summary>
/// Tenant subscription (FR-BIZ-005/025).
/// invariance.
/// </summary>
public sealed class SubscriptionInvoice
{
    private SubscriptionInvoice()
    {
    }

    public Guid Id { get; private set; }

    /// <summary> INV-.</summary>
    public long Number { get; private set; }

    public string TenantCode { get; private set; } = string.Empty;

    public string PlanCode { get; private set; } = string.Empty;

    public string PlanName { get; private set; } = string.Empty;

    public string BillingPeriod { get; private set; } = BillingPeriods.Monthly;

    public DateOnly PeriodStart { get; private set; }

    public DateOnly PeriodEnd { get; private set; }

    public int VatPercent { get; private set; }

    public long SubscriptionAmount { get; private set; }

    public long PeriodDiscount { get; private set; }

    /// <summary>FR-BIZ-011: negotiated contract discount separate from the public period discount.</summary>
    public long ContractDiscount { get; private set; }

    public long ConsumptionAmount { get; private set; }

    public long AddOnAmount { get; private set; }

    public long SetupFeeAmount { get; private set; }

    public long LoyaltyDiscount { get; private set; }

    public long ProRataCredit { get; private set; }


    public long VatAmount { get; private set; }

    public long TotalAmount { get; private set; }

    public DateTimeOffset IssuedAt { get; private set; }

    public DateTimeOffset DueAt { get; private set; }

    public SubscriptionInvoiceStatus Status { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public DateTimeOffset? FailedAt { get; private set; }

    public string? FailureReason { get; private set; }

    public bool IsOverdue(DateTimeOffset now) =>
        Status == SubscriptionInvoiceStatus.Issued && now >= DueAt;

    public string InvoiceNo => $"INV-{Number:D6}";

    public IReadOnlyList<InvoiceLine> Lines => BuildLines();

    public static SubscriptionInvoice Issue(
        long number,
        string tenantCode,
        SubscriptionPlan plan,
        string billingPeriod,
        DateOnly periodStart,
        InvoiceTotals totals,
        int vatPercent,
        DateTimeOffset issuedAt)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(totals);

        if (number <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(number), "Invoice number must be positive.");
        }

        var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        if (code.Length == 0)
        {
            throw new ArgumentException("Tenant code is required.", nameof(tenantCode));
        }

        var period = (billingPeriod ?? string.Empty).Trim().ToLowerInvariant();
        if (!TenantSubscription.IsValidPeriod(period))
        {
            throw new ArgumentException("Billing period is not supported.", nameof(billingPeriod));
        }

        return new SubscriptionInvoice
        {
            Id = Guid.NewGuid(),
            Number = number,
            TenantCode = code,
            PlanCode = plan.Code,
            PlanName = plan.Name,
            BillingPeriod = period,
            PeriodStart = periodStart,
            PeriodEnd = PeriodEndOf(periodStart, period),
            VatPercent = vatPercent,
            SubscriptionAmount = totals.SubscriptionAmount,
            PeriodDiscount = totals.PeriodDiscount,
            ContractDiscount = totals.ContractDiscount,
            ConsumptionAmount = totals.ConsumptionAmount,
            AddOnAmount = totals.AddOnAmount,
            SetupFeeAmount = totals.SetupFeeAmount,
            LoyaltyDiscount = totals.LoyaltyDiscount,
            ProRataCredit = totals.ProRataCredit,
            VatAmount = totals.VatAmount,
            TotalAmount = totals.TotalAmount,
            IssuedAt = issuedAt,
            DueAt = issuedAt.AddDays(7),
            Status = SubscriptionInvoiceStatus.Issued,
        };
    }

    /// <summary>FR-BIZ-013: marks an issued invoice as settled.</summary>
    public void MarkPaid(DateTimeOffset now)
    {
        if (Status == SubscriptionInvoiceStatus.Paid)
        {
            return;
        }

        if (Status != SubscriptionInvoiceStatus.Issued)
        {
            throw new InvalidOperationException($"Invoice cannot be paid from state {Status}.");
        }

        Status = SubscriptionInvoiceStatus.Paid;
        PaidAt = now;
    }

    /// <summary>FR-BIZ-017: records a failed collection attempt.</summary>
    public void MarkFailed(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status is not (SubscriptionInvoiceStatus.Issued or SubscriptionInvoiceStatus.Failed))
        {
            return;
        }

        Status = SubscriptionInvoiceStatus.Failed;
        FailureReason = reason.Trim();
        FailedAt = now;
    }

    public void Void(string reason, DateTimeOffset now)
    {
        if (Status == SubscriptionInvoiceStatus.Paid)
        {
            throw new InvalidOperationException("A paid invoice cannot be voided.");
        }

        Status = SubscriptionInvoiceStatus.Void;
        FailureReason = reason.Trim();
        FailedAt = now;
    }

    /// <summary>.</summary>
    public static DateOnly PeriodEndOf(DateOnly periodStart, string billingPeriod) =>
        billingPeriod.Trim().ToLowerInvariant() switch
        {
            BillingPeriods.Quarterly => periodStart.AddMonths(3).AddDays(-1),
            BillingPeriods.Yearly => periodStart.AddYears(1).AddDays(-1),
            _ => periodStart.AddMonths(1).AddDays(-1),
        };

    private List<InvoiceLine> BuildLines()
    {
        var lines = new List<InvoiceLine>
        {
            new(
                InvoiceLineKinds.Subscription,
                $"اشتراک پلن «{PlanName}» ({BillingPeriods.DisplayName(BillingPeriod)})",
                SubscriptionAmount),
        };

        if (PeriodDiscount > 0)
        {
            var discountPercent = SubscriptionAmount > 0
                ? PeriodDiscount * 100 / SubscriptionAmount
                : 0;
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.PeriodDiscount,
                $"تخفیف دوره {BillingPeriods.DisplayName(BillingPeriod)} ({discountPercent}٪)",
                -PeriodDiscount));
        }

        if (ContractDiscount > 0)
        {
            var percent = SubscriptionAmount - PeriodDiscount > 0
                ? ContractDiscount * 100 / (SubscriptionAmount - PeriodDiscount)
                : 0;
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.ContractDiscount,
                $"تخفیف قراردادی ({percent}٪)",
                -ContractDiscount));
        }

        if (LoyaltyDiscount > 0)
        {
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.LoyaltyDiscount,
                "تخفیف وفاداری",
                -LoyaltyDiscount));
        }

        if (ProRataCredit > 0)
        {
            lines.Add(new InvoiceLine(
                InvoiceLineKinds.ProRataCredit,
                "اعتبار نسبی دوره قبل",
                -ProRataCredit));
        }

        if (ConsumptionAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.Consumption, "مصرف مازاد بر سقف پلن", ConsumptionAmount));
        }

        if (AddOnAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.AddOn, "خدمات ارزش‌افزوده", AddOnAmount));
        }

        if (SetupFeeAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.SetupFee, "هزینه راه‌اندازی", SetupFeeAmount));
        }

        if (VatAmount > 0)
        {
            lines.Add(new InvoiceLine(InvoiceLineKinds.Vat, $"مالیات بر ارزش افزوده ({VatPercent}٪)", VatAmount));
        }

        return lines;
    }
}
