using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// FR-TNT-005: read-only subscription invoice list for the signed-in tenant.
/// </summary>
[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class InvoicesModel(
    IInvoiceService invoices,
    ITenantDirectory tenants,
    ITenantContext tenantContext) : PageModel
{
    public Tenant? Tenant { get; private set; }

    public IReadOnlyList<SubscriptionInvoice> Items { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var code = tenantContext.TenantCode;
        if (string.IsNullOrWhiteSpace(code))
        {
            return NotFound();
        }

        Tenant = (await tenants.ListAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(tenant => tenant.Code == code);
        if (Tenant is null)
        {
            return NotFound();
        }

        Items = await invoices
            .ListAsync(code, cancellationToken)
            .ConfigureAwait(false);

        ViewData["Title"] = $"صورتحساب‌های {Tenant.Branding.DisplayName} | InsuHub";
        ViewData["Heading"] = "صورتحساب‌های اشتراک";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }
}
