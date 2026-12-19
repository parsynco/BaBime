using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;

namespace InsuHub.Domain.Tests;

/// <summary>
/// Phase 2: login routing matrix and panel policies (docs 1, 2, 4, 6).
/// </summary>
public sealed class Phase2LoginRoutingTests
{
    [Theory]
    [InlineData(StaffRoles.PlatformAdmin, "/admin")]
    [InlineData(StaffRoles.TenantAdmin, "/tenant")]
    [InlineData(StaffRoles.Seller, "/tenant")]
    [InlineData(StaffRoles.TenantFinance, "/tenant")]
    [InlineData(StaffRoles.Support, "/issuer")]
    [InlineData(StaffRoles.IssuanceExpert, "/issuer")]
    [InlineData(StaffRoles.IssuanceSupervisor, "/issuer")]
    public void ForRoleRoutesEachRoleToItsPanel(string role, string expected)
    {
        Assert.Equal(expected, StaffRedirects.ForRole(role));
    }

    private static AuthorizationOptions BuildOptions()
    {
        var options = new AuthorizationOptions();
        StaffPolicies.Configure(options);
        return options;
    }

    private static string[] Roles(string policy)
    {
        var found = BuildOptions().GetPolicy(policy);
        Assert.NotNull(found);
        return found!.Requirements
            .OfType<Microsoft.AspNetCore.Authorization.Infrastructure.RolesAuthorizationRequirement>()
            .SelectMany(r => r.AllowedRoles)
            .ToArray();
    }

    [Fact]
    public void PlatformAdminPolicyOnlyAllowsPlatformAdmin()
    {
        Assert.Equal(new[] { StaffRoles.PlatformAdmin }, Roles(StaffPolicies.PlatformAdmin));
    }

    [Fact]
    public void SupportPolicyAllowsSupportButNotSellerOrFinance()
    {
        var roles = Roles(StaffPolicies.Support);
        Assert.Contains(StaffRoles.Support, roles);
        Assert.DoesNotContain(StaffRoles.Seller, roles);
        Assert.DoesNotContain(StaffRoles.TenantFinance, roles);
    }

    [Fact]
    public void TenantPanelAllowsSellerAndAccountantButNotSupportOrIssuer()
    {
        var roles = Roles(StaffPolicies.TenantPanel);
        Assert.Contains(StaffRoles.Seller, roles);
        Assert.Contains(StaffRoles.TenantFinance, roles);
        Assert.DoesNotContain(StaffRoles.Support, roles);
        Assert.DoesNotContain(StaffRoles.IssuanceExpert, roles);
    }

    [Fact]
    public void IssuerPanelAllowsIssuerAndSupportOnly()
    {
        var roles = Roles(StaffPolicies.IssuerPanel);
        Assert.Contains(StaffRoles.IssuanceExpert, roles);
        Assert.Contains(StaffRoles.Support, roles);
        Assert.DoesNotContain(StaffRoles.Seller, roles);
        Assert.DoesNotContain(StaffRoles.TenantFinance, roles);
    }
}
