using InsuHub.Application.Common;
using InsuHub.Domain.Tenancy;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class PaymentLinkReasonsModel(InsuHubDbContext db, ITenantContext tenant) : PageModel
{
    public IReadOnlyList<PaymentLinkReason> Items { get; private set; } = Array.Empty<PaymentLinkReason>();
    [BindProperty] public string Code { get; set; } = string.Empty;
    [BindProperty] public string Label { get; set; } = string.Empty;

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return;
        Items = await db.PaymentLinkReasons.AsNoTracking().Where(r => r.TenantCode == code).OrderBy(r => r.Code).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAddAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Label)) return RedirectToPage();
        var exists = await db.PaymentLinkReasons.AnyAsync(r => r.TenantCode == code && r.Code == Code, ct);
        if (!exists)
        {
            db.PaymentLinkReasons.Add(new PaymentLinkReason { TenantCode = code, Code = Code.Trim(), Label = Label.Trim(), Active = true });
            await db.SaveChangesAsync(ct);
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(Guid id, CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        var item = await db.PaymentLinkReasons.FirstOrDefaultAsync(r => r.Id == id && r.TenantCode == code, ct);
        if (item is not null) { item.Active = !item.Active; await db.SaveChangesAsync(ct); }
        return RedirectToPage();
    }
}