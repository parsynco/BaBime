using Babimeh.Application.Platform;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace Babimeh.Web.Pages.Public;

public sealed class IndexModel(IOptions<PlatformOptions> platform) : PageModel
{
    public string IssuerUrl => platform.Value.IssuerUrl;

    public void OnGet()
    {
        ViewData["Title"] = "بابیمه | استعلام و صدور آنلاین بیمه خودرو";
        ViewData["Description"] =
            "پلاک و کد ملی را وارد کنید، تخفیف و سابقه بیمه را خودکار استعلام بگیرید و بیمه خودرو را آنلاین مقایسه و صادر کنید.";
    }
}
