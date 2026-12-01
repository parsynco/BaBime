using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Babimeh.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Identity;

internal static class StaffSeeder
{
    /// <summary>
    ///.
    /// / production.
    /// </summary>
    public static async Task SeedAsync(
        BabimehDbContext context,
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

        var existing = await context.StaffUsers
            .IgnoreQueryFilters()
            .Select(user => user.Email)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var emails = new HashSet<string>(existing, StringComparer.Ordinal);
        var changed = false;

        foreach (var seed in options.Staff)
        {
            var user = seed.ToUser(hasher);
            if (!emails.Add(user.Email))
            {
                continue;
            }

            context.StaffUsers.Add(user);
            changed = true;
        }

        if (changed)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
