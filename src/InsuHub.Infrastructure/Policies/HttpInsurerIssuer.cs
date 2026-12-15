using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using InsuHub.Application.Policies;

namespace InsuHub.Infrastructure.Policies;

/// <summary>
/// Insurer issuance options (FR-POL-001).
/// When <see cref="Enabled"/> is false the mock issuers are used.
/// HTTP shape is the repo-wide provider shape:
/// POST {BaseUrl}{IssuePath} with tenantCode, orderId, insurerCode, amount, productCode, startsAt, endsAt;
/// response { success, data: { policyNumber, trackingCode }, error: { code, message } }.
/// </summary>
public sealed class InsurerIssuanceOptions
{
    public const string SectionName = "InsurerIssuance";

    public bool Enabled { get; set; }

    public string? BaseUrl { get; set; }

    public string? ApiKey { get; set; }

    /// <summary>Company code this adapter serves. Empty means all companies.</summary>
    public string? CompanyCode { get; set; }

    public string IssuePath { get; set; } = "/issue";

    public int TimeoutSeconds { get; set; } = 10;

    public bool IsConfigured =>
        Enabled && !string.IsNullOrWhiteSpace(BaseUrl) && Uri.TryCreate(BaseUrl, UriKind.Absolute, out _);
}

public sealed class HttpInsurerIssuer(
    IHttpClientFactory httpClientFactory,
    InsurerIssuanceOptions options,
    string companyCode) : IPolicyIssuer
{
    public const string HttpClientName = "insurer-issuance";

    public string CompanyCode { get; } = companyCode;

    public async Task<PolicyIssuanceResult> IssueAsync(
        PolicyIssuanceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var client = httpClientFactory.CreateClient(HttpClientName);
        var url = new Uri(new Uri(options.BaseUrl!, UriKind.Absolute), (options.IssuePath ?? "/issue").TrimStart('/'));
        using var message = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new
            {
                tenantCode = request.TenantCode,
                orderId = request.OrderId,
                insurerCode = request.CompanyCode,
                companyName = request.CompanyName,
                amount = request.TotalAmount,
                productCode = request.ProductCode,
                startsAt = request.StartsAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                endsAt = request.EndsAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            }),
        };
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
        {
            message.Headers.TryAddWithoutValidation("X-Api-Key", options.ApiKey);
        }

        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
            return await MapAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return PolicyIssuanceResult.Fail("ISSUER_UNAVAILABLE", "The insurer issuance service is unavailable.");
        }
        catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
        {
            return PolicyIssuanceResult.Fail("ISSUER_UNAVAILABLE", "The insurer issuance service timed out.");
        }
    }

    private static async Task<PolicyIssuanceResult> MapAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            return PolicyIssuanceResult.Fail(
                response.StatusCode is >= HttpStatusCode.InternalServerError ? "ISSUER_UNAVAILABLE" : "ISSUER_REJECTED",
                $"The insurer returned HTTP {(int)response.StatusCode}.");
        }

        InsurerIssueResponse? body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<InsurerIssueResponse>(cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return PolicyIssuanceResult.Fail("ISSUER_INVALID_RESPONSE", "The insurer response was not valid JSON.");
        }

        if (body is null)
        {
            return PolicyIssuanceResult.Fail("ISSUER_INVALID_RESPONSE", "The insurer response was empty.");
        }

        if (!body.Success || body.Data is null)
        {
            var code = string.IsNullOrWhiteSpace(body.Error?.Code) ? "ISSUER_REJECTED" : body.Error!.Code.Trim();
            var text = string.IsNullOrWhiteSpace(body.Error?.Message) ? "The insurer rejected the issuance." : body.Error!.Message.Trim();
            return PolicyIssuanceResult.Fail(code, text);
        }

        if (string.IsNullOrWhiteSpace(body.Data.PolicyNumber))
        {
            return PolicyIssuanceResult.Fail("ISSUER_INVALID_RESPONSE", "The insurer response had no policy number.");
        }

        var tracking = string.IsNullOrWhiteSpace(body.Data.TrackingCode) ? null : body.Data.TrackingCode.Trim();
        return PolicyIssuanceResult.Ok(body.Data.PolicyNumber.Trim(), tracking);
    }

    private sealed record InsurerIssueResponse(bool Success, InsurerIssueData? Data, InsurerIssueError? Error);

    private sealed record InsurerIssueData(string? PolicyNumber, string? TrackingCode);

    private sealed record InsurerIssueError(string? Code, string? Message);
}
