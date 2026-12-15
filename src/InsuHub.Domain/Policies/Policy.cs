namespace InsuHub.Domain.Policies;

public enum PolicyStatus
{
    Active = 0,
    Cancelled = 1,
    Endorsed = 2,
    Expired = 3,
}

public enum IssueMode
{
    Auto = 0,
    Manual = 1,
}

/// <summary>
/// (FR-POL-001/005). per
/// </summary>
public sealed class Policy
{
    public Policy(
        Guid id,
        string tenantCode,
        string orderId,
        Guid customerId,
        string companyCode,
        string companyName,
        string policyNumber,
        string? trackingCode,
        string productCode,
        DateOnly startsAt,
        DateOnly endsAt,
        DateTimeOffset issuedAt,
        IssueMode issueMode,
        string? vehiclePlate = null,
        string? ownerNationalId = null,
        long premiumAmount = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
        if (endsAt <= startsAt)
        {
            throw new ArgumentOutOfRangeException(nameof(endsAt), "Policy must end after it starts.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(premiumAmount);

        Id = id;
        TenantCode = tenantCode;
        OrderId = orderId;
        CustomerId = customerId;
        CompanyCode = companyCode;
        CompanyName = companyName;
        PolicyNumber = policyNumber;
        TrackingCode = trackingCode;
        ProductCode = productCode;
        StartsAt = startsAt;
        EndsAt = endsAt;
        IssuedAt = issuedAt;
        IssueMode = issueMode;
        VehiclePlate = vehiclePlate;
        OwnerNationalId = ownerNationalId;
        PremiumAmount = premiumAmount;
        Status = PolicyStatus.Active;
    }

    public Guid Id { get; }
    public string TenantCode { get; }
    public string OrderId { get; }
    public Guid CustomerId { get; }
    public string CompanyCode { get; }
    public string CompanyName { get; }
    public string PolicyNumber { get; }
    public string? TrackingCode { get; }
    public string ProductCode { get; }
    public DateOnly StartsAt { get; }
    public DateOnly EndsAt { get; }
    public DateTimeOffset IssuedAt { get; }
    public IssueMode IssueMode { get; }

    /// <summary> (FR-POL-001).</summary>
    public string? VehiclePlate { get; private set; }

    public string? OwnerNationalId { get; private set; }

    /// <summary>.</summary>
    public long PremiumAmount { get; }
    public PolicyStatus Status { get; private set; }
    public string? CancellationReason { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public int EndorsementCount { get; private set; }
    public DateTimeOffset? LastEndorsedAt { get; private set; }

    /// <summary>FR-POL-007: last status code reported by the insurer adapter.</summary>
    public string? InsurerStatus { get; private set; }

    public DateTimeOffset? InsurerStatusCheckedAt { get; private set; }

    public bool IsActiveAt(DateTimeOffset now) =>
        (Status is PolicyStatus.Active or PolicyStatus.Endorsed)
        && DateOnly.FromDateTime(now.UtcDateTime) < EndsAt;

    /// <summary>FR-POL-007: records the insurer-reported status when it differs from the stored one.</summary>
    public bool ApplyInsurerStatus(string? insurerStatus, DateTimeOffset? checkedAt)
    {
        var normalized = (insurerStatus ?? string.Empty).Trim();
        if (normalized.Length == 0 || string.Equals(normalized, "unknown", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        InsurerStatusCheckedAt = checkedAt ?? InsurerStatusCheckedAt;
        if (string.Equals(InsurerStatus, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        InsurerStatus = normalized;
        return true;
    }

    /// <summary>FR-POL-006: cancels an active policy and records why it was cancelled.</summary>
    public void Cancel(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status == PolicyStatus.Cancelled)
        {
            return;
        }

        if (Status is not (PolicyStatus.Active or PolicyStatus.Endorsed))
        {
            throw new InvalidOperationException($"Policy cannot be cancelled from state {Status}.");
        }

        Status = PolicyStatus.Cancelled;
        CancellationReason = reason.Trim();
        CancelledAt = now;
    }

    /// <summary>FR-POL-006: updates policy holder/vehicle data and keeps the policy active.</summary>
    public void Endorse(string? vehiclePlate, string? ownerNationalId, DateTimeOffset now)
    {
        var plate = string.IsNullOrWhiteSpace(vehiclePlate) ? VehiclePlate : vehiclePlate.Trim();
        var owner = string.IsNullOrWhiteSpace(ownerNationalId) ? OwnerNationalId : ownerNationalId.Trim();

        if (string.Equals(plate, VehiclePlate, StringComparison.Ordinal)
            && string.Equals(owner, OwnerNationalId, StringComparison.Ordinal))
        {
            throw new ArgumentException("At least one policy field must change.", nameof(vehiclePlate));
        }

        if (Status is not (PolicyStatus.Active or PolicyStatus.Endorsed))
        {
            throw new InvalidOperationException($"Policy cannot be endorsed from state {Status}.");
        }

        VehiclePlate = plate;
        OwnerNationalId = owner;
        Status = PolicyStatus.Endorsed;
        EndorsementCount++;
        LastEndorsedAt = now;
    }

    /// <summary>
    /// Rehydrates a persisted policy.
    /// Persistence layer only; business transitions must use domain methods.
    /// </summary>
    public static Policy Restore(
        Guid id,
        string tenantCode,
        string orderId,
        Guid customerId,
        string companyCode,
        string companyName,
        string policyNumber,
        string? trackingCode,
        string productCode,
        DateOnly startsAt,
        DateOnly endsAt,
        DateTimeOffset issuedAt,
        IssueMode issueMode,
        string? vehiclePlate,
        string? ownerNationalId,
        long premiumAmount,
        PolicyStatus status,
        string? cancellationReason = null,
        DateTimeOffset? cancelledAt = null,
        int endorsementCount = 0,
        DateTimeOffset? lastEndorsedAt = null,
        string? insurerStatus = null,
        DateTimeOffset? insurerStatusCheckedAt = null)
    {
        return new Policy(
            id,
            tenantCode,
            orderId,
            customerId,
            companyCode,
            companyName,
            policyNumber,
            trackingCode,
            productCode,
            startsAt,
            endsAt,
            issuedAt,
            issueMode,
            vehiclePlate,
            ownerNationalId,
            premiumAmount)
        {
            Status = status,
            CancellationReason = cancellationReason,
            CancelledAt = cancelledAt,
            EndorsementCount = endorsementCount,
            LastEndorsedAt = lastEndorsedAt,
            InsurerStatus = insurerStatus,
            InsurerStatusCheckedAt = insurerStatusCheckedAt,
        };
    }
}
