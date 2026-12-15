namespace InsuHub.Application.Inquiries;

using InsuHub.Domain.Inquiries;

public sealed record VerificationRequest(string TenantCode, Guid InquiryId, InquiryInput Input);

/// <summary>
/// External service failure kind. `Transient` means provider is unavailable (/5xx/timeout)
/// and should degrade per matrix 13.3 `Definite` means a definite negative response (for example not found).
/// </summary>
public enum VerificationFailure
{
    None = 0,
    Definite = 1,
    Transient = 2,
}

/// <summary>Raw output of one external inquiry service.</summary>
public sealed record VerificationOutcome(
    bool Succeeded,
    string Provider,
    IReadOnlyDictionary<string, string> Data,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    VerificationFailure Failure = VerificationFailure.None);

/// <summary>
/// Gateway for one inquiry service (VER-01..03). Mock implementation in S2 and real connection in S3
/// sits behind this contract so execution engine does not change.
/// </summary>
public interface IVerificationAdapter
{
    VerificationServiceKind Kind { get; }

    Task<VerificationOutcome> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Store and retrieve inquiry cases; always tenant-scoped.</summary>
public interface IInquiryStore
{
    Task AddAsync(Inquiry inquiry, CancellationToken cancellationToken = default);

    /// <summary>Persists mutations (service results, completion) of an existing inquiry.</summary>
    Task SaveAsync(Inquiry inquiry, CancellationToken cancellationToken = default);

    Task<Inquiry?> FindAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Inquiry>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        int take = 20,
        CancellationToken cancellationToken = default);

    /// <summary>Unowned (guest) inquiries for a mobile number, newest first (FR-CUST-009 linking).</summary>
    Task<IReadOnlyList<Inquiry>> ListGuestForMobileAsync(
        string tenantCode,
        string mobile,
        CancellationToken cancellationToken = default);

    /// <summary>All tenant cases for tenant dashboard (FR-TNT-001).</summary>
    Task<IReadOnlyList<Inquiry>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);
}

public sealed record StartInquiryCommand(string TenantCode, Guid CustomerId, InquiryInput Input);

public sealed record StartInquiryResult(bool Accepted, Inquiry? Inquiry, IReadOnlyList<string> ValidationErrors, string? ErrorCode = null)
{
    public static StartInquiryResult Invalid(IReadOnlyList<string> errors) => new(false, null, errors);
    public static StartInquiryResult Ok(Inquiry inquiry) => new(true, inquiry, []);
    public static StartInquiryResult RateLimited() => new(false, null, [], "INQUIRY_RATE_LIMITED");
}

/// <summary>
/// Per-national-ID inquiry throttle (NFR-SEC-008): 20 inquiries per hour per national ID.
/// </summary>
public interface IInquiryRateLimiter
{
    /// <summary>Returns true if the inquiry is allowed (counter incremented); false if throttled.</summary>
    bool TryAcquire(string nationalId);
}

public sealed record InquiryQueryResult(Inquiry? Inquiry, bool NotFound)
{
    public static InquiryQueryResult Found(Inquiry inquiry) => new(inquiry, false);
    public static InquiryQueryResult Missing() => new(null, true);
}

public interface IInquiryService
{
    /// <summary>Creates the case and starts parallel service execution in background.</summary>
    Task<StartInquiryResult> StartAsync(StartInquiryCommand command, CancellationToken cancellationToken = default);

    Task<InquiryQueryResult> GetAsync(string tenantCode, Guid customerId, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Retrieves a guest inquiry (created without a logged-in customer) by id.</summary>
    Task<InquiryQueryResult> GetGuestAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Inquiry>> ListAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default);
}
