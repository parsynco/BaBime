using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Babimeh.Domain.Tenancy;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
///. production
///.
/// </summary>
public sealed class StaffSeedOptions
{
    public const string SectionName = "Platform";

    public List<StaffSeed> Staff { get; set; } = [];
}

public sealed class StaffSeed
{
    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string? TenantCode { get; set; }

    public StaffUser ToUser(IStaffPasswordHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);

        var email = StaffUser.NormalizeEmail(Email);
        if (email.Length == 0 || string.IsNullOrWhiteSpace(Password))
        {
            throw new InvalidOperationException("Platform:Staff requires email and password.");
        }

        if (!StaffRoles.IsValid(Role) || Role is StaffRoles.Customer or StaffRoles.ServiceAccount)
        {
            throw new InvalidOperationException(
                $"Staff user '{email}' has invalid role '{Role}'.");
        }

        return StaffUser.Create(
            email,
            string.IsNullOrWhiteSpace(DisplayName) ? email : DisplayName,
            hasher.Hash(Password),
            Role,
            string.IsNullOrWhiteSpace(TenantCode) ? null : Tenant.NormalizeCode(TenantCode));
    }
}
