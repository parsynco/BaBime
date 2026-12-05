using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Platform;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>Per-tenant module switches (FR-ADM-010).</summary>
[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class FlagsModel(IFeatureFlagService flags, ITenantContext tenantContext) : PageModel
{
    public IReadOnlyList<FeatureFlag> Items { get; private set; } = [];

    public string? StatusMessage { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        ViewData["Title"] = "ماژول‌های فعال | InsuHub";
        ViewData["Heading"] = "ماژول‌ها و Feature Flag";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(
        string key,
        bool enabled,
        CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode || !FeatureFlagKeys.IsKnown(key))
        {
            return NotFound();
        }

        var actor = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;
        await flags.SetAsync(tenantCode, key, enabled, actor, cancellationToken).ConfigureAwait(false);
        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        StatusMessage = enabled ? "ماژول فعال شد." : "ماژول غیرفعال شد.";
        ViewData["Title"] = "ماژول‌های فعال | InsuHub";
        ViewData["Heading"] = "ماژول‌ها و Feature Flag";
        return Page();
    }

    private async Task LoadAsync(string tenantCode, CancellationToken cancellationToken) =>
        Items = await flags.ListAsync(tenantCode, cancellationToken).ConfigureAwait(false);
}
