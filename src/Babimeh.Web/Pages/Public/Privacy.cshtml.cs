using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Babimeh.Web.Pages.Public;

public sealed class PrivacyModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "حریم خصوصی | بابیمه";
        ViewData["Description"] = "نحوه جمع‌آوری و استفاده از داده‌های شخصی در پلتفرم بابیمه.";
    }
}
