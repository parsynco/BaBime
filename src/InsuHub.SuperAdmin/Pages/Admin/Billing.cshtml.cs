using System.Globalization;
using System.Security.Claims;
using InsuHub.Application.Billing;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// FR-BIZ-005/007/025: VAT
/// SaaS.
/// </summary>
[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class BillingModel(
    ITenantDirectory tenants,
    IPlanService plans,
    IInvoiceService invoices,
    ISubscriptionLifecycleService lifecycle,
    IReferralCreditService referralCredits,
    InvoiceOptions invoiceOptions) : PageModel
{
    public Tenant Tenant { get; private set; } = null!;

    public TenantSubscription? Subscription { get; private set; }

    public SubscriptionPlan? Plan { get; private set; }

    public PlanUsage? Usage { get; private set; }

    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionInvoice> PagedInvoices { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionInvoice>.Empty();

    public IReadOnlyList<SubscriptionInvoice> Invoices { get; private set; } = [];

    public TenantReferral? Referral { get; private set; }

    public int VatPercent => invoiceOptions.VatPercent;

    /// <summary>.</summary>
    public long? PeriodPrice { get; private set; }

    public DateOnly? DefaultPeriodStart { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(string code, CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        var tenant = await LoadAsync(code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return NotFound();
        }

        ViewData["Title"] = $"صورتحساب {tenant.Branding.DisplayName} | مدیریت InsuHub";
        ViewData["Heading"] = "صورتحساب اشتراک";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }

    public async Task<IActionResult> OnPostIssueAsync(
        string code,
        string? periodStart,
        CancellationToken cancellationToken)
    {
        var tenant = await LoadAsync(code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return NotFound();
        }

        DateOnly? start = null;
        if (!string.IsNullOrWhiteSpace(periodStart))
        {
            if (!DateOnly.TryParseExact(
                    periodStart.Trim(),
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsed))
            {
                ErrorMessage = "تاریخ شروع دوره معتبر نیست.";
                return RedirectToPage(new { code = tenant.Code });
            }

            start = parsed;
        }

        var result = await invoices
            .IssueAsync(ActorEmail(), ActorId(), tenant.Code, start, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded && result.Invoice is { } invoice)
        {
            StatusMessage = $"صورتحساب {invoice.InvoiceNo} با مبلغ {invoice.TotalAmount:N0} ریال صادر شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "صدور صورتحساب انجام نشد.";
        }

        return RedirectToPage(new { code = tenant.Code });
    }

    public async Task<IActionResult> OnPostSetDiscountAsync(
        string code,
        int contractDiscountPercent,
        CancellationToken cancellationToken)
    {
        var result = await lifecycle
            .SetContractDiscountAsync(code, contractDiscountPercent, ActorId(), cancellationToken)
            .ConfigureAwait(false);
        SetResult(result);
        return RedirectToPage(new { code });
    }

    public async Task<IActionResult> OnPostSetAutoRenewAsync(
        string code,
        bool enabled,
        CancellationToken cancellationToken)
    {
        var result = await lifecycle
            .SetAutoRenewAsync(code, enabled, ActorId(), cancellationToken)
            .ConfigureAwait(false);
        SetResult(result);
        return RedirectToPage(new { code });
    }

    public async Task<IActionResult> OnPostStartTrialAsync(
        string code,
        int days,
        CancellationToken cancellationToken)
    {
        var result = await lifecycle
            .StartTrialAsync(code, days, ActorId(), cancellationToken)
            .ConfigureAwait(false);
        SetResult(result);
        return RedirectToPage(new { code });
    }

    public async Task<IActionResult> OnPostRegisterReferralAsync(
        string code,
        string referrerCode,
        CancellationToken cancellationToken)
    {
        var result = await referralCredits
            .RegisterAsync(referrerCode, code, ActorId(), cancellationToken)
            .ConfigureAwait(false);
        SetResult(result);
        return RedirectToPage(new { code });
    }

    public async Task<IActionResult> OnPostResumeAsync(string code, CancellationToken cancellationToken)
    {
        var result = await lifecycle
            .ResumeAsync(code, ActorId(), cancellationToken)
            .ConfigureAwait(false);
        SetResult(result);
        return RedirectToPage(new { code });
    }

    public async Task<IActionResult> OnPostMarkPaidAsync(
        string code,
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        var result = await invoices.MarkPaidAsync(code, invoiceId, ActorId(), cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
        {
            StatusMessage = "پرداخت صورتحساب ثبت شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "ثبت پرداخت انجام نشد.";
        }

        return RedirectToPage(new { code });
    }

    public async Task<IActionResult> OnPostMarkFailedAsync(
        string code,
        Guid invoiceId,
        string reason,
        CancellationToken cancellationToken)
    {
        var result = await invoices
            .MarkFailedAsync(code, invoiceId, reason, ActorId(), cancellationToken)
            .ConfigureAwait(false);
        if (result.Succeeded)
        {
            StatusMessage = "عدم پرداخت صورتحساب ثبت شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "ثبت عدم پرداخت انجام نشد.";
        }

        return RedirectToPage(new { code });
    }

    private void SetResult(PlanResult result)
    {
        if (result.Succeeded)
        {
            StatusMessage = "تنظیمات اشتراک به‌روزرسانی شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "به‌روزرسانی اشتراک انجام نشد.";
        }
    }

    private async Task<Tenant?> LoadAsync(string code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var tenant = await tenants.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return null;
        }

        Tenant = tenant;
        Subscription = await plans.GetSubscriptionAsync(Tenant.Code, cancellationToken).ConfigureAwait(false);
        if (Subscription is null)
        {
            return Tenant;
        }

        Plan = (await plans.ListPlansAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(plan => string.Equals(plan.Code, Subscription.PlanCode, StringComparison.Ordinal));
        PeriodPrice = Plan is null
            ? null
            : Subscription.BillingPeriod switch
            {
                BillingPeriods.Quarterly => Plan.MonthlyPrice * 3,
                BillingPeriods.Yearly => Plan.AnnualPrice > 0 ? Plan.AnnualPrice : Plan.MonthlyPrice * 12,
                _ => Plan.MonthlyPrice,
            };
        Usage = await plans.GetUsageAsync(Tenant.Code, cancellationToken).ConfigureAwait(false);
        Invoices = await invoices.ListAsync(Tenant.Code, cancellationToken).ConfigureAwait(false);
        PagedInvoices = InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionInvoice>.From(Invoices, CurrentPage, PageSize);
        Referral = await referralCredits.GetForTenantAsync(Tenant.Code, cancellationToken).ConfigureAwait(false);

        if (Invoices.Count == 0)
        {
            DefaultPeriodStart = DateOnly.FromDateTime(Subscription.StartedAt.UtcDateTime);
        }
        else
        {
            DefaultPeriodStart = Invoices.Max(invoice => invoice.PeriodEnd).AddDays(1);
        }

        return Tenant;
    }

    private Guid? ActorId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private string ActorEmail() => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "admin";
}
