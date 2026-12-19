using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Web.Auth;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.Finance)]
public sealed class AccountantQueueModel(IAccountantQueueService queue, ITenantContext tenant) : PageModel
{
    public IReadOnlyList<AccountantQueueItem> Items { get; private set; } = Array.Empty<AccountantQueueItem>();
    public string? Message { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is { } code)
        {
            Items = await queue.ListPendingAsync(code, ct);
        }
    }

    public async Task<IActionResult> OnPostApproveAsync(Guid paymentId, CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return Page();
        var staffId = Guid.TryParse(User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;
        await queue.ApproveAsync(code, paymentId, staffId, ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRejectAsync(Guid paymentId, string reason, CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return Page();
        var staffId = Guid.TryParse(User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;
        await queue.RejectAsync(code, paymentId, staffId, reason, ct);
        return RedirectToPage();
    }
}