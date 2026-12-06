using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages.Public;

public sealed class ContactModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "تماس با ما | InsuHub";
        ViewData["Description"] = "راه‌های ارتباط با تیم InsuHub.";
    }
}