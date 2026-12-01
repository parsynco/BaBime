namespace Babimeh.Application.Identity;

public sealed record LoginHistoryEntry(
    DateTimeOffset At,
    bool Succeeded,
    string? IpAddress);

public interface IStaffLoginHistory
{
    Task<IReadOnlyList<LoginHistoryEntry>> ListRecentAsync(
        string email,
        int take = 20,
        CancellationToken cancellationToken = default);
}
