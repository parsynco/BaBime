using InsuHub.Application.Identity;
using InsuHub.Application.Platform;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Tenancy;

public static class StandaloneTenantSeeder
{
    public static async Task SeedAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        var platform = services.GetRequiredService<IOptions<PlatformOptions>>().Value;
        if (!platform.Standalone)
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenants = sp.GetRequiredService<ITenantDirectory>();
        var staff = sp.GetRequiredService<IStaffDirectory>();
        var hasher = sp.GetRequiredService<IStaffPasswordHasher>();
        var timeProvider = sp.GetRequiredService<TimeProvider>();

        var code = (platform.DefaultTenantCode ?? "demo-broker").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(code))
        {
            code = "demo-broker";
        }

        var tenant = await tenants.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            tenant = new Tenant
            {
                Code = code,
                Status = TenantStatus.Active,
                Branding = new TenantBranding
                {
                    DisplayName = "کارگزاری محلی",
                    PrimaryColor = "#0f766e",
                    SecondaryColor = "#0d9488",
                },
            };
            await tenants.CreateAsync(tenant, cancellationToken).ConfigureAwait(false);
        }

        var adminEmail = "admin@localhost";
        var existing = await staff.FindByEmailAsync(adminEmail, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            var user = StaffUser.Create(
                adminEmail,
                "مدیر کارگزاری",
                hasher.Hash("ChangeMe!Standalone1"),
                StaffRoles.TenantAdmin,
                code,
                StaffUserStatus.Active,
                createdAt: timeProvider.GetUtcNow());
            await staff.AddAsync(user, cancellationToken).ConfigureAwait(false);
        }
    }
}