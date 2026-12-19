using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Orders;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Issuer.Pages.Issuer;

[Authorize(Policy = StaffPolicies.IssuerPanel)]
public sealed class SupportModel(
    ITenantContext tenant,
    IOrderStore orders,
    IOrderCommentService comments,
    IOrderDocumentService documents,
    IPaymentLinkService paymentLinks,
    InsuHubDbContext db) : PageModel
{
    public IReadOnlyList<AssignedOrder> Items { get; private set; } = Array.Empty<AssignedOrder>();
    public IReadOnlyList<PaymentLinkReasonView> Reasons { get; private set; } = Array.Empty<PaymentLinkReasonView>();
    public string? Message { get; set; }
    public string? Error { get; set; }
    [BindProperty] public string? SelectedOrderId { get; set; }
    [BindProperty] public string? CallLog { get; set; }
    [BindProperty] public string? FileUrl { get; set; }
    [BindProperty] public Guid ReasonId { get; set; }
    [BindProperty] public long Amount { get; set; }

    public sealed record AssignedOrder(string Id, string Status, long Amount, DateTimeOffset CreatedAt);
    public sealed record PaymentLinkReasonView(Guid Id, string Label);

    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var g) ? g : Guid.Empty;

    public bool IsSupport => User.IsInRole(InsuHub.Domain.Identity.StaffRoles.Support);
    public bool IsIssuer => User.IsInRole(InsuHub.Domain.Identity.StaffRoles.IssuanceExpert) || User.IsInRole(InsuHub.Domain.Identity.StaffRoles.IssuanceSupervisor);

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return;
        var all = await orders.ListForTenantAsync(code, ct);
        Items = all.Where(o => o.AssignedSupportId == UserId).Select(o => new AssignedOrder(o.Id, o.StatusCode ?? "pending", o.TotalAmount, o.CreatedAt)).ToList();
        Reasons = await db.PaymentLinkReasons.AsNoTracking().Where(r => r.TenantCode == code && r.Active).Select(r => new PaymentLinkReasonView(r.Id, r.Label)).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostCallLogAsync(CancellationToken ct)
    {
        if (!IsSupport) return Forbid();
        if (tenant.TenantCode is not { } code || string.IsNullOrWhiteSpace(SelectedOrderId) || string.IsNullOrWhiteSpace(CallLog)) return RedirectToPage();
        await comments.AddCallLogAsync(code, SelectedOrderId, UserId, "support", CallLog, ct);
        return RedirectToPage(new { message = "تماس ثبت شد." });
    }

    public async Task<IActionResult> OnPostUploadAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code || string.IsNullOrWhiteSpace(SelectedOrderId) || string.IsNullOrWhiteSpace(FileUrl)) return RedirectToPage();
        await documents.AddAsync(code, SelectedOrderId, UserId, "support", FileUrl, ct);
        return RedirectToPage(new { message = "فایل ثبت شد." });
    }

    public async Task<IActionResult> OnPostPaymentLinkAsync(CancellationToken ct)
    {
        if (!IsSupport) return Forbid();
        if (tenant.TenantCode is not { } code || string.IsNullOrWhiteSpace(SelectedOrderId) || ReasonId == Guid.Empty) return RedirectToPage();
        try
        {
            await paymentLinks.CreateAsync(code, SelectedOrderId, Amount, ReasonId, null, UserId, "support", 3600, ct);
            return RedirectToPage(new { message = "لینک پرداخت ایجاد شد." });
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            await OnGetAsync(ct);
            return Page();
        }
    }
}