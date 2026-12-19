using System.Text.RegularExpressions;
using InsuHub.Domain.Orders;

namespace InsuHub.Domain.Tests;

/// <summary>
/// Phase 13 cleanup traceability: one model (StatusCode only), no legacy enum paths.
/// </summary>
public sealed class Phase13TraceabilityTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void OrderUsesStatusCodeNotLegacyEnum()
    {
        var order = CreateOrder();
        Assert.False(string.IsNullOrWhiteSpace(order.StatusCode));
        Assert.Matches(new Regex("^[a-z][a-z0-9_]*$"), order.StatusCode);
    }

    [Fact]
    public void OrderAllStatusTransitionsUseSnakeCaseStatusCodes()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));
        Assert.Equal("pending_payment", order.StatusCode);

        order.MarkPaid(Guid.NewGuid(), Now.AddMinutes(5));
        Assert.Equal("paid", order.StatusCode);

        order.RequireReview(Now.AddMinutes(6), "ISSUER_DOWN");
        Assert.Equal("pending_review", order.StatusCode);

        order.RequestDocuments(Now.AddMinutes(7), "DOC_MISMATCH", null);
        Assert.Equal("pending_documents", order.StatusCode);
    }

    [Fact]
    public void OrderRejectUsesRejectedStatusCode()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));
        order.MarkPaid(Guid.NewGuid(), Now.AddMinutes(5));
        order.RequireReview(Now.AddMinutes(6), "ISSUER_DOWN");

        order.Reject(Now.AddMinutes(7), "VEHICLE_MISMATCH", null);
        Assert.Equal("rejected", order.StatusCode);
        Assert.Equal("order.rejected", order.Events[^1].Type);
    }

    [Fact]
    public void OrderCancelledIsTerminalStatusCode()
    {
        var order = CreateOrder();
        order.Cancel(Now, "customer_cancel");
        Assert.Equal("cancelled", order.StatusCode);
    }

    [Fact]
    public void OrderEventFromToAreStrings()
    {
        var order = CreateOrder();
        order.Accept(Now, TimeSpan.FromMinutes(30));
        var evt = order.Events[^1];
        Assert.Equal("draft", evt.From);
        Assert.Equal("pending_payment", evt.To);
    }

    [Fact]
    public void PaymentHasMethodProperty()
    {
        var payment = new Payment(
            Guid.NewGuid(),
            "demo",
            Guid.NewGuid().ToString(),
            "mock",
            39_200_000,
            "idem-1",
            Now);
        Assert.Equal(PaymentMethod.Online, payment.Method);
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
}