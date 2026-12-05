using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages.Public;

public sealed class TermsModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "شرایط استفاده | InsuHub";
        ViewData["Description"] = "شرایط استفاده از پلتفرم InsuHub.";
    }
}
