using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantPanel)]
public sealed class OrdersModel(
    InsuHubDbContext db,
    IOrderStore orders,
    IIssuerReassignmentService reassignment,
    ITenantConfigService config,
    ITenantContext tenant) : PageModel
{
    public sealed record OrderRow(string Id, string Status, string? SellerId, string? IssuerId, decimal Amount, DateTimeOffset CreatedAt);
    public IReadOnlyList<OrderRow> Orders { get; private set; } = Array.Empty<OrderRow>();
    public IReadOnlyList<StaffOption> Issuers { get; private set; } = Array.Empty<StaffOption>();
    public bool CanReassign => User.IsInRole(StaffRoles.TenantAdmin);
    public string? Error { get; set; }

    public sealed record StaffOption(Guid Id, string Name);

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return;
        var all = await orders.ListForTenantAsync(code, ct);
        var filtered = User.IsInRole(StaffRoles.Seller)
            ? all.Where(o => o.SellerId == GetUserId()).ToList()
            : all;
        Orders = filtered.OrderByDescending(o => o.CreatedAt)
            .Take(200)
            .Select(o => new OrderRow(o.Id, o.StatusCode, o.SellerId == null ? null : o.SellerId.ToString(), o.IssuerId == null ? null : o.IssuerId.ToString(), o.TotalAmount, o.CreatedAt))
            .ToList();

        Issuers = await db.StaffUsers.AsNoTracking()
            .Where(s => s.TenantCode == code && s.Role == StaffRoles.IssuanceExpert && s.Status == StaffUserStatus.Active)
            .Select(s => new StaffOption(s.Id, s.DisplayName))
            .ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostReassignAsync(string orderId, Guid newIssuerId, string? reason, string? comment, CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        var actorId = GetUserId();
        var valueJson = await config.GetValueJsonAsync(code, "reassign_issuer.allowed_statuses", ct);
        var allowed = valueJson.Trim();
        if (allowed.StartsWith('['))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(allowed);
                allowed = string.Join(',', doc.RootElement.EnumerateArray().Select(e => e.GetString()).Where(s => !string.IsNullOrWhiteSpace(s)));
            }
            catch { allowed = string.Empty; }
        }
        try
        {
            if (string.IsNullOrWhiteSpace(reason) || string.IsNullOrWhiteSpace(comment))
                throw new InvalidOperationException("دلیل و توضیح الزامی است.");
            await reassignment.ReassignAsync(code, orderId, newIssuerId, allowed, reason, comment, actorId, ct);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            await OnGetAsync(ct);
            return Page();
        }
        return RedirectToPage();
    }

    private Guid GetUserId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;
}