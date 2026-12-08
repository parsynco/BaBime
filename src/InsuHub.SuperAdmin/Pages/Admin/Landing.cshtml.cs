using System.Security.Claims;
using InsuHub.Application.Landing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class LandingModel(ILandingContentStore contentStore, ILandingLeadStore leadStore) : PageModel
{
    public int ContentCount { get; private set; }
    public int LeadCount { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "مدیریت لندینگ | InsuHub";
        ViewData["Heading"] = "مدیریت لندینگ";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        ContentCount = (await contentStore.ListAsync(cancellationToken).ConfigureAwait(false)).Count;
        LeadCount = (await leadStore.ListAsync(cancellationToken).ConfigureAwait(false)).Count;
    }
}
