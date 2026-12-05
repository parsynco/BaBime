using InsuHub.Web.Hosting;
using InsuHub.Application.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages.App;

public sealed class LogoutModel(ICustomerOtpService otp) : PageModel
{
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (Request.Cookies.TryGetValue("insuhub.customer.refresh", out var rt) && !string.IsNullOrWhiteSpace(rt))
        {
            await otp.RevokeRefreshTokenAsync(rt, ct);
        }
        Response.Cookies.Delete("insuhub.customer.access", new CookieOptions { Path = "/" });
        Response.Cookies.Delete("insuhub.customer.refresh", new CookieOptions { Path = "/api/v1/auth" });
        return Redirect("/app");
    }
}