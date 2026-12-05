using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuHub.Application.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Notifications;

/// <summary>
/// Send real SMS via Kavenegar or SMS.ir with API key. If configuration is incomplete
/// startup fails during DI registration to avoid silently falling back to mock in pilot.
/// </summary>
public sealed partial class HttpSmsSender(
    HttpClient httpClient,
    IOptions<SmsOptions> options,
    ILogger<HttpSmsSender> logger) : ISmsSender
{
    private const string KavenegarDefaultBaseUrl = "https://api.kavenegar.com";
    private const string SmsIrDefaultBaseUrl = "https://api.sms.ir";

    private readonly SmsOptions _options = options.Value;

    public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default) =>
        SendAsync(phoneNumber, $"کد ورود شما در InsuHub: {code}", cancellationToken);

    public async Task SendAsync(
        string phoneNumber,
        string message,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var provider = (_options.Provider ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedPhone = NormalizePhone(phoneNumber);

        var response = provider switch
        {
            "kavenegar" => await SendViaKavenegarAsync(normalizedPhone, message, cancellationToken)
                .ConfigureAwait(false),
            "smsir" => await SendViaSmsIrAsync(normalizedPhone, message, cancellationToken)
                .ConfigureAwait(false),
            _ => throw new InvalidOperationException(
                $"SMS provider '{_options.Provider}' is not supported. Use mock, kavenegar or smsir."),
        };

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            LogFailed(logger, provider, response.StatusCode, body);
            throw new HttpRequestException(
                $"SMS provider '{provider}' returned {(int)response.StatusCode}: {body}");
        }

        await EnsureProviderAcceptedAsync(provider, response, cancellationToken).ConfigureAwait(false);
        LogSent(logger, provider, MaskPhone(normalizedPhone));
    }

    private async Task<HttpResponseMessage> SendViaKavenegarAsync(
        string phone,
        string message,
        CancellationToken cancellationToken)
    {
        var baseUrl = Trim(_options.BaseUrl) ?? KavenegarDefaultBaseUrl;
        var key = Required(_options.ApiKey, "Sms:ApiKey");
        var sender = Required(_options.Sender, "Sms:Sender");
        var url = $"{baseUrl}/v1/{Uri.EscapeDataString(key)}/sms/send.json" +
                  $"?receptor={Uri.EscapeDataString(phone)}" +
                  $"&sender={Uri.EscapeDataString(sender)}" +
                  $"&message={Uri.EscapeDataString(message)}";

        return await httpClient.GetAsync(new Uri(url), cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendViaSmsIrAsync(
        string phone,
        string message,
        CancellationToken cancellationToken)
    {
        var baseUrl = Trim(_options.BaseUrl) ?? SmsIrDefaultBaseUrl;
        var key = Required(_options.ApiKey, "Sms:ApiKey");
        var sender = Required(_options.Sender, "Sms:Sender");

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{baseUrl}/v1/send/bulk"))
        {
            Content = JsonContent.Create(new
            {
                lineNumber = sender,
                messageText = message,
                mobiles = new[] { phone },
            }),
        };
        request.Headers.TryAddWithoutValidation("x-api-key", key);
        request.Headers.Accept.ParseAdd("application/json");

        return await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static async Task EnsureProviderAcceptedAsync(
        string provider,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(payload))
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (provider == "kavenegar"
                && root.TryGetProperty("return", out var result)
                && result.TryGetProperty("status", out var status)
                && status.TryGetInt32(out var code)
                && code is < 200 or >= 300)
            {
                throw new HttpRequestException($"Kavenegar rejected the message (status {code}).");
            }

            if (provider == "smsir"
                && root.TryGetProperty("status", out var smsIrStatus)
                && smsIrStatus.TryGetInt32(out var smsIrCode)
                && smsIrCode != 1)
            {
                throw new HttpRequestException($"SMS.ir rejected the message (status {smsIrCode}).");
            }
        }
        catch (JsonException)
        {
            // -JSON 2xx HTTP.
        }
    }

    private static string NormalizePhone(string phoneNumber)
    {
        var digits = new string(phoneNumber.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("98", StringComparison.Ordinal) && digits.Length == 12)
        {
            return $"0{digits[2..]}";
        }

        return digits.Length == 10 && digits.StartsWith('9') ? $"0{digits}" : digits;
    }

    private static string Required(string? value, string key) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"{key} is required when Sms:Provider is not mock.")
            : value.Trim();

    private static string? Trim(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().TrimEnd('/');

    private static string MaskPhone(string phone) =>
        phone.Length < 7
            ? phone
            : string.Create(CultureInfo.InvariantCulture, $"{phone[..4]}***{phone[^4..]}");

    [LoggerMessage(EventId = 5060, Level = LogLevel.Information,
        Message = "SMS sent via {Provider} to {PhoneNumber}.")]
    private static partial void LogSent(ILogger logger, string provider, string phoneNumber);

    [LoggerMessage(EventId = 5061, Level = LogLevel.Error,
        Message = "SMS provider {Provider} failed with {StatusCode}: {Body}")]
    private static partial void LogFailed(ILogger logger, string provider, HttpStatusCode statusCode, string body);
}
