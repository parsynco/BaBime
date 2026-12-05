namespace InsuHub.Application.Billing;

/// <summary>FR-BIZ-010: one-month credit for the referrer and the referred tenant.</summary>
public enum ReferralStatus
{
    Pending = 0,
    Credited = 1,
}

public sealed class TenantReferral
{
    public Guid Id { get; private set; }

    public string ReferrerTenantCode { get; private set; } = string.Empty;

    public string ReferredTenantCode { get; private set; } = string.Empty;

    public ReferralStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? CreditedAt { get; private set; }

    public static TenantReferral Create(
        string referrerTenantCode,
        string referredTenantCode,
        DateTimeOffset now)
    {
        var referrer = (referrerTenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var referred = (referredTenantCode ?? string.Empty).Trim().ToLowerInvariant();
        if (referrer.Length == 0 || referred.Length == 0 || referrer == referred)
        {
            throw new ArgumentException("Referral tenants must be different and non-empty.");
        }

        return new TenantReferral
        {
            Id = Guid.NewGuid(),
            ReferrerTenantCode = referrer,
            ReferredTenantCode = referred,
            CreatedAt = now,
            Status = ReferralStatus.Pending,
        };
    }

    public void MarkCredited(DateTimeOffset now)
    {
        if (Status == ReferralStatus.Credited)
        {
            return;
        }

        Status = ReferralStatus.Credited;
        CreditedAt = now;
    }
}

public interface IReferralStore
{
    Task<TenantReferral?> FindByReferredAsync(string referredTenantCode, CancellationToken cancellationToken = default);

    Task AddAsync(TenantReferral referral, CancellationToken cancellationToken = default);

    Task SaveAsync(TenantReferral referral, CancellationToken cancellationToken = default);
}

public interface IReferralCreditService
{
    Task<PlanResult> RegisterAsync(
        string referrerTenantCode,
        string referredTenantCode,
        Guid? actorId,
        CancellationToken cancellationToken = default);

    /// <summary>Idempotently credits both tenants after the referred tenant's first paid invoice.</summary>
    Task ApplyAfterFirstPaymentAsync(
        string referredTenantCode,
        CancellationToken cancellationToken = default);

    Task<TenantReferral?> GetForTenantAsync(
        string referredTenantCode,
        CancellationToken cancellationToken = default);
}
