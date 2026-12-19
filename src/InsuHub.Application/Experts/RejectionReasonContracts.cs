namespace InsuHub.Application.Experts;

public sealed record RejectionReason(
    Guid Id,
    string TenantCode,
    string Code,
    string Title,
    string? Description,
    bool Active,
    bool AllowFreeText,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public interface IRejectionReasonStore
{
    Task<IReadOnlyList<RejectionReason>> ListAsync(bool includeInactive = false, CancellationToken cancellationToken = default);
    Task<RejectionReason?> FindByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task UpsertAsync(RejectionReason reason, CancellationToken cancellationToken = default);
}
