namespace InsuHub.Application.Billing;

/// <summary> VAT.</summary>
public sealed class InvoiceOptions
{
    public const string SectionName = "Billing";

    /// <summary> SaaS (FR-BIZ-007).</summary>
    public int VatPercent { get; set; } = 10;

    /// <summary>FR-BIZ-017: consecutive failed invoices that suspend a subscription.</summary>
    public int SuspensionThreshold { get; set; } = 3;

    /// <summary>FR-BIZ-016: default trial length for new subscriptions.</summary>
    public int TrialDays { get; set; } = 14;

    /// <summary>FR-BIZ-014: days before period end to send the first renewal reminder.</summary>
    public int ReminderDays { get; set; } = 7;
}
