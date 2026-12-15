using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using InsuHub.Application.Policies;

namespace InsuHub.Infrastructure.Policies;

/// <summary>
/// Insurer status options (FR-POL-007).
/// When <see cref="Enabled"/> is false the stub adapter is used.
/// The HTTP shape is the repo-wide provider shape:
/// POST {BaseUrl}{StatusPath} with { insurerCode, policyNumber } and a response
/// { success, data: { status, checkedAt }, error: { code, message } }.
/// </summary>
public sealed class InsurerStatusOptions
{
    public const string SectionName = "InsurerStatus";

    public bool Enabled { get; set; }

    public string? BaseUrl { get; set; }

    public string? ApiKey { get; set; }

    public string StatusPath { get; set; } = "/policy-status";

    public int TimeoutSeconds { get; set; } = 5;

    public bool IsConfigured =>
        Enabled && !string.IsNullOrWhiteSpace(BaseUrl) && Uri.TryCreate(BaseUrl, UriKind.Absolute, out _);
}

public sealed class HttpInsurerPolicyStatusSync(
    IHttpClientFactory httpClientFactory,
    InsurerStatusOptions options,
    TimeProvider timeProvider) : IInsurerPolicyStatusSync
{
    public const string HttpClientName = "insurer-status";

    public async Task<InsurerPolicyStatusResult?> QueryAsync(
        string insurerCode,
        string policyNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyNumber);
        var client = httpClientFactory.CreateClient(HttpClientName);
        var url = new Uri(new Uri(options.BaseUrl!, UriKind.Absolute), (options.StatusPath ?? "/policy-status").TrimStart('/'));
        using var message = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new { insurerCode, policyNumber }),
        };
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
        {
            message.Headers.TryAddWithoutValidation("X-Api-Key", options.ApiKey);
        }

        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
            return await MapAsync(response, policyNumber, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return Unknown(policyNumber);
        }
        catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
        {
            return Unknown(policyNumber);
        }
    }

    private async Task<InsurerPolicyStatusResult?> MapAsync(
        HttpResponseMessage response,
        string policyNumber,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            return Unknown(policyNumber);
        }

        InsurerStatusResponse? body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<InsurerStatusResponse>(cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return Unknown(policyNumber);
        }

        if (body is null || !body.Success || body.Data is null)
        {
            return Unknown(policyNumber);
        }

        var status = (body.Data.Status ?? string.Empty).Trim();
        if (status.Length == 0)
        {
            return Unknown(policyNumber);
        }

        var checkedAt = ParseCheckedAt(body.Data.CheckedAt) ?? timeProvider.GetUtcNow();
        var number = string.IsNullOrWhiteSpace(body.Data.PolicyNumber) ? policyNumber : body.Data.PolicyNumber;
        return new InsurerPolicyStatusResult(number, status, checkedAt);
    }

    private InsurerPolicyStatusResult Unknown(string policyNumber) =>
        new(policyNumber, "unknown", timeProvider.GetUtcNow());

    private static DateTimeOffset? ParseCheckedAt(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;
    }

    private sealed record InsurerStatusResponse(bool Success, InsurerStatusData? Data, InsurerStatusError? Error);

    private sealed record InsurerStatusData(string? PolicyNumber, string? Status, string? CheckedAt);

    private sealed record InsurerStatusError(string? Code, string? Message);
}
