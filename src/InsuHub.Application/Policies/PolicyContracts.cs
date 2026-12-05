using InsuHub.Domain.Policies;

namespace InsuHub.Application.Policies;

public sealed class PolicyOptions
{
    public const string SectionName = "Policies";

    /// <summary>Inquiry validity for auto issuance; default 72 hours (condition 2 of 9.7).</summary>
    public int VerificationValidityHours { get; set; } = 72;

    /// <summary>Policy document download link validity (FR-POL-003).</summary>
    public int DocumentTokenLifetimeSeconds { get; set; } = 900;

    public string ProductCode { get; set; } = "third-party";

    public int CoverageMonths { get; set; } = 12;

    /// <summary>Download link signing key; in real environments comes from secret manager.</summary>
    public string DocumentTokenKey { get; set; } = "dev-only-document-token-key";

    /// <summary>Identifier written into new tokens so the signing key can be rotated.</summary>
    public string DocumentTokenKeyId { get; set; } = "v1";

    /// <summary>
    /// Keys accepted during a rotation, formatted as <c>keyId:secret</c> pairs separated by commas.
    /// New tokens always use <see cref="DocumentTokenKeyId"/> and <see cref="DocumentTokenKey"/>.
    /// </summary>
    public string? DocumentTokenPreviousKeys { get; set; }

    public IReadOnlyDictionary<string, string> PreviousDocumentTokenKeys()
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in (DocumentTokenPreviousKeys ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0 || separator == pair.Length - 1)
            {
                continue;
            }

            keys[pair[..separator].Trim()] = pair[(separator + 1)..].Trim();
        }

        return keys;
    }

    /// <summary>Directory that holds generated policy PDFs when a database is configured.</summary>
    public string DocumentStorageRoot { get; set; } = "App_Data/policy-documents";

    public TimeSpan VerificationValidity => TimeSpan.FromHours(Math.Clamp(VerificationValidityHours, 1, 720));

    public TimeSpan DocumentTokenLifetime => TimeSpan.FromSeconds(Math.Clamp(DocumentTokenLifetimeSeconds, 60, 3600));
}

public sealed record PolicyIssuanceRequest(
    string TenantCode,
    string OrderId,
    string CompanyCode,
    string CompanyName,
    long TotalAmount,
    string ProductCode,
    DateOnly StartsAt,
    DateOnly EndsAt);

public sealed record PolicyIssuanceResult(
    bool Succeeded,
    string? PolicyNumber,
    string? TrackingCode,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static PolicyIssuanceResult Ok(string policyNumber, string? trackingCode) =>
        new(true, policyNumber, trackingCode, null, null);

    public static PolicyIssuanceResult Fail(string code, string message) =>
        new(false, null, null, code, message);
}

/// <summary>Insurance company issuance adapter; S6 implementation is mock and real API plugs in with same contract.</summary>
public interface IPolicyIssuer
{
    string CompanyCode { get; }

    Task<PolicyIssuanceResult> IssueAsync(PolicyIssuanceRequest request, CancellationToken cancellationToken = default);
}

public interface IPolicyStore
{
    Task AddAsync(Policy policy, CancellationToken cancellationToken = default);

    /// <summary>Persists status changes (cancellation/endorsement) of an existing policy.</summary>
    Task SaveAsync(Policy policy, CancellationToken cancellationToken = default);

    Task<Policy?> FindAsync(string tenantCode, Guid policyId, CancellationToken cancellationToken = default);

    Task<Policy?> FindByOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Policy>> ListForCustomerAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Tenant policy archive filtered by issue date (FR-POL-009).</summary>
    Task<IReadOnlyList<Policy>> ListForTenantAsync(
        string tenantCode,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken cancellationToken = default);

    /// <summary>Policy number is unique per company (FR-POL-005/EXP-010).</summary>
    Task<Policy?> FindByNumberAsync(
        string tenantCode,
        string companyCode,
        string policyNumber,
        CancellationToken cancellationToken = default);
}

public sealed record PolicyDocument(byte[] Content, string ContentType, string FileName);

public interface IPolicyDocumentGenerator
{
    Task<PolicyDocument> GenerateAsync(Policy policy, string tenantDisplayName, CancellationToken cancellationToken = default);
}

public interface IPolicyDocumentStore
{
    Task SaveAsync(Guid policyId, PolicyDocument document, CancellationToken cancellationToken = default);

    Task<PolicyDocument?> GetAsync(Guid policyId, CancellationToken cancellationToken = default);
}

/// <summary>Content storage used by <see cref="IPolicyDocumentStore"/> implementations.</summary>
public interface IPolicyDocumentStorage
{
    Task<string> WriteAsync(
        string tenantCode,
        Guid policyId,
        PolicyDocument document,
        CancellationToken cancellationToken = default);

    Task<byte[]?> ReadAsync(string storageKey, CancellationToken cancellationToken = default);
}

/// <summary>Short-lived owner-scoped token for download (FR-POL-003).</summary>
public interface IDocumentTokenService
{
    string Issue(Guid policyId);

    bool Validate(Guid policyId, string token);
}

public interface IPolicyNotificationSender
{
    Task SendPolicyIssuedAsync(
        string phoneNumber,
        string policyNumber,
        string documentUrl,
        CancellationToken cancellationToken = default);
}

/// <summary>Delivers the issued policy by email with its tracking code and document link (FR-POL-004).</summary>
public interface IPolicyEmailNotifier
{
    Task SendPolicyIssuedAsync(
        string email,
        string customerName,
        string policyNumber,
        string? trackingCode,
        string documentUrl,
        CancellationToken cancellationToken = default);
}

public enum IssuanceOutcome
{
    Issued = 0,
    AlreadyIssued = 1,
    PendingReview = 2,
    OrderNotFound = 3,
    NotPaid = 4,
}

public sealed record IssuanceResult(
    IssuanceOutcome Outcome,
    Policy? Policy,
    string? ReasonCode,
    string? Reason)
{
    public bool Issued => Outcome is IssuanceOutcome.Issued or IssuanceOutcome.AlreadyIssued;
}

public interface IIssuanceService
{
    /// <summary>Evaluate 9.7 conditions for paid order and auto-issue when satisfied.</summary>
    Task<IssuanceResult> TryIssueAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);

    Task<Policy?> GetAsync(string tenantCode, Guid customerId, Guid policyId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Policy>> ListAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default);

    Task<PolicyDocument?> GetDocumentAsync(string tenantCode, Guid customerId, Guid policyId, CancellationToken cancellationToken = default);

    /// <summary>Manual issuance with company policy number after expert approval (FR-EXP-004/010).</summary>
    Task<IssuanceResult> IssueManuallyAsync(
        string tenantCode,
        string orderId,
        string policyNumber,
        string? trackingCode,
        Guid staffUserId,
        string staffName,
        CancellationToken cancellationToken = default);

    /// <summary>Expert approval and issuance through company adapter (no manual number).</summary>
    Task<IssuanceResult> IssueViaAdapterAsync(
        string tenantCode,
        string orderId,
        Guid staffUserId,
        string staffName,
        CancellationToken cancellationToken = default);

    /// <summary>Short-lived download link for customer display.</summary>
    string BuildDocumentPath(Policy policy);
}
