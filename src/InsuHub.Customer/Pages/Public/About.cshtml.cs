using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages.Public;

public sealed class AboutModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "درباره InsuHub";
        ViewData["Description"] = "InsuHub پلتفرم اشتراکی استعلام و صدور بیمه خودرو برای کارگزاری‌های بیمه است.";
    }
}
