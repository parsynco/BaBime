namespace InsuHub.Domain.Orders;

public enum PaymentMethod
{
    Online = 0,
    Offline = 1,
}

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

    public PaymentMethod Method { get; private set; } = PaymentMethod.Online;
    public string Leg { get; private set; } = "customer_to_tenant";
    public Guid? VerifiedByAccountantId { get; private set; }
    public DateTimeOffset? AccountantVerifiedAt { get; private set; }

    // Phase 7 fields
    public string? TrackingCode { get; private set; }
    public string? SourceOwnerType { get; private set; }
    public string? SourceCardNumber { get; private set; }
    public string? SourceAccountNumber { get; private set; }
    public string? SourceBankName { get; private set; }
    public Guid? SellerId { get; private set; }
    public string? SellerNameSnapshot { get; private set; }
    public string? SellerPhoneSnapshot { get; private set; }
    public string? SellerEmailSnapshot { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public string? RejectReason { get; private set; }
    public string? ReceiptFileUrl { get; private set; }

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

    public void MarkOffline(Guid sourceAccountId, string leg)
    {
        Method = PaymentMethod.Offline;
        Leg = string.IsNullOrWhiteSpace(leg) ? "customer_to_tenant" : leg;
    }

    public void MarkOffline(string leg, string sourceOwnerType, string? sourceCardNumber, string? sourceAccountNumber, string? sourceBankName)
    {
        Method = PaymentMethod.Offline;
        Leg = string.IsNullOrWhiteSpace(leg) ? "customer_to_tenant" : leg;
        SourceOwnerType = sourceOwnerType;
        SourceCardNumber = sourceCardNumber;
        SourceAccountNumber = sourceAccountNumber;
        SourceBankName = sourceBankName;
    }

    public void MarkAccountantVerified(Guid accountantId, DateTimeOffset now)
    {
        VerifiedByAccountantId = accountantId;
        ApprovedBy = accountantId;
        AccountantVerifiedAt = now;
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

    // Phase 7 setters
    public void SetTrackingCode(string? trackingCode)
    {
        TrackingCode = string.IsNullOrWhiteSpace(trackingCode) ? null : trackingCode.Trim();
    }

    public void SetSourceInfo(string? ownerType, string? cardNumber, string? accountNumber, string? bankName)
    {
        SourceOwnerType = ownerType;
        SourceCardNumber = cardNumber;
        SourceAccountNumber = accountNumber;
        SourceBankName = bankName;
    }

    public void SetSellerSnapshot(Guid? sellerId, string? name, string? phone, string? email)
    {
        SellerId = sellerId;
        SellerNameSnapshot = name;
        SellerPhoneSnapshot = phone;
        SellerEmailSnapshot = email;
    }

    public void SetReceiptFileUrl(string? url)
    {
        ReceiptFileUrl = url;
    }

    public void SetRejectReason(string? reason)
    {
        RejectReason = reason;
    }

    public void RegisterOffline(
        string trackingCode,
        string leg,
        string sourceOwnerType,
        string? sourceCardNumber,
        string? sourceAccountNumber,
        string? sourceBankName,
        Guid? sellerId,
        string? sellerName,
        string? sellerPhone,
        string? sellerEmail,
        string? receiptFileUrl)
    {
        Method = PaymentMethod.Offline;
        TrackingCode = string.IsNullOrWhiteSpace(trackingCode) ? null : trackingCode.Trim();
        Leg = string.IsNullOrWhiteSpace(leg) ? "customer_to_tenant" : leg;
        SourceOwnerType = sourceOwnerType;
        SourceCardNumber = sourceCardNumber;
        SourceAccountNumber = sourceAccountNumber;
        SourceBankName = sourceBankName;
        SellerId = sellerId;
        SellerNameSnapshot = sellerName;
        SellerPhoneSnapshot = sellerPhone;
        SellerEmailSnapshot = sellerEmail;
        ReceiptFileUrl = receiptFileUrl;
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
        string? refundReferenceId,
        PaymentMethod method = PaymentMethod.Online,
        string? leg = null,
        Guid? verifiedByAccountantId = null,
        DateTimeOffset? accountantVerifiedAt = null,
        string? trackingCode = null,
        string? sourceOwnerType = null,
        string? sourceCardNumber = null,
        string? sourceAccountNumber = null,
        string? sourceBankName = null,
        Guid? sellerId = null,
        string? sellerNameSnapshot = null,
        string? sellerPhoneSnapshot = null,
        string? sellerEmailSnapshot = null,
        Guid? approvedBy = null,
        string? rejectReason = null,
        string? receiptFileUrl = null)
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
            Method = method,
            Leg = leg ?? "customer_to_tenant",
            VerifiedByAccountantId = verifiedByAccountantId,
            AccountantVerifiedAt = accountantVerifiedAt,
            TrackingCode = trackingCode,
            SourceOwnerType = sourceOwnerType,
            SourceCardNumber = sourceCardNumber,
            SourceAccountNumber = sourceAccountNumber,
            SourceBankName = sourceBankName,
            SellerId = sellerId,
            SellerNameSnapshot = sellerNameSnapshot,
            SellerPhoneSnapshot = sellerPhoneSnapshot,
            SellerEmailSnapshot = sellerEmailSnapshot,
            ApprovedBy = approvedBy ?? verifiedByAccountantId,
            RejectReason = rejectReason,
            ReceiptFileUrl = receiptFileUrl,
        };
    }
}