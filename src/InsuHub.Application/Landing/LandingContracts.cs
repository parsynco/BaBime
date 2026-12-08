using InsuHub.Domain.Landing;

namespace InsuHub.Application.Landing;

public interface ILandingContentStore
{
    Task<IReadOnlyList<LandingContentBlock>> ListAsync(CancellationToken cancellationToken = default);

    Task<LandingContentBlock?> FindAsync(string key, CancellationToken cancellationToken = default);

    Task AddAsync(LandingContentBlock block, CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(LandingContentBlock block, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default);
}

public interface ILandingLeadStore
{
    Task<IReadOnlyList<LandingLead>> ListAsync(CancellationToken cancellationToken = default);

    Task AddAsync(LandingLead lead, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
