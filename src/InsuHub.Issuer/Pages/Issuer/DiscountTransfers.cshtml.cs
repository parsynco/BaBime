using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.DiscountTransfers;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Issuer.Pages.Issuer;

[Authorize(Policy = StaffPolicies.Expert)]
public sealed class DiscountTransfersModel(
    ITenantContext tenant,
    IDiscountTransferReviewService review) : PageModel
{
    public DiscountReviewListView? List { get; private set; }
    public DiscountReviewDetail? Detail { get; private set; }
    public string? TenantCode => tenant.TenantCode;
    public string? Error { get; set; }
    public string? Message { get; set; }
    public Guid? SelectedId { get; private set; }
    public string? Note { get; set; }
    public string ReasonCode { get; set; } = DiscountReviewReasonCodes.DocumentsIncomplete;

    [BindProperty] public string? FormNote { get; set; }
    [BindProperty] public string? FormReasonCode { get; set; }

    public async Task OnGetAsync(Guid? requestId, string? message, string? error, CancellationToken ct)
    {
        ViewData["Title"] = "انتقال تخفیف | InsuHub";
        ViewData["Heading"] = "بررسی انتقال تخفیف";
        Message = message;
        Error = error;
        SelectedId = requestId;
        if (tenant.TenantCode is not { } code)
        {
            Error = "این حساب به هیچ کارگزاری متصل نیست.";
            return;
        }
        try
        {
            List = await review.ListAsync(code, new DiscountReviewQuery("pending_review", null, 50), ct);
            if (requestId is { } id)
            {
                Detail = await review.GetAsync(code, id, ct);
                if (Detail is not null)
                {
                    Note = Detail.ReviewNote;
                    ReasonCode = Detail.ReasonCodes.Count > 0 ? Detail.ReasonCodes[0] : DiscountReviewReasonCodes.DocumentsIncomplete;
                }
                else if (Error is null)
                {
                    Error = "درخواست یافت نشد.";
                }
            }
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    private DiscountReviewActionContext? BuildContext(Guid requestId, int expectedVersion)
    {
        if (expectedVersion <= 0) return null;
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idValue, out var staffUserId)) return null;
        var name = User.FindFirstValue(StaffClaims.DisplayName)
            ?? User.FindFirstValue(ClaimTypes.Email)
            ?? "کارشناس";
        if (tenant.TenantCode is not { } code) return null;
        return new DiscountReviewActionContext(code, requestId, expectedVersion, staffUserId, name);
    }

    public async Task<IActionResult> OnPostApproveAsync(Guid requestId, int expectedVersion, string? note, string? status, string? search, CancellationToken ct)
    {
        var ctx = BuildContext(requestId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { requestId, error = "درخواست نامعتبر است." });
        var res = await review.ApproveAsync(ctx, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { requestId, error = res.ErrorMessage });
        return RedirectToPage(new { requestId, message = $"درخواست #{requestId} تأیید شد." });
    }

    public async Task<IActionResult> OnPostRejectAsync(Guid requestId, int expectedVersion, string reasonCode, string? note, CancellationToken ct)
    {
        var ctx = BuildContext(requestId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { requestId, error = "درخواست نامعتبر است." });
        var res = await review.RejectAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { requestId, error = res.ErrorMessage });
        return RedirectToPage(new { requestId, message = "درخواست رد شد." });
    }

    public async Task<IActionResult> OnPostRequestDocumentsAsync(Guid requestId, int expectedVersion, string reasonCode, string? note, CancellationToken ct)
    {
        var ctx = BuildContext(requestId, expectedVersion);
        if (ctx is null)
            return RedirectToPage(new { requestId, error = "درخواست نامعتبر است." });
        var res = await review.RequestDocumentsAsync(ctx, reasonCode, note, ct);
        if (!res.Succeeded)
            return RedirectToPage(new { requestId, error = res.ErrorMessage });
        return RedirectToPage(new { requestId, message = "درخواست مدرک ثبت شد." });
    }
}
