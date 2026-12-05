namespace InsuHub.Domain.Tenancy;

/// <summary>
/// onboarding tenant (FR-ADM-001, T1..T8).
/// T8 tenant active.
/// </summary>
public sealed class TenantOnboarding
{
    public required string TenantCode { get; init; }

    // T1: tenant () -.
    public DateTimeOffset? T1CompletedAt { get; set; }
    public string? LegalName { get; set; }
    public string? NationalId { get; set; }

    // T2:.
    public DateTimeOffset? T2CompletedAt { get; set; }

    // T3: RuleSet ().
    public DateTimeOffset? T3CompletedAt { get; set; }
    /// <summary> tenant (comma-separated JSON CSV).</summary>
    public string? SelectedCompanyCodes { get; set; }
    public string? SelectedRuleSetCode { get; set; }

    // T4:.
    public DateTimeOffset? T4CompletedAt { get; set; }
    public string? PlanCode { get; set; }
    public string? BillingPeriod { get; set; }

    // T5: tenant.
    public DateTimeOffset? T5CompletedAt { get; set; }
    public string? InvitedAdminEmail { get; set; }

    // T6: ().
    public DateTimeOffset? T6CompletedAt { get; set; }

    // T7: sandbox.
    public DateTimeOffset? T7CompletedAt { get; set; }
    public string? SandboxTestNote { get; set; }

    // T8:.
    public DateTimeOffset? T8CompletedAt { get; set; }

    public bool IsComplete => T8CompletedAt is not null;

    public int CompletedStepCount =>
        (T1CompletedAt is not null ? 1 : 0) +
        (T2CompletedAt is not null ? 1 : 0) +
        (T3CompletedAt is not null ? 1 : 0) +
        (T4CompletedAt is not null ? 1 : 0) +
        (T5CompletedAt is not null ? 1 : 0) +
        (T6CompletedAt is not null ? 1 : 0) +
        (T7CompletedAt is not null ? 1 : 0) +
        (T8CompletedAt is not null ? 1 : 0);

    /// <summary> (T1).</summary>
    public bool CanComplete(int step) => step switch
    {
        1 => true,
        2 => T1CompletedAt is not null,
        3 => T2CompletedAt is not null,
        4 => T3CompletedAt is not null,
        5 => T4CompletedAt is not null,
        6 => T5CompletedAt is not null,
        7 => T6CompletedAt is not null,
        8 => T7CompletedAt is not null,
        _ => false,
    };

    public bool IsStepCompleted(int step) => step switch
    {
        1 => T1CompletedAt is not null,
        2 => T2CompletedAt is not null,
        3 => T3CompletedAt is not null,
        4 => T4CompletedAt is not null,
        5 => T5CompletedAt is not null,
        6 => T6CompletedAt is not null,
        7 => T7CompletedAt is not null,
        8 => T8CompletedAt is not null,
        _ => false,
    };
}
