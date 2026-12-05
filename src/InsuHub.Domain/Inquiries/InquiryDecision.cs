namespace InsuHub.Domain.Inquiries;

public enum InquiryStatus
{
    /// <summary>.</summary>
    Running = 0,

    /// <summary>.</summary>
    Completed = 1,
}

/// <summary>.</summary>
public enum InquiryDecisionOutcome
{
    /// <summary>.</summary>
    Approved = 0,

    /// <summary> ().</summary>
    NeedsCorrection = 1,

    /// <summary> ().</summary>
    Referred = 2,

    /// <summary> ().</summary>
    Rejected = 3,

    /// <summary>.</summary>
    PendingProvider = 4,
}

/// <summary>
/// /.
/// </summary>
public sealed record InquiryDecisionReason(string Code, string Message);

public sealed record InquiryDecision(
    InquiryDecisionOutcome Outcome,
    IReadOnlyList<InquiryDecisionReason> Reasons,
    int NoClaimDiscountPercent,
    DateTimeOffset DecidedAt)
{
    public bool CanContinueToQuotes => Outcome == InquiryDecisionOutcome.Approved;

    /// <summary>.</summary>
    public bool CanRetryLater => Outcome == InquiryDecisionOutcome.PendingProvider;
}
