namespace InsuHub.Domain.Orders;

public sealed record OrderEvent(
    string Type,
    string? From,
    string To,
    DateTimeOffset At,
    string ActorType = "customer");

/// <summary>
/// Quote (.).
/// </summary>
public sealed class Order
{
    private readonly List<OrderEvent> _events = new();

    public Order(
        string id,
        long orderNo,
        string tenantCode,
        Guid customerId,
        Guid inquiryId,
        Guid quoteId,
        string companyCode,
        string companyName,
        long totalAmount,
        DateTimeOffset createdAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(totalAmount);

        Id = id;
        OrderNo = orderNo;
        TenantCode = tenantCode;
        CustomerId = customerId;
        InquiryId = inquiryId;
        QuoteId = quoteId;
        CompanyCode = companyCode;
        CompanyName = companyName;
        TotalAmount = totalAmount;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        StatusCode = "draft";
        _events.Add(new OrderEvent("order.created", null, "draft", createdAt));
    }

    public string Id { get; }
    public long OrderNo { get; }
    public string TenantCode { get; }
    public Guid CustomerId { get; }
    public Guid InquiryId { get; }
    public Guid QuoteId { get; }
    public string CompanyCode { get; }
    public string CompanyName { get; }
    public long TotalAmount { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? PaymentDeadline { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public Guid? PaymentId { get; private set; }
    public Guid? PolicyId { get; private set; }

    /// <summary>FR-PAY-006: body-liability quote paid together with the main quote.</summary>
    public Guid? AdditionalQuoteId { get; private set; }

    public long AdditionalAmount { get; private set; }

    public Guid? AdditionalPolicyId { get; private set; }
    public string? ReviewReasonCode { get; private set; }
    public string? ReviewNote { get; private set; }
    public string? RejectionReasonCode { get; private set; }
    public string? CancellationReason { get; private set; }

    /// <summary> (FR-EXP-012).</summary>
    public int Version { get; private set; } = 1;

    public Guid? AssignedExpertId { get; private set; }

    public string? AssignedExpertName { get; private set; }

    // Flow v2 fields (plan Phase 3/4)
    public Guid? SellerId { get; private set; }

    public Guid? IssuerId { get; private set; }

    public Guid? AssignedSupportId { get; private set; }

    public string Type { get; private set; } = "standard";

    public string StatusCode { get; private set; } = "pending";

    public string CreatedByRole { get; private set; } = "customer";

    public bool IsCompleted { get; private set; }

    public DateTimeOffset? AssignedAt { get; private set; }

    public DateTimeOffset? SlaBreachedAt { get; private set; }

    public IReadOnlyList<OrderEvent> Events => _events;

    public void SetSellerId(Guid? sellerId) => SellerId = sellerId;

    public void SetIssuerId(Guid? issuerId) => IssuerId = issuerId;

    public void SetAssignedSupportId(Guid? supportId) => AssignedSupportId = supportId;

    public void SetType(string type) => Type = string.IsNullOrWhiteSpace(type) ? Type : type;

    public void SetStatusCode(string statusCode) => StatusCode = string.IsNullOrWhiteSpace(statusCode) ? StatusCode : statusCode;

    public void SetCreatedByRole(string role) => CreatedByRole = string.IsNullOrWhiteSpace(role) ? CreatedByRole : role;

    public void SetCompleted(bool value) => IsCompleted = value;

    public bool IsPaymentWindowOpen(DateTimeOffset now) =>
        StatusCode == "pending_payment" && PaymentDeadline is { } deadline && now < deadline;

    /// <summary>FR-QUOTE-005/FR-PAY-006: adds a second product to the same payable order.</summary>
    public void AddAdditionalCoverage(Guid quoteId, long amount, DateTimeOffset now)
    {
        if (StatusCode != "draft")
        {
            throw new InvalidOperationException("Additional coverage can only be added to a draft order.");
        }

        if (AdditionalQuoteId is not null)
        {
            throw new InvalidOperationException("Additional coverage is already attached to this order.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        AdditionalQuoteId = quoteId;
        AdditionalAmount = amount;
        TotalAmount += amount;
        Touch(now);
        _events.Add(new OrderEvent("order.coverage_added", StatusCode, StatusCode, now));
    }

    /// <summary>draft → pending_payment Quote.</summary>
    public void Accept(DateTimeOffset now, TimeSpan paymentWindow)
    {
        if (StatusCode != "draft") throw new InvalidOperationException("Order is not in draft state.");

        StatusCode = "pending_payment";
        PaymentDeadline = now + paymentWindow;
        Touch(now);
        _events.Add(new OrderEvent("quote.accepted", "draft", StatusCode, now));
    }

    /// <summary>Moves a manual seller order to pending payment.</summary>
    public void MarkPendingPaymentManual(DateTimeOffset now, TimeSpan paymentWindow)
    {
        if (StatusCode != "draft") throw new InvalidOperationException("Order is not in draft state.");
        StatusCode = "pending_payment";
        PaymentDeadline = now + paymentWindow;
        Touch(now);
        _events.Add(new OrderEvent("order.pending_payment", "draft", StatusCode, now, ActorType: "staff"));
    }

    /// <summary>pending_payment → paid.</summary>
    public void MarkPaid(Guid paymentId, DateTimeOffset now)
    {
        if (StatusCode != "pending_payment")
        {
            throw new InvalidOperationException($"Order cannot be paid from state {StatusCode}.");
        }

        if (now >= PaymentDeadline)
        {
            throw new InvalidOperationException("Payment window has expired.");
        }

        StatusCode = "paid";
        PaidAt = now;
        PaymentId = paymentId;
        Touch(now);
        _events.Add(new OrderEvent("payment.verified", "pending_payment", StatusCode, now, ActorType: "integration"));
    }

    /// <summary>
    /// paid → issuing (.) pending_review → issuing (FR-EXP-004).
    /// </summary>
    public void StartIssuing(DateTimeOffset now, string actorType = "integration")
    {
        if (StatusCode is not ("paid" or "pending_review"))
        {
            throw new InvalidOperationException($"Order cannot enter issuing from state {StatusCode}.");
        }

        var from = StatusCode;
        StatusCode = "issuing";
        Touch(now);
        _events.Add(new OrderEvent("policy.issuing", from, StatusCode, now, ActorType: actorType));
    }

    /// <summary>paid/issuing → pending_review S7.</summary>
    public void RequireReview(DateTimeOffset now, string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (StatusCode is not ("paid" or "issuing"))
        {
            throw new InvalidOperationException($"Order cannot need review from state {StatusCode}.");
        }

        var from = StatusCode;
        StatusCode = "pending_review";
        ReviewReasonCode = reasonCode;
        Touch(now);
        _events.Add(new OrderEvent("order.pending_review", from, StatusCode, now, ActorType: "integration"));
    }

    /// <summary> (FR-EXP-001).</summary>
    public void AssignTo(Guid expertUserId, string expertName, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expertName);

        if (StatusCode is not ("pending_review" or "pending_documents"))
        {
            throw new InvalidOperationException($"Order cannot be assigned from state {StatusCode}.");
        }

        AssignedExpertId = expertUserId;
        AssignedExpertName = expertName;
        AssignedAt = now;
        Touch(now);
        _events.Add(new OrderEvent("order.assigned", StatusCode, StatusCode, now, ActorType: "staff"));
    }

    /// <summary>pending_review → pending_documents (FR-EXP-006).</summary>
    public void RequestDocuments(DateTimeOffset now, string reasonCode, string? note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (StatusCode != "pending_review")
        {
            throw new InvalidOperationException($"Order cannot request documents from state {StatusCode}.");
        }

        StatusCode = "pending_documents";
        ReviewReasonCode = reasonCode;
        ReviewNote = note;
        Touch(now);
        _events.Add(new OrderEvent("order.pending_documents", "pending_review", StatusCode, now, ActorType: "staff"));
    }

    /// <summary>Flags the case for a supervisor without changing its state (FR-EXP-009).</summary>
    public void Escalate(DateTimeOffset now)
    {
        if (StatusCode is not ("pending_review" or "pending_documents"))
        {
            throw new InvalidOperationException($"Order cannot be escalated from state {StatusCode}.");
        }

        Touch(now);
        _events.Add(new OrderEvent("expert.case_escalated", StatusCode, StatusCode, now, ActorType: "staff"));
    }

    /// <summary> SLA (FR-EXP-012) /.</summary>
    public void MarkSlaBreached(DateTimeOffset now)
    {
        if (SlaBreachedAt is not null) return;
        if (StatusCode is not ("pending_review" or "pending_documents")) return;

        SlaBreachedAt = now;
        _events.Add(new OrderEvent("expert.sla_breached", StatusCode, StatusCode, now, ActorType: "system"));
    }

    /// <summary>pending_review/pending_documents → rejected (FR-EXP-005).</summary>
    public void Reject(DateTimeOffset now, string reasonCode, string? note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (StatusCode is not ("pending_review" or "pending_documents"))
        {
            throw new InvalidOperationException($"Order cannot be rejected from state {StatusCode}.");
        }

        var from = StatusCode;
        StatusCode = "rejected";
        RejectionReasonCode = reasonCode;
        ReviewNote = note;
        Touch(now);
        _events.Add(new OrderEvent("order.rejected", from, StatusCode, now, ActorType: "staff"));
    }

    /// <summary>issuing → issued.</summary>
    public void MarkIssued(Guid policyId, DateTimeOffset now, string actorType = "integration")
    {
        if (StatusCode != "issuing")
        {
            throw new InvalidOperationException($"Order cannot be issued from state {StatusCode}.");
        }

        StatusCode = "issued";
        PolicyId = policyId;
        Touch(now);
        _events.Add(new OrderEvent("policy.issued", "issuing", StatusCode, now, ActorType: actorType));
    }

    /// <summary>FR-PAY-006: records the body-liability policy of a combined order.</summary>
    public void MarkAdditionalPolicyIssued(Guid policyId, DateTimeOffset now, string actorType = "integration")
    {
        if (StatusCode != "issued" || AdditionalQuoteId is null)
        {
            throw new InvalidOperationException("Additional policy is only valid for an issued combined order.");
        }

        AdditionalPolicyId = policyId;
        Touch(now);
        _events.Add(new OrderEvent("policy.body_issued", StatusCode, StatusCode, now, ActorType: actorType));
    }

    public void Cancel(DateTimeOffset now, string reason)
    {
        if (StatusCode == "paid")
        {
            throw new InvalidOperationException("Paid orders cannot be cancelled without a refund.");
        }

        if (StatusCode == "cancelled") return;

        var from = StatusCode;
        StatusCode = "cancelled";
        CancellationReason = reason;
        Touch(now);
        _events.Add(new OrderEvent("order.cancelled", from, StatusCode, now));
    }

    /// <summary>
    /// Rehydrates a persisted order, including its event stream and review fields.
    /// Persistence layer only; business transitions must use the domain methods.
    /// </summary>
    public static Order Restore(
        string id,
        long orderNo,
        string tenantCode,
        Guid customerId,
        Guid inquiryId,
        Guid quoteId,
        string companyCode,
        string companyName,
        long totalAmount,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? paymentDeadline,
        DateTimeOffset? paidAt,
        Guid? paymentId,
        Guid? policyId,
        string? reviewReasonCode,
        string? reviewNote,
        string? rejectionReasonCode,
        string? cancellationReason,
        int version,
        Guid? assignedExpertId,
        string? assignedExpertName,
        DateTimeOffset? assignedAt,
        DateTimeOffset? slaBreachedAt,
        IEnumerable<OrderEvent> events,
        Guid? additionalQuoteId = null,
        long additionalAmount = 0,
        Guid? additionalPolicyId = null,
        Guid? sellerId = null,
        Guid? issuerId = null,
        Guid? assignedSupportId = null,
        string? type = null,
        string? statusCode = null,
        string? createdByRole = null,
        bool isCompleted = false)
    {
        ArgumentNullException.ThrowIfNull(events);

        var order = new Order(
            id,
            orderNo,
            tenantCode,
            customerId,
            inquiryId,
            quoteId,
            companyCode,
            companyName,
            totalAmount,
            createdAt)
        {
            UpdatedAt = updatedAt,
            PaymentDeadline = paymentDeadline,
            PaidAt = paidAt,
            PaymentId = paymentId,
            PolicyId = policyId,
            AdditionalQuoteId = additionalQuoteId,
            AdditionalAmount = additionalAmount,
            AdditionalPolicyId = additionalPolicyId,
            ReviewReasonCode = reviewReasonCode,
            ReviewNote = reviewNote,
            RejectionReasonCode = rejectionReasonCode,
            CancellationReason = cancellationReason,
            Version = version,
            AssignedExpertId = assignedExpertId,
            AssignedExpertName = assignedExpertName,
            AssignedAt = assignedAt,
            SlaBreachedAt = slaBreachedAt,
            SellerId = sellerId,
            IssuerId = issuerId,
            AssignedSupportId = assignedSupportId,
            Type = string.IsNullOrWhiteSpace(type) ? "standard" : type,
            StatusCode = string.IsNullOrWhiteSpace(statusCode) ? "pending" : statusCode,
            CreatedByRole = string.IsNullOrWhiteSpace(createdByRole) ? "customer" : createdByRole,
            IsCompleted = isCompleted,
        };

        order._events.Clear();
        order._events.AddRange(events);
        return order;
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }
}
