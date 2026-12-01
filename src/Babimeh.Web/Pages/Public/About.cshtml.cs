using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Babimeh.Web.Pages.Public;

public sealed class AboutModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "درباره بابیمه";
        ViewData["Description"] = "بابیمه پلتفرم اشتراکی استعلام و صدور بیمه خودرو برای کارگزاری‌های بیمه است.";
    }
}
