using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[AllowAnonymous]
public sealed class DeniedModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "دسترسی غیرمجاز | InsuHub";
        Response.StatusCode = StatusCodes.Status403Forbidden;
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
