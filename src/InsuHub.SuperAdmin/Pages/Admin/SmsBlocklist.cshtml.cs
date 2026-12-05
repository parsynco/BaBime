using InsuHub.Application.Common;
using InsuHub.Application.Notifications;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>Per-tenant SMS opt-out list (FR-NOTIF-005).</summary>
[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class SmsBlocklistModel(ISmsBlocklist blocklist, ITenantContext tenantContext) : PageModel
{
    public IReadOnlyList<SmsBlocklistEntry> Items { get; private set; } = [];

    public string? StatusMessage { get; private set; }

    public string? ErrorMessage { get; private set; }

    [BindProperty]
    public string PhoneNumber { get; set; } = string.Empty;

    [BindProperty]
    public string? Reason { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        if (PhoneNumbers.Normalize(PhoneNumber) is null)
        {
            ErrorMessage = "شماره موبایل معتبر نیست؛ نمونه: 09121234567.";
        }
        else
        {
            await blocklist.AddAsync(tenantCode, PhoneNumber, Reason, cancellationToken).ConfigureAwait(false);
            StatusMessage = "شماره به فهرست عدم دریافت پیامک اضافه شد.";
            PhoneNumber = string.Empty;
            Reason = null;
        }

        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveAsync(
        string phoneNumber,
        CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        await blocklist.RemoveAsync(tenantCode, phoneNumber, cancellationToken).ConfigureAwait(false);
        StatusMessage = "شماره از فهرست حذف شد.";
        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    private async Task LoadAsync(string tenantCode, CancellationToken cancellationToken)
    {
        Items = await blocklist.ListAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        ViewData["Title"] = "عدم دریافت پیامک | InsuHub";
        ViewData["Heading"] = "فهرست عدم دریافت پیامک";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
