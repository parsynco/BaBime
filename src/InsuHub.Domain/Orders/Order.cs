namespace InsuHub.Domain.Orders;

public enum OrderStatus
{
    Draft = 0,
    PendingPayment = 1,
    Paid = 2,
    Cancelled = 3,
    PendingReview = 4,
    Issuing = 5,
    Issued = 6,
    PendingDocuments = 7,
    Rejected = 8,
}

public sealed record OrderEvent(
    string Type,
    OrderStatus? From,
    OrderStatus To,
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
        Status = OrderStatus.Draft;
        _events.Add(new OrderEvent("order.created", null, OrderStatus.Draft, createdAt));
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
    public OrderStatus Status { get; private set; }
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

    public DateTimeOffset? AssignedAt { get; private set; }

    public DateTimeOffset? SlaBreachedAt { get; private set; }

    public IReadOnlyList<OrderEvent> Events => _events;

    public bool IsPaymentWindowOpen(DateTimeOffset now) =>
        Status == OrderStatus.PendingPayment && PaymentDeadline is { } deadline && now < deadline;

    /// <summary>FR-QUOTE-005/FR-PAY-006: adds a second product to the same payable order.</summary>
    public void AddAdditionalCoverage(Guid quoteId, long amount, DateTimeOffset now)
    {
        if (Status != OrderStatus.Draft)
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
        _events.Add(new OrderEvent("order.coverage_added", Status, Status, now));
    }

    /// <summary>draft → pending_payment Quote.</summary>
    public void Accept(DateTimeOffset now, TimeSpan paymentWindow)
    {
        if (Status != OrderStatus.Draft) throw new InvalidOperationException("Order is not in draft state.");

        Status = OrderStatus.PendingPayment;
        PaymentDeadline = now + paymentWindow;
        Touch(now);
        _events.Add(new OrderEvent("quote.accepted", OrderStatus.Draft, Status, now));
    }

    /// <summary>pending_payment → paid.</summary>
    public void MarkPaid(Guid paymentId, DateTimeOffset now)
    {
        if (Status != OrderStatus.PendingPayment)
        {
            throw new InvalidOperationException($"Order cannot be paid from state {Status}.");
        }

        if (now >= PaymentDeadline)
        {
            throw new InvalidOperationException("Payment window has expired.");
        }

        Status = OrderStatus.Paid;
        PaidAt = now;
        PaymentId = paymentId;
        Touch(now);
        _events.Add(new OrderEvent("payment.verified", OrderStatus.PendingPayment, Status, now, ActorType: "integration"));
    }

    /// <summary>
    /// paid → issuing (.) pending_review → issuing (FR-EXP-004).
    /// </summary>
    public void StartIssuing(DateTimeOffset now, string actorType = "integration")
    {
        if (Status is not (OrderStatus.Paid or OrderStatus.PendingReview))
        {
            throw new InvalidOperationException($"Order cannot enter issuing from state {Status}.");
        }

        var from = Status;
        Status = OrderStatus.Issuing;
        Touch(now);
        _events.Add(new OrderEvent("policy.issuing", from, Status, now, ActorType: actorType));
    }

    /// <summary>paid/issuing → pending_review S7.</summary>
    public void RequireReview(DateTimeOffset now, string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status is not (OrderStatus.Paid or OrderStatus.Issuing))
        {
            throw new InvalidOperationException($"Order cannot need review from state {Status}.");
        }

        var from = Status;
        Status = OrderStatus.PendingReview;
        ReviewReasonCode = reasonCode;
        Touch(now);
        _events.Add(new OrderEvent("order.pending_review", from, Status, now, ActorType: "integration"));
    }

    /// <summary> (FR-EXP-001).</summary>
    public void AssignTo(Guid expertUserId, string expertName, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expertName);

        if (Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments))
        {
            throw new InvalidOperationException($"Order cannot be assigned from state {Status}.");
        }

        AssignedExpertId = expertUserId;
        AssignedExpertName = expertName;
        AssignedAt = now;
        Touch(now);
        _events.Add(new OrderEvent("order.assigned", Status, Status, now, ActorType: "staff"));
    }

    /// <summary>pending_review → pending_documents (FR-EXP-006).</summary>
    public void RequestDocuments(DateTimeOffset now, string reasonCode, string? note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status != OrderStatus.PendingReview)
        {
            throw new InvalidOperationException($"Order cannot request documents from state {Status}.");
        }

        Status = OrderStatus.PendingDocuments;
        ReviewReasonCode = reasonCode;
        ReviewNote = note;
        Touch(now);
        _events.Add(new OrderEvent("order.pending_documents", OrderStatus.PendingReview, Status, now, ActorType: "staff"));
    }

    /// <summary>Flags the case for a supervisor without changing its state (FR-EXP-009).</summary>
    public void Escalate(DateTimeOffset now)
    {
        if (Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments))
        {
            throw new InvalidOperationException($"Order cannot be escalated from state {Status}.");
        }

        Touch(now);
        _events.Add(new OrderEvent("expert.case_escalated", Status, Status, now, ActorType: "staff"));
    }

    /// <summary> SLA (FR-EXP-012) /.</summary>
    public void MarkSlaBreached(DateTimeOffset now)
    {
        if (SlaBreachedAt is not null) return;
        if (Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments)) return;

        SlaBreachedAt = now;
        _events.Add(new OrderEvent("expert.sla_breached", Status, Status, now, ActorType: "system"));
    }

    /// <summary>pending_review/pending_documents → rejected (FR-EXP-005).</summary>
    public void Reject(DateTimeOffset now, string reasonCode, string? note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments))
        {
            throw new InvalidOperationException($"Order cannot be rejected from state {Status}.");
        }

        var from = Status;
        Status = OrderStatus.Rejected;
        RejectionReasonCode = reasonCode;
        ReviewNote = note;
        Touch(now);
        _events.Add(new OrderEvent("order.rejected", from, Status, now, ActorType: "staff"));
    }

    /// <summary>issuing → issued.</summary>
    public void MarkIssued(Guid policyId, DateTimeOffset now, string actorType = "integration")
    {
        if (Status != OrderStatus.Issuing)
        {
            throw new InvalidOperationException($"Order cannot be issued from state {Status}.");
        }

        Status = OrderStatus.Issued;
        PolicyId = policyId;
        Touch(now);
        _events.Add(new OrderEvent("policy.issued", OrderStatus.Issuing, Status, now, ActorType: actorType));
    }

    /// <summary>FR-PAY-006: records the body-liability policy of a combined order.</summary>
    public void MarkAdditionalPolicyIssued(Guid policyId, DateTimeOffset now, string actorType = "integration")
    {
        if (Status != OrderStatus.Issued || AdditionalQuoteId is null)
        {
            throw new InvalidOperationException("Additional policy is only valid for an issued combined order.");
        }

        AdditionalPolicyId = policyId;
        Touch(now);
        _events.Add(new OrderEvent("policy.body_issued", Status, Status, now, ActorType: actorType));
    }

    public void Cancel(DateTimeOffset now, string reason)
    {
        if (Status is OrderStatus.Paid)
        {
            throw new InvalidOperationException("Paid orders cannot be cancelled without a refund.");
        }

        if (Status == OrderStatus.Cancelled) return;

        var from = Status;
        Status = OrderStatus.Cancelled;
        CancellationReason = reason;
        Touch(now);
        _events.Add(new OrderEvent("order.cancelled", from, Status, now));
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
        OrderStatus status,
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
        Guid? additionalPolicyId = null)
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
            Status = status,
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
