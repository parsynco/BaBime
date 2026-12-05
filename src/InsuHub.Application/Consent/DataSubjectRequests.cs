namespace InsuHub.Application.Consent;

/// <summary>
/// Customer data-access / deletion requests (NFR-COMP-004). A request is recorded, audited,
/// and processed by a platform administrator; deletion is subject to legal retention (10 years
/// for policy/financial records).
/// </summary>
public interface IDataSubjectRequestService
{
    Task<DataSubjectRequest> RequestAccessAsync(
        string tenantCode, Guid customerId, string? reason, CancellationToken cancellationToken = default);

    Task<DataSubjectRequest> RequestDeletionAsync(
        string tenantCode, Guid customerId, string? reason, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DataSubjectRequest>> ListForCustomerAsync(
        string tenantCode, Guid customerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DataSubjectRequest>> ListForTenantAsync(
        string tenantCode, CancellationToken cancellationToken = default);

    Task<DataSubjectRequest?> ProcessAsync(
        Guid id, string action, Guid adminId, string? note, CancellationToken cancellationToken = default);
}

public sealed record DataSubjectRequest(
    Guid Id,
    string TenantCode,
    Guid CustomerId,
    string Kind,        // "access" | "deletion"
    string Status,      // "pending" | "approved" | "rejected" | "completed"
    string? Reason,
    string? ReviewNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ProcessedAt,
    string? ProcessedBy);

public static class DataSubjectRequestKinds
{
    public const string Access = "access";
    public const string Deletion = "deletion";
    public static readonly string[] All = [Access, Deletion];
    public static bool IsKnown(string kind) => All.Contains(kind, StringComparer.Ordinal);
}

public static class DataSubjectRequestStatuses
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Completed = "completed";
}