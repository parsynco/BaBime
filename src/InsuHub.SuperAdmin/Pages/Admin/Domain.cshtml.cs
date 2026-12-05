using InsuHub.Application.Common;
using InsuHub.Application.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>Custom domain registration and ownership verification (FR-TNT-004).</summary>
[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class DomainModel(ITenantDomainService domains, ITenantContext tenantContext) : PageModel
{
    public TenantDomainStatus? Status { get; private set; }

    public string? StatusMessage { get; private set; }

    public string? ErrorMessage { get; private set; }

    [BindProperty]
    public string Host { get; set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostStartAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        var normalized = TenantDomainRules.NormalizeHost(Host);
        if (normalized is null)
        {
            ErrorMessage = "دامنه معتبر نیست؛ دامنه را بدون https:// و بدون www وارد کنید.";
        }
        else
        {
            try
            {
                await domains.StartAsync(tenantCode, normalized, cancellationToken).ConfigureAwait(false);
                StatusMessage = "دامنه ثبت شد. توکن تأیید را در مسیر مشخص‌شده قرار دهید و سپس تأیید کنید.";
            }
            catch (NotSupportedException ex)
            {
                ErrorMessage = ex.Message;
            }
            catch (InvalidOperationException)
            {
                ErrorMessage = "این دامنه قبلاً برای کارگزاری دیگری ثبت شده است.";
            }
        }

        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostVerifyAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        var result = await domains.VerifyAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
        {
            StatusMessage = "دامنه با موفقیت تأیید شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage;
        }

        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveAsync(CancellationToken cancellationToken)
    {
        if (tenantContext.TenantCode is not { } tenantCode)
        {
            return NotFound();
        }

        await domains.RemoveAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        StatusMessage = "دامنه اختصاصی حذف شد.";
        await LoadAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    private async Task LoadAsync(string tenantCode, CancellationToken cancellationToken)
    {
        Status = await domains.GetAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        ViewData["Title"] = "دامنه اختصاصی | InsuHub";
        ViewData["Heading"] = "دامنه اختصاصی";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
