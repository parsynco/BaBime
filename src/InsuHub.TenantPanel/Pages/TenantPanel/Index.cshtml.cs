using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

public sealed class IndexModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "پنل کارگزاری | InsuHub";
        ViewData["Heading"] = "پنل Tenant";
    }
}
