using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Microsoft.Extensions.Options;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
/// singleton fallback
/// LastLoginAt. /
///.
/// </summary>
public sealed class InMemoryStaffStore
{
    private readonly object _gate = new();
    private readonly List<StaffUser> _users;

    public InMemoryStaffStore(
        IOptions<StaffSeedOptions> options,
        IStaffPasswordHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hasher);

        _users = [];
        foreach (var seed in options.Value.Staff)
        {
            var user = seed.ToUser(hasher);
            if (_users.Any(existing => existing.Email == user.Email))
            {
                throw new InvalidOperationException(
                    $"Duplicate staff email '{user.Email}' in Platform:Staff.");
            }

            _users.Add(user);
        }
    }

    public StaffUser? FindByEmail(string email)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        lock (_gate)
        {
            return _users.SingleOrDefault(user => user.Email == normalized);
        }
    }

    public StaffUser? FindById(Guid id)
    {
        lock (_gate)
        {
            return _users.SingleOrDefault(user => user.Id == id);
        }
    }

    public IReadOnlyList<StaffUser> Snapshot()
    {
        lock (_gate)
        {
            return _users.ToArray();
        }
    }

    public void UpdateLastLogin(Guid id, DateTimeOffset at)
    {
        lock (_gate)
        {
            var user = _users.SingleOrDefault(existing => existing.Id == id);
            if (user is not null)
            {
                user.LastLoginAt = at;
            }
        }
    }

    public bool Add(StaffUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        lock (_gate)
        {
            if (_users.Any(existing => existing.Id == user.Id || existing.Email == user.Email))
            {
                return false;
            }

            _users.Add(user);
            return true;
        }
    }

    /// <summary>
    /// (/ /)
    /// store.
    /// </summary>
    public bool Update(StaffUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        lock (_gate)
        {
            return _users.Any(existing => existing.Id == user.Id);
        }
    }

    public bool Remove(Guid id)
    {
        lock (_gate)
        {
            return _users.RemoveAll(user => user.Id == id) > 0;
        }
    }
}
