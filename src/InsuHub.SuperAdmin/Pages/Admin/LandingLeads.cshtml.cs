using System.Security.Claims;
using InsuHub.Application.Landing;
using InsuHub.Domain.Landing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class LandingLeadsModel(ILandingLeadStore store) : PageModel
{
    public IReadOnlyList<LandingLead> Leads { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "درخواست‌های لندینگ | مدیریت InsuHub";
        ViewData["Heading"] = "درخواست‌های لندینگ";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Leads = await store.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var deleted = await store.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        StatusMessage = deleted ? "درخواست حذف شد." : "درخواست یافت نشد.";
        return RedirectToPage();
    }
}
