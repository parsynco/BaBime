using InsuHub.Domain.Orders;

namespace InsuHub.Domain.Tests;

public sealed class OrderLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AcceptingQuoteMovesOrderToPendingPaymentWithDeadline()
    {
        var order = CreateOrder();

        Assert.Equal(OrderStatus.Draft, order.Status);

        order.Accept(Now, TimeSpan.FromMinutes(30));

        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Equal(Now.AddMinutes(30), order.PaymentDeadline);
        Assert.True(order.IsPaymentWindowOpen(Now.AddMinutes(29)));
        Assert.False(order.IsPaymentWindowOpen(Now.AddMinutes(30)));
        Assert.Equal(["order.created", "quote.accepted"], order.Events.Select(e => e.Type));
    }

    [Fact]
    public void OrderCannotBeAcceptedTwice()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));

        Assert.Throws<InvalidOperationException>(() => order.Accept(Now, TimeSpan.FromMinutes(30)));
    }

    [Fact]
    public void VerifiedPaymentMarksOrderPaid()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));
        var paymentId = Guid.NewGuid();

        order.MarkPaid(paymentId, Now.AddMinutes(5));

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(paymentId, order.PaymentId);
        Assert.Equal(Now.AddMinutes(5), order.PaidAt);
        var last = order.Events[^1];
        Assert.Equal("payment.verified", last.Type);
        Assert.Equal("integration", last.ActorType);
    }

    [Fact]
    public void PaymentAfterDeadlineIsRejected()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));

        Assert.Throws<InvalidOperationException>(() => order.MarkPaid(Guid.NewGuid(), Now.AddMinutes(31)));
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
    }

    [Fact]
    public void PaidOrderCannotBePaidOrCancelledAgain()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));
        order.MarkPaid(Guid.NewGuid(), Now.AddMinutes(1));

        Assert.Throws<InvalidOperationException>(() => order.MarkPaid(Guid.NewGuid(), Now.AddMinutes(2)));
        Assert.Throws<InvalidOperationException>(() => order.Cancel(Now.AddMinutes(3), "customer"));
    }

    [Fact]
    public void PendingOrderCanBeCancelled()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));

        order.Cancel(Now.AddMinutes(2), "customer-abandoned");

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal("customer-abandoned", order.CancellationReason);
        Assert.Equal("order.cancelled", order.Events[^1].Type);
    }

    [Fact]
    public void OrderRejectsInvalidAmounts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Order(
            Guid.NewGuid().ToString(), 1, "demo", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "asia", "بیمه آسیا", 0, Now));
    }

    [Fact]
    public void PaymentLifecycleRequiresMatchingAmount()
    {
        var payment = NewPayment();

        payment.MarkRedirected("MOCK-1");
        Assert.Equal(PaymentStatus.Redirected, payment.Status);

        Assert.Throws<InvalidOperationException>(() => payment.MarkVerified("REF", 1, Now));
        Assert.Equal(PaymentStatus.Redirected, payment.Status);

        payment.MarkVerified("REF", payment.Amount, Now);
        Assert.Equal(PaymentStatus.Verified, payment.Status);
        Assert.Equal("REF", payment.ReferenceId);

        payment.MarkVerified("REF", payment.Amount, Now);
        Assert.Equal(PaymentStatus.Verified, payment.Status);
    }

    [Fact]
    public void FailedPaymentCannotBeVerified()
    {
        var payment = NewPayment();
        payment.MarkRedirected("MOCK-2");

        payment.MarkFailed("PAYMENT_REJECTED");

        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Throws<InvalidOperationException>(() => payment.MarkVerified("REF", payment.Amount, Now));
    }

    [Fact]
    public void VerifiedPaymentCannotFailOrCancel()
    {
        var payment = NewPayment();
        payment.MarkRedirected("MOCK-3");
        payment.MarkVerified("REF", payment.Amount, Now);

        payment.MarkFailed("LATE_FAILURE");
        payment.Cancel();

        Assert.Equal(PaymentStatus.Verified, payment.Status);
        Assert.True(payment.IsSettled);
        Assert.Null(payment.FailureCode);
    }

    [Fact]
    public void VerifiedPaymentCanBeRefundedOnce()
    {
        var payment = NewPayment();
        payment.MarkRedirected("MOCK-4");
        payment.MarkVerified("REF", payment.Amount, Now);

        payment.MarkRefunded("REFUND-1", Now.AddHours(1));

        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.Equal("REFUND-1", payment.RefundReferenceId);
        Assert.Equal(Now.AddHours(1), payment.RefundedAt);
        Assert.True(payment.IsSettled);

        //.
        payment.MarkRefunded("REFUND-2", Now.AddHours(2));
        Assert.Equal("REFUND-1", payment.RefundReferenceId);
        Assert.Equal(Now.AddHours(1), payment.RefundedAt);
    }

    [Fact]
    public void UnverifiedPaymentCannotBeRefunded()
    {
        var payment = NewPayment();
        payment.MarkRedirected("MOCK-5");

        Assert.Throws<InvalidOperationException>(() => payment.MarkRefunded("REFUND-X", Now));

        payment.MarkFailed("PAYMENT_REJECTED");
        Assert.Throws<InvalidOperationException>(() => payment.MarkRefunded("REFUND-X", Now));
    }

    [Fact]
    public void SlaBreachIsRecordedOnceWithoutBumpingVersion()
    {
        var order = ReviewedOrder();
        var version = order.Version;

        order.MarkSlaBreached(Now.AddMinutes(45));

        Assert.Equal(Now.AddMinutes(45), order.SlaBreachedAt);
        Assert.Equal(version, order.Version);
        Assert.Equal("expert.sla_breached", order.Events[^1].Type);
        Assert.Equal("system", order.Events[^1].ActorType);

        order.MarkSlaBreached(Now.AddMinutes(120));
        Assert.Equal(Now.AddMinutes(45), order.SlaBreachedAt);
        Assert.Single(order.Events, e => e.Type == "expert.sla_breached");
    }

    [Fact]
    public void SlaBreachIsIgnoredForResolvedCases()
    {
        var order = ReviewedOrder();
        order.StartIssuing(Now.AddMinutes(3), "staff");
        order.MarkIssued(Guid.NewGuid(), Now.AddMinutes(4), "staff");

        order.MarkSlaBreached(Now.AddMinutes(90));

        Assert.Null(order.SlaBreachedAt);
    }

    [Fact]
    public void PaymentRequiresIdempotencyKey()
    {
        Assert.Throws<ArgumentException>(() => new Payment(
            Guid.NewGuid(), "demo", Guid.NewGuid().ToString(), "mock", 1000, " ", Now));
    }

    [Fact]
    public void EveryTransitionBumpsVersionForOptimisticLocking()
    {
        var order = CreateOrder();
        Assert.Equal(1, order.Version);

        order.Accept(Now, TimeSpan.FromMinutes(30));
        Assert.Equal(2, order.Version);

        order.MarkPaid(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.Equal(3, order.Version);

        order.RequireReview(Now.AddMinutes(2), "ISSUER_UNAVAILABLE");
        Assert.Equal(4, order.Version);
    }

    [Fact]
    public void ExpertCanAssignThenApproveReviewCase()
    {
        var order = ReviewedOrder();
        var expertId = Guid.NewGuid();

        order.AssignTo(expertId, "مدیر کارگزاری نمونه", Now.AddMinutes(5));
        Assert.Equal(expertId, order.AssignedExpertId);
        Assert.Equal("مدیر کارگزاری نمونه", order.AssignedExpertName);
        Assert.Equal(Now.AddMinutes(5), order.AssignedAt);
        Assert.Equal("order.assigned", order.Events[^1].Type);

        order.StartIssuing(Now.AddMinutes(6), "staff");
        Assert.Equal(OrderStatus.Issuing, order.Status);
        Assert.Equal("policy.issuing", order.Events[^1].Type);
        Assert.Equal("staff", order.Events[^1].ActorType);

        var policyId = Guid.NewGuid();
        order.MarkIssued(policyId, Now.AddMinutes(7), "staff");
        Assert.Equal(OrderStatus.Issued, order.Status);
        Assert.Equal(policyId, order.PolicyId);
        Assert.Equal("staff", order.Events[^1].ActorType);
    }

    [Fact]
    public void RequestingDocumentsMovesCaseToPendingDocuments()
    {
        var order = ReviewedOrder();

        order.RequestDocuments(Now.AddMinutes(3), "DOCUMENTS_MISMATCH", "کارت خودرو ناخواناست.");

        Assert.Equal(OrderStatus.PendingDocuments, order.Status);
        Assert.Equal("DOCUMENTS_MISMATCH", order.ReviewReasonCode);
        Assert.Equal("کارت خودرو ناخواناست.", order.ReviewNote);
        Assert.Equal("order.pending_documents", order.Events[^1].Type);

        //.
        Assert.Throws<InvalidOperationException>(() =>
            order.RequestDocuments(Now.AddMinutes(4), "DOCUMENTS_MISMATCH", null));

        order.Reject(Now.AddMinutes(5), "VEHICLE_MISMATCH", null);
        Assert.Equal(OrderStatus.Rejected, order.Status);
        Assert.Equal("VEHICLE_MISMATCH", order.RejectionReasonCode);
        Assert.Equal("order.rejected", order.Events[^1].Type);
    }

    [Fact]
    public void RejectedOrderCannotBeIssued()
    {
        var order = ReviewedOrder();
        order.Reject(Now.AddMinutes(3), "POLICY_NOT_ISSUABLE", null);

        Assert.Throws<InvalidOperationException>(() => order.StartIssuing(Now.AddMinutes(4), "staff"));
        Assert.Throws<InvalidOperationException>(() => order.AssignTo(Guid.NewGuid(), "کارشناس", Now.AddMinutes(4)));
        Assert.Throws<InvalidOperationException>(() => order.Reject(Now.AddMinutes(4), "OTHER", null));
    }

    [Fact]
    public void AssignmentRequiresPendingReviewOrDocuments()
    {
        var order = CreateOrder();

        Assert.Throws<InvalidOperationException>(() =>
            order.AssignTo(Guid.NewGuid(), "کارشناس", Now));
        Assert.Throws<ArgumentException>(() =>
            ReviewedOrder().AssignTo(Guid.NewGuid(), " ", Now));
    }

    private static Order ReviewedOrder()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));
        order.MarkPaid(Guid.NewGuid(), Now.AddMinutes(1));
        order.RequireReview(Now.AddMinutes(2), "ISSUER_UNAVAILABLE");
        return order;
    }

    [Fact]
    public void CombinedCoverageAddsBodyAmountToTheSinglePayableOrder()
    {
        var order = CreateOrder();
        var bodyQuoteId = Guid.NewGuid();

        order.AddAdditionalCoverage(bodyQuoteId, 21_500_000, Now);

        Assert.Equal(bodyQuoteId, order.AdditionalQuoteId);
        Assert.Equal(21_500_000, order.AdditionalAmount);
        Assert.Equal(60_700_000, order.TotalAmount);
        Assert.Throws<InvalidOperationException>(() =>
            order.AddAdditionalCoverage(Guid.NewGuid(), 10_000_000, Now));
    }

    private static Order CreateOrder() => new(
        Guid.NewGuid().ToString(),
        1001,
        "demo",
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        "asia",
        "بیمه آسیا",
        39_200_000,
        Now);

    private static Payment NewPayment() => new(
        Guid.NewGuid(),
        "demo",
        Guid.NewGuid().ToString(),
        "mock",
        39_200_000,
        "idem-1",
        Now);
}
