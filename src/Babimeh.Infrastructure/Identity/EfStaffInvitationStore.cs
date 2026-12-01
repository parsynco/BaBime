using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Babimeh.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
/// staff PostgreSQL SHA-256
///. /.
/// </summary>
public sealed class EfStaffInvitationStore(
    IDbContextFactory<BabimehDbContext> contextFactory,
    TimeProvider timeProvider) : IStaffInvitationStore
{
    public async Task<StaffIssuedInvitation> IssueAsync(
        Guid userId,
        string tenantCode,
        TimeSpan lifetime,
        CancellationToken cancellationToken = default)
    {
        tenantCode ??= string.Empty;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);

        var token = InvitationToken.Create();
        var now = timeProvider.GetUtcNow();
        var invitation = StaffInvitation.Create(
            userId,
            tenantCode,
            InvitationToken.Hash(token),
            now.Add(lifetime),
            now);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        // user_id.
        await context.StaffInvitations
            .Where(existing => existing.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        context.StaffInvitations.Add(invitation);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new StaffIssuedInvitation(
            token,
            new StaffInvitationTicket(invitation.UserId, invitation.TenantCode, invitation.ExpiresAt));
    }

    public async Task<StaffInvitationTicket?> PeekAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        var hash = HashOrNull(token);
        if (hash is null)
        {
            return null;
        }

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var invitation = await context.StaffInvitations
            .AsNoTracking()
            .SingleOrDefaultAsync(existing => existing.TokenHash == hash, cancellationToken)
            .ConfigureAwait(false);

        if (invitation is null)
        {
            return null;
        }

        if (invitation.IsExpired(timeProvider.GetUtcNow()))
        {
            await context.StaffInvitations
                .Where(existing => existing.Id == invitation.Id)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            return null;
        }

        return new StaffInvitationTicket(
            invitation.UserId,
            invitation.TenantCode,
            invitation.ExpiresAt);
    }

    public async Task<StaffInvitationTicket?> RedeemAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        var hash = HashOrNull(token);
        if (hash is null)
        {
            return null;
        }

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        // DateTimeOffset SQLite.
        var invitation = await context.StaffInvitations
            .AsNoTracking()
            .SingleOrDefaultAsync(existing => existing.TokenHash == hash, cancellationToken)
            .ConfigureAwait(false);

        if (invitation is null || invitation.IsExpired(timeProvider.GetUtcNow()))
        {
            return null;
        }

        //.
        var deleted = await context.StaffInvitations
            .Where(existing => existing.Id == invitation.Id && existing.TokenHash == hash)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return deleted == 1
            ? new StaffInvitationTicket(invitation.UserId, invitation.TenantCode, invitation.ExpiresAt)
            : null;
    }

    public async Task RevokeForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        await context.StaffInvitations
            .Where(existing => existing.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static string? HashOrNull(string? token) =>
        string.IsNullOrWhiteSpace(token) ? null : InvitationToken.Hash(token.Trim());
}
