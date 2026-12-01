using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Babimeh.Web.Pages.Public;

public sealed class TermsModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "شرایط استفاده | بابیمه";
        ViewData["Description"] = "شرایط استفاده از پلتفرم بابیمه.";
    }
}
