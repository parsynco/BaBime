using System.Collections.Concurrent;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Identity;

internal interface IStaffRefreshTokenStore
{
    Task AddAsync(StaffRefreshTokenState state, CancellationToken cancellationToken = default);

    Task<StaffRefreshTokenState?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task SaveAsync(StaffRefreshTokenState state, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StaffRefreshTokenState>> ListFamilyAsync(
        Guid familyId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StaffRefreshTokenState>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}

internal sealed class EfStaffRefreshTokenStore(IAggregateRepository repository) : IStaffRefreshTokenStore
{
    private const string PlatformTenant = "platform";

    public Task AddAsync(StaffRefreshTokenState state, CancellationToken cancellationToken = default) =>
        repository.InsertAsync(AggregateMappings.ToRecord(state), cancellationToken);

    public async Task<StaffRefreshTokenState?> FindByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.StaffRefreshToken, tokenHash, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToStaffRefreshToken(record);
    }

    public Task SaveAsync(StaffRefreshTokenState state, CancellationToken cancellationToken = default) =>
        repository.UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken);

    public async Task<IReadOnlyList<StaffRefreshTokenState>> ListFamilyAsync(
        Guid familyId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByScopeAsync(
                PlatformTenant,
                AggregateRecordTypes.StaffRefreshToken,
                familyId.ToString("N"),
                cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToStaffRefreshToken).ToArray();
    }

    public async Task<IReadOnlyList<StaffRefreshTokenState>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByOwnerAsync(PlatformTenant, AggregateRecordTypes.StaffRefreshToken, userId, cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AggregateMappings.ToStaffRefreshToken).ToArray();
    }
}

internal sealed class InMemoryStaffRefreshTokenStore : IStaffRefreshTokenStore
{
    private readonly ConcurrentDictionary<Guid, StaffRefreshTokenState> _tokens = new();

    public Task AddAsync(StaffRefreshTokenState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_tokens.TryAdd(state.Id, state))
        {
            throw new InvalidOperationException($"Staff refresh token {state.Id} already exists.");
        }

        return Task.CompletedTask;
    }

    public Task<StaffRefreshTokenState?> FindByHashAsync(
        string tokenHash,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_tokens.Values.FirstOrDefault(token =>
            string.Equals(token.TokenHash, tokenHash, StringComparison.Ordinal)));

    public Task SaveAsync(StaffRefreshTokenState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        _tokens[state.Id] = state;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StaffRefreshTokenState>> ListFamilyAsync(
        Guid familyId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StaffRefreshTokenState>>(
            _tokens.Values.Where(token => token.FamilyId == familyId).ToArray());

    public Task<IReadOnlyList<StaffRefreshTokenState>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StaffRefreshTokenState>>(
            _tokens.Values.Where(token => token.UserId == userId).ToArray());
}

internal sealed class StaffRefreshTokenService(
    IStaffRefreshTokenStore store,
    IStaffDirectory staff,
    IOptions<StaffRefreshTokenOptions> options,
    TimeProvider timeProvider) : IStaffRefreshTokenService
{
    private readonly StaffRefreshTokenOptions _options = options.Value;

    public async Task<StaffRefreshTokenIssue> IssueAsync(
        StaffUser user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.IsActive)
        {
            throw new InvalidOperationException("Cannot issue a staff refresh token for an inactive user.");
        }

        var now = timeProvider.GetUtcNow();
        var familyId = Guid.NewGuid();
        return await CreateAsync(user, familyId, now, cancellationToken).ConfigureAwait(false);
    }

    public async Task<StaffRefreshRotationResult> RotateAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return StaffRefreshRotationResult.Fail("STAFF_REFRESH_INVALID", "نشست معتبر نیست.");
        }

        var hash = CustomerJwtIssuer.HashToken(token.Trim());
        var existing = await store.FindByHashAsync(hash, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return StaffRefreshRotationResult.Fail("STAFF_REFRESH_INVALID", "نشست معتبر نیست.");
        }

        var now = timeProvider.GetUtcNow();
        if (existing.RevokedAt is not null)
        {
            // A rotated token was replayed: invalidate the whole family.
            await RevokeFamilyAsync(existing.FamilyId, now, cancellationToken).ConfigureAwait(false);
            return StaffRefreshRotationResult.Fail(
                "STAFF_REFRESH_REUSED",
                "نشست قبلی باطل شده است؛ دوباره وارد شوید.");
        }

        if (existing.ExpiresAt <= now)
        {
            existing.RevokedAt = now;
            await store.SaveAsync(existing, cancellationToken).ConfigureAwait(false);
            return StaffRefreshRotationResult.Fail("STAFF_REFRESH_EXPIRED", "نشست منقضی شده است.");
        }

        var user = await staff.FindByIdAsync(existing.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || !user.IsActive)
        {
            await RevokeFamilyAsync(existing.FamilyId, now, cancellationToken).ConfigureAwait(false);
            return StaffRefreshRotationResult.Fail(
                "STAFF_ACCOUNT_INACTIVE",
                "حساب کاربری در دسترس نیست.");
        }

        existing.RevokedAt = now;
        existing.ReplacedAt = now;
        await store.SaveAsync(existing, cancellationToken).ConfigureAwait(false);

        var familyExpiry = existing.FamilyCreatedAt.AddDays(Math.Max(1, _options.AbsoluteLifetimeDays));
        var expiresAt = Min(now.AddDays(Math.Max(1, _options.LifetimeDays)), familyExpiry);
        if (expiresAt <= now)
        {
            return StaffRefreshRotationResult.Fail("STAFF_REFRESH_EXPIRED", "نشست منقضی شده است.");
        }

        var created = await CreateAsync(
            user,
            existing.FamilyId,
            now,
            cancellationToken,
            existing.FamilyCreatedAt,
            expiresAt).ConfigureAwait(false);
        return StaffRefreshRotationResult.Ok(user, created);
    }

    public async Task RevokeAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        var hash = CustomerJwtIssuer.HashToken(token.Trim());
        var existing = await store.FindByHashAsync(hash, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            await RevokeFamilyAsync(existing.FamilyId, timeProvider.GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var tokens = await store.ListForUserAsync(userId, cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        foreach (var token in tokens.Where(token => token.RevokedAt is null))
        {
            token.RevokedAt = now;
            await store.SaveAsync(token, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<StaffRefreshTokenIssue> CreateAsync(
        StaffUser user,
        Guid familyId,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        DateTimeOffset? familyCreatedAt = null,
        DateTimeOffset? expiresAt = null)
    {
        var token = CustomerJwtIssuer.GenerateRefreshToken();
        var familyStart = familyCreatedAt ?? now;
        var expiry = expiresAt ?? Min(
            now.AddDays(Math.Max(1, _options.LifetimeDays)),
            familyStart.AddDays(Math.Max(1, _options.AbsoluteLifetimeDays)));

        var state = new StaffRefreshTokenState
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TenantCode = user.TenantCode,
            FamilyId = familyId,
            TokenHash = CustomerJwtIssuer.HashToken(token),
            FamilyCreatedAt = familyStart,
            CreatedAt = now,
            ExpiresAt = expiry,
        };

        await store.AddAsync(state, cancellationToken).ConfigureAwait(false);
        return new StaffRefreshTokenIssue(token, expiry);
    }

    private async Task RevokeFamilyAsync(
        Guid familyId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tokens = await store.ListFamilyAsync(familyId, cancellationToken).ConfigureAwait(false);
        foreach (var token in tokens.Where(token => token.RevokedAt is null))
        {
            token.RevokedAt = now;
            await store.SaveAsync(token, cancellationToken).ConfigureAwait(false);
        }
    }

    private static DateTimeOffset Min(DateTimeOffset left, DateTimeOffset right) =>
        left <= right ? left : right;
}
