using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Babimeh.Application.Inquiries;
using Babimeh.Domain.Inquiries;

namespace Babimeh.Infrastructure.Inquiries;

/// <summary>
///.
/// <see cref="Enabled"/> false mock.
/// </summary>
public sealed class VerificationProviderOptions
{
    public const string SectionName = "Verification:Providers";

    public bool Enabled { get; set; }

    public string? BaseUrl { get; set; }

    /// <summary> API.</summary>
    public string? ApiKey { get; set; }

    public string VerifyPath { get; set; } = "/verify";

    public string? Name { get; set; }

    public int TimeoutSeconds { get; set; } = 5;

    public bool IsConfigured =>
        Enabled && !string.IsNullOrWhiteSpace(BaseUrl) && Uri.TryCreate(BaseUrl, UriKind.Absolute, out _);
}

/// <summary>
/// HTTP VER-01..03.:
/// <c>POST {BaseUrl}{VerifyPath}</c>
/// <c>{ success, data, error: { code, message } }</c>.
/// /5xx/408/429 4xx.
/// </summary>
public abstract class HttpVerificationAdapter(
    IHttpClientFactory httpClientFactory,
    VerificationProviderOptions options) : IVerificationAdapter
{
    public abstract VerificationServiceKind Kind { get; }

    protected virtual string ProviderName => options.Name ?? Kind.ToString();

    public async Task<VerificationOutcome> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var client = httpClientFactory.CreateClient(HttpVerificationClientName);
        var payload = new
        {
            tenantCode = request.TenantCode,
            inquiryId = request.InquiryId,
            plate = request.Input.Plate,
            nationalId = request.Input.OwnerNationalId,
            birthDate = request.Input.BirthDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            mobile = request.Input.Mobile,
            postalCode = request.Input.PostalCode,
        };

        var url = new Uri(new Uri(options.BaseUrl!, UriKind.Absolute), options.VerifyPath.TrimStart('/'));
        using var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload) };
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
        {
            message.Headers.TryAddWithoutValidation("X-Api-Key", options.ApiKey);
        }

        try
        {
            using var response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
            return await MapAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return Transient("INTEGRATION_UNAVAILABLE", "ارتباط با سرویس استعلام برقرار نشد.");
        }
    }

    private async Task<VerificationOutcome> MapAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
            || (int)response.StatusCode >= 500)
        {
            return Transient("INTEGRATION_UNAVAILABLE", "سرویس استعلام موقتاً در دسترس نیست.");
        }

        if (!response.IsSuccessStatusCode)
        {
            return new VerificationOutcome(
                false,
                ProviderName,
                new Dictionary<string, string>(),
                "VERIFICATION_REJECTED",
                "سرویس استعلام درخواست را نپذیرفت.",
                VerificationFailure.Definite);
        }

        VerificationResponse? body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<VerificationResponse>(cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return Transient("VERIFICATION_BAD_RESPONSE", "پاسخ سرویس استعلام قابل خواندن نبود.");
        }

        if (body is null)
        {
            return Transient("VERIFICATION_BAD_RESPONSE", "پاسخ سرویس استعلام خالی بود.");
        }

        if (body.Success)
        {
            return new VerificationOutcome(true, ProviderName, Flatten(body.Data));
        }

        return new VerificationOutcome(
            false,
            ProviderName,
            new Dictionary<string, string>(),
            body.Error?.Code ?? "VERIFICATION_NEGATIVE",
            body.Error?.Message ?? "سرویس استعلام پاسخ منفی داد.",
            VerificationFailure.Definite);
    }

    private VerificationOutcome Transient(string code, string message) =>
        new(false, ProviderName, new Dictionary<string, string>(), code, message, VerificationFailure.Transient);

    private static Dictionary<string, string> Flatten(JsonElement? data)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (data is not { ValueKind: JsonValueKind.Object } element)
        {
            return result;
        }

        foreach (var property in element.EnumerateObject())
        {
            result[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                _ => property.Value.GetRawText(),
            };
        }

        return result;
    }

    internal const string HttpVerificationClientName = "verification-provider";

    private sealed record VerificationResponse(bool Success, JsonElement? Data, VerificationError? Error);

    private sealed record VerificationError(string? Code, string? Message);
}

public sealed class HttpIdentityAdapter(IHttpClientFactory factory, VerificationProviderOptions options)
    : HttpVerificationAdapter(factory, options)
{
    public override VerificationServiceKind Kind => VerificationServiceKind.Identity;
}

public sealed class HttpPostalCodeAdapter(IHttpClientFactory factory, VerificationProviderOptions options)
    : HttpVerificationAdapter(factory, options)
{
    public override VerificationServiceKind Kind => VerificationServiceKind.PostalCode;
}

public sealed class HttpInsuranceHistoryAdapter(IHttpClientFactory factory, VerificationProviderOptions options)
    : HttpVerificationAdapter(factory, options)
{
    public override VerificationServiceKind Kind => VerificationServiceKind.InsuranceHistory;
}
