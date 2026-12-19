using InsuHub.Application.Common;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class WorkflowModel(InsuHubDbContext db, ITenantContext tenant) : PageModel
{
    public IReadOnlyList<OrderStatusDefinition> Statuses { get; private set; } = Array.Empty<OrderStatusDefinition>();
    public IReadOnlyList<OrderTransitionDefinition> Transitions { get; private set; } = Array.Empty<OrderTransitionDefinition>();

    [BindProperty] public string Code { get; set; } = string.Empty;
    [BindProperty] public string Label { get; set; } = string.Empty;
    [BindProperty] public bool IsTerminal { get; set; }
    [BindProperty] public int SortOrder { get; set; } = 100;

    [BindProperty] public string FromCode { get; set; } = string.Empty;
    [BindProperty] public string ToCode { get; set; } = string.Empty;
    [BindProperty] public string AllowedRoles { get; set; } = string.Empty;
    [BindProperty] public bool RequiresReason { get; set; }
    [BindProperty] public bool RequiresComment { get; set; }


    public async Task OnGetAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return;
        Statuses = await db.OrderStatusDefinitions.AsNoTracking().Where(s => s.TenantCode == code).OrderBy(s => s.SortOrder).ToListAsync(ct);
        Transitions = await db.OrderTransitionDefinitions.AsNoTracking().Where(t => t.TenantCode == code).OrderBy(t => t.FromCode).ThenBy(t => t.ToCode).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAddStatusAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Label)) return RedirectToPage();
        if (!await db.OrderStatusDefinitions.AnyAsync(s => s.TenantCode == code && s.Code == Code, ct))
        {
            db.OrderStatusDefinitions.Add(new OrderStatusDefinition { TenantCode = code, Code = Code.Trim(), Label = Label.Trim(), IsTerminal = IsTerminal, SortOrder = SortOrder });
            await db.SaveChangesAsync(ct);
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateStatusAsync(Guid id, CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        var s = await db.OrderStatusDefinitions.FirstOrDefaultAsync(x => x.Id == id && x.TenantCode == code, ct);
        if (s is null) return RedirectToPage();
        s.Label = string.IsNullOrWhiteSpace(Label) ? s.Label : Label.Trim();
        s.IsTerminal = IsTerminal;
        s.SortOrder = SortOrder;
        await db.SaveChangesAsync(ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddTransitionAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        if (string.IsNullOrWhiteSpace(FromCode) || string.IsNullOrWhiteSpace(ToCode) || string.IsNullOrWhiteSpace(AllowedRoles)) return RedirectToPage();
        if (!await db.OrderTransitionDefinitions.AnyAsync(t => t.TenantCode == code && t.FromCode == FromCode && t.ToCode == ToCode, ct))
        {
            db.OrderTransitionDefinitions.Add(new OrderTransitionDefinition
            {
                TenantCode = code,
                FromCode = FromCode.Trim(),
                ToCode = ToCode.Trim(),
                AllowedRoles = AllowedRoles.Trim(),
                RequiresReason = RequiresReason,
                RequiresComment = RequiresComment,

            });
            await db.SaveChangesAsync(ct);
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteTransitionAsync(Guid id, CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        var t = await db.OrderTransitionDefinitions.FirstOrDefaultAsync(x => x.Id == id && x.TenantCode == code, ct);
        if (t is not null) { db.OrderTransitionDefinitions.Remove(t); await db.SaveChangesAsync(ct); }
        return RedirectToPage();
    }
}