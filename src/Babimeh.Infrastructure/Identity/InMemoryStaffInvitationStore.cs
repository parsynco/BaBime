using System.Security.Cryptography;
using System.Text;
using Babimeh.Application.Identity;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
/// Single-use invitation token (FR-RBAC-006). SHA-256
/// redeem.
/// / <see cref="EfStaffInvitationStore"/>.
/// </summary>
public sealed class InMemoryStaffInvitationStore(TimeProvider timeProvider) : IStaffInvitationStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, StaffInvitationTicket> _tickets = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> _tokenHashByUser = new();

    public Task<StaffIssuedInvitation> IssueAsync(
        Guid userId,
        string tenantCode,
        TimeSpan lifetime,
        CancellationToken cancellationToken = default)
    {
        tenantCode ??= string.Empty;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);

        var token = InvitationToken.Create();
        var now = timeProvider.GetUtcNow();
        var ticket = new StaffInvitationTicket(userId, tenantCode, now.Add(lifetime));
        var hash = InvitationToken.Hash(token);

        lock (_gate)
        {
            if (_tokenHashByUser.TryGetValue(userId, out var previous))
            {
                _tickets.Remove(previous);
            }

            _tokenHashByUser[userId] = hash;
            _tickets[hash] = ticket;
        }

        return Task.FromResult(new StaffIssuedInvitation(token, ticket));
    }

    public Task<StaffInvitationTicket?> PeekAsync(
        string token,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Find(token, remove: false));

    public Task<StaffInvitationTicket?> RedeemAsync(
        string token,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Find(token, remove: true));

    public Task RevokeForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_tokenHashByUser.Remove(userId, out var hash))
            {
                _tickets.Remove(hash);
            }
        }

        return Task.CompletedTask;
    }

    private StaffInvitationTicket? Find(string token, bool remove)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var hash = InvitationToken.Hash(token.Trim());
        lock (_gate)
        {
            if (!_tickets.TryGetValue(hash, out var ticket))
            {
                return null;
            }

            if (ticket.ExpiresAt <= timeProvider.GetUtcNow())
            {
                _tickets.Remove(hash);
                _tokenHashByUser.Remove(ticket.UserId);
                return null;
            }

            if (remove)
            {
                _tickets.Remove(hash);
                _tokenHashByUser.Remove(ticket.UserId);
            }

            return ticket;
        }
    }
}

/// <summary> /.</summary>
internal static class InvitationToken
{
    public static string Create() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
