using InsuHub.Web.Hosting;
using InsuHub.Application.Orders;
using InsuHub.Application.Platform;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Orders;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

[IgnoreAntiforgeryToken]
public sealed class ProgressModel(
    IOrderService orders,
    IPaymentService payments,
    IOptions<PlatformOptions> platform) : PageModel
{
    public string TenantCode { get; set; } = string.Empty;
    public string InquiryId { get; set; } = string.Empty;
    public string? OrderId { get; set; }
    public string? PaymentId { get; set; }
    public string? Authority { get; set; }
    public string? Error { get; set; }
    public string? Message { get; set; }

    public void OnGet(string? inquiryId, string? tenantCode, string? orderId, string? paymentId, string? authority, string? error, string? message)
    {
        ViewData["Title"] = "نتیجه استعلام | InsuHub";
        InquiryId = inquiryId ?? "";
        TenantCode = tenantCode ?? platform.Value.DefaultTenantCode;
        OrderId = orderId;
        PaymentId = paymentId;
        Authority = authority;
        Error = error;
        Message = message;
    }

    public async Task<IActionResult> OnPostAcceptAsync(
        string? inquiryId, string? tenantCode, string? quoteId, string? additionalQuoteId, CancellationToken ct)
    {
        TenantCode = tenantCode ?? platform.Value.DefaultTenantCode;
        InquiryId = inquiryId ?? "";
        if (!Guid.TryParse(quoteId, out var qid))
        {
            return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, error = "نرخ انتخاب نشده است." });
        }
        Guid? addl = Guid.TryParse(additionalQuoteId, out var aid) ? aid : null;
        var result = await orders.AcceptQuoteAsync(new AcceptQuoteCommand(TenantCode, Guid.Empty, qid, addl), ct);
        if (!result.Succeeded || result.Order is null)
        {
            return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, error = result.ErrorMessage ?? "ثبت سفارش ممکن نشد." });
        }
        return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, orderId = result.Order.Id, message = $"سفارش #{result.Order.OrderNo} ثبت شد." });
    }

    public async Task<IActionResult> OnPostPayAsync(string? tenantCode, string? orderId, string? inquiryId, CancellationToken ct)
    {
        TenantCode = tenantCode ?? platform.Value.DefaultTenantCode;
        InquiryId = inquiryId ?? InquiryId;
        if (string.IsNullOrWhiteSpace(orderId))
        {
            return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, error = "سفارش نامعتبر است." });
        }
        var idempotency = Guid.NewGuid().ToString();
        var result = await payments.InitiateAsync(TenantCode, Guid.Empty, orderId, idempotency, cancellationToken: ct);
        if (!result.Succeeded || result.Payment is null)
        {
            return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, orderId = orderId, error = result.ErrorMessage ?? "اتصال به درگاه پرداخت ممکن نشد." });
        }
        if (!string.IsNullOrWhiteSpace(result.RedirectUrl) && result.Payment.Gateway != "mock")
        {
            return Redirect(result.RedirectUrl!);
        }
        return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, orderId = orderId, paymentId = result.Payment.Id, authority = result.Payment.Authority, message = "درگاه آزمایشی آماده است." });
    }

    public async Task<IActionResult> OnPostSimulateAsync(string? tenantCode, string? authority, string? inquiryId, CancellationToken ct)
    {
        TenantCode = tenantCode ?? platform.Value.DefaultTenantCode;
        InquiryId = inquiryId ?? InquiryId;
        if (string.IsNullOrWhiteSpace(authority))
        {
            return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, error = "authority نامعتبر است." });
        }
        await payments.HandleCallbackAsync(new PaymentCallbackCommand("mock", authority, "OK"), ct);
        return RedirectToPage(new { inquiryId = InquiryId, tenantCode = TenantCode, message = "پرداخت آزمایشی با موفقیت انجام شد." });
    }
}
