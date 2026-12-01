using System.Collections.Concurrent;
using Babimeh.Application.Policies;

namespace Babimeh.Infrastructure.Policies;

/// <summary>
/// adapter.
/// S6 API
/// retry/breaker.
/// </summary>
public sealed class MockPolicyIssuer : IPolicyIssuer
{
    private readonly ConcurrentDictionary<string, int> _sequences = new(StringComparer.Ordinal);
    private readonly bool _fail;

    /// <param name="fail">
    /// (S7): review.
    /// `Policies:MockIssuerFailure=true`.
    /// </param>
    public MockPolicyIssuer(string companyCode, bool fail = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(companyCode);
        CompanyCode = companyCode;
        _fail = fail;
    }

    public string CompanyCode { get; }

    public Task<PolicyIssuanceResult> IssueAsync(
        PolicyIssuanceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_fail)
        {
            return Task.FromResult(
                PolicyIssuanceResult.Fail("ISSUER_DOWN", "adapter آزمایشی عمداً در دسترس نیست."));
        }

        if (request.TotalAmount <= 0)
        {
            return Task.FromResult(
                PolicyIssuanceResult.Fail("ISSUER_INVALID_REQUEST", "مبلغ سفارش برای صدور معتبر نیست."));
        }

        var sequence = _sequences.AddOrUpdate(CompanyCode, 1, static (_, current) => current + 1);
        var year = request.StartsAt.Year;
        var policyNumber = $"POL-{CompanyCode.ToUpperInvariant()}-{year}-{sequence:D6}";
        var trackingCode = $"TRK{sequence:D8}";

        return Task.FromResult(PolicyIssuanceResult.Ok(policyNumber, trackingCode));
    }
}
