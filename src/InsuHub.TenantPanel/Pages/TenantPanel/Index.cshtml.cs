using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantPanel)]
public sealed class IndexModel : PageModel
{
    public bool IsTenantAdmin => User.IsInRole(StaffRoles.TenantAdmin) || User.IsInRole(StaffRoles.PlatformAdmin);
    public bool IsSeller => User.IsInRole(StaffRoles.Seller);
    public bool IsFinance => User.IsInRole(StaffRoles.TenantFinance);

    public void OnGet()
    {
        ViewData["Title"] = "پنل کارگزاری | InsuHub";
        ViewData["Heading"] = "پنل Tenant";
    }
}
