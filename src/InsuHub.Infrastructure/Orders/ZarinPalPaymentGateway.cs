using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using InsuHub.Application.Orders;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Orders;

/// <summary>
/// MerchantId mock
/// </summary>
public sealed class PaymentGatewayOptions
{
    public const string SectionName = "Payments";

    public string Gateway { get; set; } = MockPaymentGateway.GatewayName;

    public ZarinPalOptions ZarinPal { get; set; } = new();

    public bool IsMock => string.Equals(Gateway, MockPaymentGateway.GatewayName, StringComparison.OrdinalIgnoreCase);
}

public sealed class ZarinPalOptions
{
    public string MerchantId { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = "https://sandbox.zarinpal.com";

    public string CallbackUrl { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 10;

    public int FeeRateBps { get; set; }
}

/// <summary>
/// (REST v4): verify.
/// (Currency = IRR) /
/// (FR-PAY-002). API `errors: []`
/// `data: []`.
/// </summary>
public sealed partial class ZarinPalPaymentGateway(
    HttpClient httpClient,
    ZarinPalOptions options,
    ILogger<ZarinPalPaymentGateway> logger) : IPaymentGateway
{
    public const string GatewayCode = "zarinpal";
    private const int SuccessCode = 100;
    private const int AlreadyVerifiedCode = 101;

    public string Name => GatewayCode;

    public async Task<GatewayRequestResult> RequestAsync(
        GatewayPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(options.MerchantId))
        {
            return GatewayRequestResult.Fail("GATEWAY_NOT_CONFIGURED", "درگاه پرداخت تنظیم نشده است.");
        }

        var callback = string.IsNullOrWhiteSpace(options.CallbackUrl)
            ? request.CallbackUrl
            : options.CallbackUrl;

        var payload = new
        {
            merchant_id = options.MerchantId,
            amount = request.Amount,
            callback_url = callback,
            description = request.Description,
            currency = "IRR",
            metadata = new
            {
                order_id = request.PaymentId.ToString("N", CultureInfo.InvariantCulture),
                tenant = request.TenantCode,
            },
        };

        try
        {
            using var response = await httpClient
                .PostAsJsonAsync($"{TrimUrl(options.BaseUrl)}/pg/v4/payment/request.json", payload, cancellationToken)
                .ConfigureAwait(false);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var data = ObjectOrNull(document.RootElement, "data");
            var authority = StringOrNull(data, "authority");

            if (authority is null)
            {
                var error = ReadError(document.RootElement);
                LogFailure(logger, "request", error.Code, error.Message);
                return GatewayRequestResult.Fail(
                    "GATEWAY_REQUEST_FAILED",
                    error.Message ?? "درگاه پرداخت درخواست را نپذیرفت.");
            }

            return GatewayRequestResult.Ok(authority, RedirectUrlFor(authority));
        }
        catch (Exception ex) when (IsTransportFailure(ex))
        {
            LogTransportFailure(logger, "request", ex);
            return GatewayRequestResult.Fail("INTEGRATION_UNAVAILABLE", "ارتباط با درگاه پرداخت برقرار نشد.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "request", ex);
            return GatewayRequestResult.Fail("INTEGRATION_UNAVAILABLE", "پاسخ درگاه پرداخت قابل خواندن نبود.");
        }
    }

    public string RedirectUrlFor(string authority) =>
        $"https://www.zarinpal.com/pg/StartPay/{authority}";

    public async Task<GatewayStatusResult> GetStatusAsync(
        string authority,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(options.MerchantId))
        {
            return GatewayStatusResult.Unsupported();
        }

        var payload = new
        {
            merchant_id = options.MerchantId,
            authority,
        };

        try
        {
            using var response = await httpClient
                .PostAsJsonAsync($"{TrimUrl(options.BaseUrl)}/pg/v4/payment/status.json", payload, cancellationToken)
                .ConfigureAwait(false);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var data = ObjectOrNull(document.RootElement, "data");
            var code = IntOrNull(data, "code");

            if (code == SuccessCode)
            {
                return GatewayStatusResult.PaidStatus(
                    LongOrNull(data, "ref_id")?.ToString(CultureInfo.InvariantCulture));
            }

            if (code is -51 or -50)
            {
                // Not paid yet / pending user action.
                return GatewayStatusResult.PendingStatus();
            }

            var error = ReadError(document.RootElement);
            LogFailure(logger, "status", error.Code ?? code, error.Message);
            return GatewayStatusResult.PendingStatus();
        }
        catch (Exception ex) when (IsTransportFailure(ex))
        {
            LogTransportFailure(logger, "status", ex);
            return GatewayStatusResult.Unsupported();
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "status", ex);
            return GatewayStatusResult.Unsupported();
        }
    }

    public async Task<GatewayRefundResult> RefundAsync(
        string authority,
        long amount,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authority) || amount <= 0)
        {
            return GatewayRefundResult.Fail("PAYMENT_REFUND_FAILED", "پارامترهای بازگشت وجه نامعتبر است.");
        }

        if (string.IsNullOrWhiteSpace(options.MerchantId))
        {
            return GatewayRefundResult.Fail("GATEWAY_NOT_CONFIGURED", "درگاه پرداخت تنظیم نشده است.");
        }

        var payload = new
        {
            merchant_id = options.MerchantId,
            authority,
        };

        try
        {
            using var response = await httpClient
                .PostAsJsonAsync($"{TrimUrl(options.BaseUrl)}/pg/v4/payment/reverse.json", payload, cancellationToken)
                .ConfigureAwait(false);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var data = ObjectOrNull(document.RootElement, "data");
            var code = IntOrNull(data, "code");
            if (code is not (SuccessCode or AlreadyVerifiedCode))
            {
                var error = ReadError(document.RootElement);
                LogFailure(logger, "refund", error.Code ?? code, error.Message);
                return GatewayRefundResult.Fail(
                    "PAYMENT_REFUND_FAILED",
                    error.Message ?? "بازگشت وجه توسط درگاه تأیید نشد.");
            }

            return GatewayRefundResult.Ok(
                StringOrNull(data, "ref_id")
                ?? LongOrNull(data, "ref_id")?.ToString(CultureInfo.InvariantCulture)
                ?? $"REFUND-{authority}");
        }
        catch (Exception ex) when (IsTransportFailure(ex))
        {
            LogTransportFailure(logger, "refund", ex);
            return GatewayRefundResult.Fail("INTEGRATION_UNAVAILABLE", "ارتباط با درگاه پرداخت برقرار نشد.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "refund", ex);
            return GatewayRefundResult.Fail("INTEGRATION_UNAVAILABLE", "پاسخ درگاه پرداخت قابل خواندن نبود.");
        }
    }

    public async Task<GatewayVerifyResult> VerifyAsync(
        string authority,
        long expectedAmount,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(authority) || expectedAmount <= 0)
        {
            return GatewayVerifyResult.Fail("PAYMENT_VERIFY_FAILED", "پارامترهای تأیید پرداخت نامعتبر است.");
        }

        if (string.IsNullOrWhiteSpace(options.MerchantId))
        {
            return GatewayVerifyResult.Fail("GATEWAY_NOT_CONFIGURED", "درگاه پرداخت تنظیم نشده است.");
        }

        var payload = new
        {
            merchant_id = options.MerchantId,
            amount = expectedAmount,
            authority,
        };

        try
        {
            using var response = await httpClient
                .PostAsJsonAsync($"{TrimUrl(options.BaseUrl)}/pg/v4/payment/verify.json", payload, cancellationToken)
                .ConfigureAwait(false);

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var data = ObjectOrNull(document.RootElement, "data");
            var code = IntOrNull(data, "code");

            if (code is not (SuccessCode or AlreadyVerifiedCode))
            {
                var error = ReadError(document.RootElement);
                LogFailure(logger, "verify", error.Code ?? code, error.Message);
                return GatewayVerifyResult.Fail(
                    "PAYMENT_VERIFY_FAILED",
                    error.Message ?? "پرداخت توسط درگاه تأیید نشد.");
            }

            if (LongOrNull(data, "amount") is { } verifiedAmount && verifiedAmount != expectedAmount)
            {
                LogAmountMismatch(logger, expectedAmount, verifiedAmount);
                return GatewayVerifyResult.Fail("PAYMENT_AMOUNT_MISMATCH", "مبلغ تأییدشده با مبلغ سفارش یکسان نیست.");
            }

            return GatewayVerifyResult.Ok(
                LongOrNull(data, "ref_id")?.ToString(CultureInfo.InvariantCulture) ?? authority);
        }
        catch (Exception ex) when (IsTransportFailure(ex))
        {
            LogTransportFailure(logger, "verify", ex);
            return GatewayVerifyResult.Fail("INTEGRATION_UNAVAILABLE", "ارتباط با درگاه پرداخت برقرار نشد.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "verify", ex);
            return GatewayVerifyResult.Fail("INTEGRATION_UNAVAILABLE", "پاسخ درگاه پرداخت قابل خواندن نبود.");
        }
    }

    private static bool IsTransportFailure(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or NotSupportedException;

    private static string TrimUrl(string url) => url.TrimEnd('/');

    private static JsonElement? ObjectOrNull(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    private static string? StringOrNull(JsonElement? element, string name) =>
        element is { } value && value.TryGetProperty(name, out var property) &&
        property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static int? IntOrNull(JsonElement? element, string name) =>
        LongOrNull(element, name) is { } number ? (int)number : null;

    private static long? LongOrNull(JsonElement? element, string name) =>
        element is { } value && value.TryGetProperty(name, out var property) &&
        property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var number)
            ? number
            : null;

    private static (int? Code, string? Message) ReadError(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errors))
        {
            return (null, null);
        }

        var first = errors.ValueKind switch
        {
            JsonValueKind.Array => errors.GetArrayLength() > 0 ? errors[0] : (JsonElement?)null,
            JsonValueKind.Object => errors,
            _ => null,
        };

        if (first is not { } error || error.ValueKind != JsonValueKind.Object)
        {
            return (null, null);
        }

        return (IntOrNull(error, "code"), StringOrNull(error, "message"));
    }

    [LoggerMessage(EventId = 5010, Level = LogLevel.Warning,
        Message = "ZarinPal {Operation} rejected: code {Code} ({Message}).")]
    private static partial void LogFailure(ILogger logger, string operation, object? code, string? message);

    [LoggerMessage(EventId = 5011, Level = LogLevel.Warning,
        Message = "ZarinPal {Operation} transport failure.")]
    private static partial void LogTransportFailure(ILogger logger, string operation, Exception exception);

    [LoggerMessage(EventId = 5012, Level = LogLevel.Error,
        Message = "ZarinPal verified amount {VerifiedAmount} does not match expected {ExpectedAmount}.")]
    private static partial void LogAmountMismatch(ILogger logger, long expectedAmount, long verifiedAmount);
}
