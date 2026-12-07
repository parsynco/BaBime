using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Identity;

internal static class StaffSeeder
{
    /// <summary>
    /// Seeds development staff users. Already-seeded users are left untouched so that
    /// enrollment state (TOTP secret, recovery codes, device trust, etc.) is preserved
    /// across restarts. Rows that can no longer be read (e.g. encrypted with an old
    /// key) are removed and re-created as a fallback.
    /// </summary>
    public static async Task SeedAsync(
        InsuHubDbContext context,
        StaffSeedOptions options,
        IStaffPasswordHasher hasher,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(hasher);

        if (options.Staff.Count == 0)
        {
            return;
        }

        var changed = false;
        foreach (var seed in options.Staff)
        {
            var email = StaffUser.NormalizeEmail(seed.Email);
            if (email.Length == 0)
            {
                continue;
            }

            // If the row already exists and can be read, do not seed again.
            StaffUser? existing = null;
            var loadFailed = false;
            try
            {
                existing = await context.StaffUsers
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(user => user.Email == email, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch
            {
                loadFailed = true;
            }

            if (loadFailed)
            {
                await context.Database
                    .ExecuteSqlInterpolatedAsync(
                        $"DELETE FROM users WHERE email = {email}",
                        cancellationToken)
                    .ConfigureAwait(false);

                context.StaffUsers.Add(seed.ToUser(hasher));
                changed = true;
                continue;
            }

            if (existing is not null)
            {
                // Already seeded: preserve TOTP/enrollment/device state.
                continue;
            }

            context.StaffUsers.Add(seed.ToUser(hasher));
            changed = true;
        }

        if (changed)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
