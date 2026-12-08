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

    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionInvoice> PagedItems { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionInvoice>.Empty();

    public IReadOnlyList<SubscriptionInvoice> Items { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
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
        PagedItems = InsuHub.SuperAdmin.Infrastructure.PagedResult<SubscriptionInvoice>.From(Items, CurrentPage, PageSize);

        ViewData["Title"] = $"صورتحساب‌های {Tenant.Branding.DisplayName} | InsuHub";
        ViewData["Heading"] = "صورتحساب‌های اشتراک";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }
}
