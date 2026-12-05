using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages.Public;

public sealed class PrivacyModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "حریم خصوصی | InsuHub";
        ViewData["Description"] = "نحوه جمع‌آوری و استفاده از داده‌های شخصی در پلتفرم InsuHub.";
    }
}
