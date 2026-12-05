using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;

namespace InsuHub.Infrastructure.Identity;

public sealed class EfStaffLoginHistory(IAggregateRepository repository) : IStaffLoginHistory
{
    private const string PlatformTenant = "platform";

    public async Task<IReadOnlyList<LoginHistoryEntry>> ListRecentAsync(
        string email,
        int take = 20,
        CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        var records = await repository
            .ListByScopeAsync(PlatformTenant, AggregateRecordTypes.StaffLoginAttempt, normalized, cancellationToken)
            .ConfigureAwait(false);

        return records
            .Select(r => AggregateMappings.ToStaffLoginAttempt(r))
            .Select(a => new LoginHistoryEntry(a.At, a.Succeeded, a.IpAddress))
            .OrderByDescending(e => e.At)
            .Take(take)
            .ToArray();
    }
}

public sealed class InMemoryStaffLoginHistory : IStaffLoginHistory
{
    public Task<IReadOnlyList<LoginHistoryEntry>> ListRecentAsync(
        string email,
        int take = 20,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<LoginHistoryEntry>>(Array.Empty<LoginHistoryEntry>());
}
