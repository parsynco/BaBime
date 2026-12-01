using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Babimeh.Web.Pages.Admin;

[AllowAnonymous]
public sealed class DeniedModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "دسترسی غیرمجاز | بابیمه";
        Response.StatusCode = StatusCodes.Status403Forbidden;
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
