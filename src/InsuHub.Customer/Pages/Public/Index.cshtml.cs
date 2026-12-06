using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages.Public;

public sealed class IndexModel : PageModel
{
    public void OnGet()
    {
        ViewData["Title"] = "InsuHub | استعلام و صدور آنلاین بیمه خودرو";
        ViewData["Description"] =
            "پلاک و کد ملی را وارد کنید، تخفیف و سابقه بیمه را خودکار استعلام بگیرید و بیمه خودرو را آنلاین مقایسه و صادر کنید.";
    }
}