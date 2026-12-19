using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Experts;
using InsuHub.Application.Orders;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Issuer.Pages.Issuer;

[Authorize(Policy = StaffPolicies.IssuerPanel)]
public sealed class IndexModel(
    ITenantContext tenant,
    IExpertQueueService queue) : PageModel
{
    public ExpertQueueView? Queue { get; private set; }
    public ExpertCaseDetail? Case { get; private set; }
    public string? TenantCode => tenant.TenantCode;
    public string? Error { get; set; }
    public string? Message { get; set; }
    public string Status { get; private set; } = "pending_review";
    public string Search { get; private set; } = string.Empty;
    public string? SelectedCaseId { get; private set; }
    public bool CanIssue => User.IsInRole(InsuHub.Domain.Identity.StaffRoles.IssuanceExpert)
        || User.IsInRole(InsuHub.Domain.Identity.StaffRoles.IssuanceSupervisor)
        || User.IsInRole(InsuHub.Domain.Identity.StaffRoles.TenantAdmin)
        || User.IsInRole(InsuHub.Domain.Identity.StaffRoles.PlatformAdmin);
    public bool IsSupportOnly => User.IsInRole(InsuHub.Domain.Identity.StaffRoles.Support) && !CanIssue;
    public bool CanForward => User.IsInRole(InsuHub.Domain.Identity.StaffRoles.Support) || User.IsInRole(InsuHub.Domain.Identity.StaffRoles.Seller);

    // Action form fields
    [BindProperty] public string? PolicyNumber { get; set; }
    [BindProperty] public string? TrackingCode { get; set; }
    [BindProperty] public string? Note { get; set; }
    [BindProperty] public string? ReasonCode { get; set; }

    public async Task OnGetAsync(
        string? status, string? search, string? caseId,
        string? message, string? error, CancellationToken ct)
    {
        ViewData["Title"] = "پنل صدور | InsuHub";
        ViewData["Heading"] = "صف کار صدور";
        Status = string.IsNullOrWhiteSpace(status) ? "pending_review" : status!;
        Search = search ?? string.Empty;
        Message = message;
        Error = error;
        SelectedCaseId = caseId;

        if (tenant.TenantCode is not { } code)
        {
            Error = "این حساب به هیچ کارگزاری متصل نیست.";
            return;
        }
        try
        {
            Queue = await queue.ListAsync(code, new ExpertQueueQuery(Status, Search, 100), ct);
            if (!string.IsNullOrWhiteSpace(caseId))
            {
                Case = await queue.GetAsync(code, caseId, ct);
                if (Case is not null)
                {
                    ReasonCode ??= (Case.ReasonCodes.Count > 0 ? Case.ReasonCodes[0] : ExpertReasonCodes.DocumentsMismatch);
                    Note ??= Case.ReviewNote;
                }
                else if (Error is null)
                {
                    Error = "پرونده یافت نشد.";
                }
            }
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    private ExpertActionContext? BuildContext(string orderId, int expectedVersion)
    {
        if (expectedVersion <= 0) return null;
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var staffUserId)) return null;
        var name = User.FindFirstValue(StaffClaims.DisplayName)
            ?? User.FindFirstValue(ClaimTypes.Email)
            ?? "کارشناس";
        if (tenant.TenantCode is not { } code) return null;
        return new ExpertActionContext(code, orderId, expectedVersion, staffUserId, name);
    }

    private bool IsIssuerActionAllowed() => CanIssue;

    public async Task<IActionResult> OnPostAssignAsync(
        string caseId, int expectedVersion, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.AssignAsync(ctx, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "پرونده به شما تخصیص یافت." });
    }

    public async Task<IActionResult> OnPostApproveAsync(
        string caseId, int expectedVersion, string? policyNumber, string? trackingCode, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        if (!IsIssuerActionAllowed())
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "این عملیات فقط برای کارشناس صدور مجاز است." });

        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.ApproveAsync(ctx, policyNumber, trackingCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        var msg = res.PolicyNumber is not null
            ? $"بیمه‌نامه {res.PolicyNumber} صادر شد."
            : "پرونده تأیید شد.";
        return RedirectToPage(new { status = Status, search = Search, caseId, message = msg });
    }

    public async Task<IActionResult> OnPostRejectAsync(
        string caseId, int expectedVersion, string reasonCode, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        if (!IsIssuerActionAllowed())
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "این عملیات فقط برای کارشناس صدور مجاز است." });

        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.RejectAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "پرونده رد شد." });
    }

    public async Task<IActionResult> OnPostRequestDocumentsAsync(
        string caseId, int expectedVersion, string reasonCode, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        if (!IsIssuerActionAllowed())
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "این عملیات فقط برای کارشناس صدور مجاز است." });

        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.RequestDocumentsAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "درخواست مدرک ثبت شد." });
    }

    public async Task<IActionResult> OnPostReturnToSupportAsync(
        string caseId, int expectedVersion, string reasonCode, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        if (!IsIssuerActionAllowed())
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "این عملیات فقط برای کارشناس صدور مجاز است." });

        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.ReturnToSupportAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "پرونده به پشتیبان برگشت داده شد." });
    }

    public async Task<IActionResult> OnPostReturnToSellerAsync(
        string caseId, int expectedVersion, string reasonCode, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        if (!IsIssuerActionAllowed())
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "این عملیات فقط برای کارشناس صدور مجاز است." });

        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.ReturnToSellerAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "پرونده به فروشنده برگشت داده شد." });
    }

    public async Task<IActionResult> OnPostResolveReturnAsync(
        string caseId, int expectedVersion, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.ResolveReturnAsync(ctx, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "برگشت حل شد." });
    }

    public async Task<IActionResult> OnPostForwardToSellerAsync(
        string caseId, int expectedVersion, string reasonCode, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.ForwardToSellerAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "پرونده به فروشنده فوروارد شد." });
    }

    public async Task<IActionResult> OnPostForwardToSupportAsync(
        string caseId, int expectedVersion, string reasonCode, string? note, string? status, string? search, CancellationToken ct)
    {
        Status = string.IsNullOrWhiteSpace(status) ? Status : status!;
        Search = search ?? Search;
        var ctx = BuildContext(caseId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = "درخواست نامعتبر است." });
        var res = await queue.ForwardToSupportAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { status = Status, search = Search, caseId, error = res.ErrorMessage });
        return RedirectToPage(new { status = Status, search = Search, caseId, message = "پرونده به پشتیبان فوروارد شد." });
    }
}
