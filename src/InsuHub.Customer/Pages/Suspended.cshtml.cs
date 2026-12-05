using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages;

[AllowAnonymous]
public sealed class SuspendedModel : PageModel
{
    public string? TenantCode { get; private set; }

    public void OnGet(string? tenant)
    {
        TenantCode = string.IsNullOrWhiteSpace(tenant) ? null : tenant.Trim().ToLowerInvariant();
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
