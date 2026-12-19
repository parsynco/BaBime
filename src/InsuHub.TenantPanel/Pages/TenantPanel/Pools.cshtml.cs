using InsuHub.Application.Common;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class PoolsModel(InsuHubDbContext db, ITenantContext tenant) : PageModel
{
    public IReadOnlyList<SupportPool> Pools { get; private set; } = Array.Empty<SupportPool>();
    public IReadOnlyList<MemberView> Members { get; private set; } = Array.Empty<MemberView>();
    [BindProperty] public string Name { get; set; } = string.Empty;
    [BindProperty] public int Priority { get; set; } = 10;
    [BindProperty] public Guid PoolId { get; set; }
    [BindProperty] public Guid SupportUserId { get; set; }

    public sealed record MemberView(Guid PoolId, Guid SupportUserId, string Name);

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return;
        Pools = await db.SupportPools.AsNoTracking().Where(p => p.TenantCode == code).OrderBy(p => p.Priority).ToListAsync(ct);
        var poolIds = Pools.Select(p => p.Id).ToHashSet();
        var raw = await (from m in db.PoolMembers
                         join s in db.StaffUsers on m.SupportUserId equals s.Id
                         where poolIds.Contains(m.PoolId)
                         select new { m.PoolId, m.SupportUserId, s.DisplayName }).ToListAsync(ct);
        Members = raw.Select(r => new MemberView(r.PoolId, r.SupportUserId, r.DisplayName)).ToList();
    }

    public async Task<IActionResult> OnPostAddPoolAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        if (string.IsNullOrWhiteSpace(Name)) return RedirectToPage();
        db.SupportPools.Add(new SupportPool { TenantCode = code, Name = Name.Trim(), IsDefault = false, Priority = Priority });
        await db.SaveChangesAsync(ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddMemberAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        var pool = await db.SupportPools.FirstOrDefaultAsync(p => p.Id == PoolId && p.TenantCode == code, ct);
        if (pool is null) return RedirectToPage();
        var exists = await db.PoolMembers.AnyAsync(m => m.PoolId == PoolId && m.SupportUserId == SupportUserId, ct);
        if (!exists)
        {
            db.PoolMembers.Add(new PoolMember { PoolId = PoolId, SupportUserId = SupportUserId });
            await db.SaveChangesAsync(ct);
        }
        return RedirectToPage();
    }
}