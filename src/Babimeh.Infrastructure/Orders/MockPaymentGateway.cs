using Babimeh.Application.Orders;

namespace Babimeh.Infrastructure.Orders;

/// <summary>
/// (/ /...).
/// authority <c>MOCK-</c> verify
///.
/// </summary>
public sealed class MockPaymentGateway : IPaymentGateway
{
    public const string GatewayName = "mock";
    private const string Prefix = "MOCK-";
    private const string RedirectBase = "https://sandbox.pay.local/checkout";

    public string Name => GatewayName;

    public Task<GatewayRequestResult> RequestAsync(
        GatewayPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Amount <= 0)
        {
            return Task.FromResult(GatewayRequestResult.Fail("GATEWAY_INVALID_AMOUNT", "مبلغ پرداخت نامعتبر است."));
        }

        var authority = $"{Prefix}{request.PaymentId:N}";
        return Task.FromResult(GatewayRequestResult.Ok(authority, RedirectUrlFor(authority)));
    }

    public string RedirectUrlFor(string authority) =>
        $"{RedirectBase}?authority={Uri.EscapeDataString(authority)}";

    public Task<GatewayVerifyResult> VerifyAsync(
        string authority,
        long expectedAmount,
        CancellationToken cancellationToken = default)
    {
        if (!authority.StartsWith(Prefix, StringComparison.Ordinal) || expectedAmount <= 0)
        {
            return Task.FromResult(
                GatewayVerifyResult.Fail("PAYMENT_VERIFY_FAILED", "تأیید پرداخت ناموفق بود."));
        }

        return Task.FromResult(GatewayVerifyResult.Ok($"MOCKREF-{authority[Prefix.Length..]}"));
    }

    public Task<GatewayStatusResult> GetStatusAsync(
        string authority,
        CancellationToken cancellationToken = default)
    {
        if (!authority.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return Task.FromResult(GatewayStatusResult.PendingStatus());
        }

        return Task.FromResult(GatewayStatusResult.PaidStatus($"MOCKREF-{authority[Prefix.Length..]}"));
    }

    public Task<GatewayRefundResult> RefundAsync(
        string authority,
        long amount,
        CancellationToken cancellationToken = default)
    {
        if (!authority.StartsWith(Prefix, StringComparison.Ordinal) || amount <= 0)
        {
            return Task.FromResult(
                GatewayRefundResult.Fail("PAYMENT_REFUND_FAILED", "بازگشت وجه ناموفق بود."));
        }

        return Task.FromResult(GatewayRefundResult.Ok($"MOCKREFUND-{authority[Prefix.Length..]}"));
    }
}
