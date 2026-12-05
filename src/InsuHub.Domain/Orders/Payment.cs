namespace InsuHub.Domain.Orders;

public enum PaymentStatus
{
    Initiated = 0,
    Redirected = 1,
    Verified = 2,
    Failed = 3,
    Cancelled = 4,
    Refunded = 5,
}

/// <summary>
/// (.).
/// callback (FR-PAY-002).
/// </summary>
public sealed class Payment
{
    public Payment(
        Guid id,
        string tenantCode,
        string orderId,
        string gateway,
        long amount,
        string idempotencyKey,
        DateTimeOffset createdAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));

        Id = id;
        TenantCode = tenantCode;
        OrderId = orderId;
        Gateway = gateway;
        Amount = amount;
        IdempotencyKey = idempotencyKey;
        CreatedAt = createdAt;
        Status = PaymentStatus.Initiated;
    }

    public Guid Id { get; }
    public string TenantCode { get; }
    public string OrderId { get; }
    public string Gateway { get; }
    public long Amount { get; }
    public string IdempotencyKey { get; }
    public PaymentStatus Status { get; private set; }
    public string? Authority { get; private set; }
    public string? ReferenceId { get; private set; }
    public string? FailureCode { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public DateTimeOffset? RefundedAt { get; private set; }
    public string? RefundReferenceId { get; private set; }

    public bool IsSettled => Status is PaymentStatus.Verified or PaymentStatus.Refunded;

    public void MarkRedirected(string authority)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        if (Status != PaymentStatus.Initiated) return;

        Authority = authority;
        Status = PaymentStatus.Redirected;
    }

    public void MarkVerified(string referenceId, long verifiedAmount, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceId);

        if (Status == PaymentStatus.Verified) return;
        if (Status != PaymentStatus.Redirected)
        {
            throw new InvalidOperationException($"Payment cannot be verified from state {Status}.");
        }

        if (verifiedAmount != Amount)
        {
            throw new InvalidOperationException("Verified amount does not match the payment amount.");
        }

        Status = PaymentStatus.Verified;
        VerifiedAt = now;
        ReferenceId = referenceId;
    }

    public void MarkFailed(string failureCode)
    {
        if (IsSettled) return;

        Status = PaymentStatus.Failed;
        FailureCode = failureCode;
    }

    public void Cancel()
    {
        if (IsSettled || Status == PaymentStatus.Failed) return;
        Status = PaymentStatus.Cancelled;
    }

    /// <summary>
    /// Rehydrates a persisted payment in its current state.
    /// Persistence layer only; state changes must go through the domain methods.
    /// </summary>
    public static Payment Restore(
        Guid id,
        string tenantCode,
        string orderId,
        string gateway,
        long amount,
        string idempotencyKey,
        DateTimeOffset createdAt,
        PaymentStatus status,
        string? authority,
        string? referenceId,
        string? failureCode,
        DateTimeOffset? verifiedAt,
        DateTimeOffset? refundedAt,
        string? refundReferenceId)
    {
        return new Payment(id, tenantCode, orderId, gateway, amount, idempotencyKey, createdAt)
        {
            Status = status,
            Authority = authority,
            ReferenceId = referenceId,
            FailureCode = failureCode,
            VerifiedAt = verifiedAt,
            RefundedAt = refundedAt,
            RefundReferenceId = refundReferenceId,
        };
    }

    public void MarkRefunded(string refundReferenceId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundReferenceId);

        if (Status == PaymentStatus.Refunded) return;
        if (Status != PaymentStatus.Verified)
        {
            throw new InvalidOperationException($"Payment cannot be refunded from state {Status}.");
        }

        Status = PaymentStatus.Refunded;
        RefundedAt = now;
        RefundReferenceId = refundReferenceId;
    }
}
