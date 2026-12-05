using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.SuperAdmin;

public sealed class IndexModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "پنل مدیر پلتفرم | InsuHub";
        ViewData["Heading"] = "پنل Super Admin";
    }
}
