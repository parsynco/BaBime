using InsuHub.Application.Auditing;
using InsuHub.Application.Common;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class CreateModel(
    ITenantDirectory tenants,
    IAuditLog audit,
    ITenantContext tenantContext) : TenantFormPageModel(tenants, audit, tenantContext)
{
    [BindProperty]
    public TenantFormInput Input { get; set; } = new();

    public void OnGet()
    {
        SetPageState();
        Input.Status = TenantStatus.Active;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        SetPageState();

        if (!IsPlatformAdmin)
        {
            return Forbid();
        }

        if (!await ValidateAsync(Input, isCreate: true, cancellationToken).ConfigureAwait(false))
        {
            return Page();
        }

        var tenant = Input.ToTenant();
        try
        {
            await Tenants.CreateAsync(tenant, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            ModelState.AddModelError("Input.Code", "کارگزاری با این کد قبلاً ثبت شده است.");
            return Page();
        }

        await RecordAuditAsync(
            "tenant.created",
            $"کارگزاری «{tenant.Branding.DisplayName}» ایجاد شد.",
            tenant.Code,
            cancellationToken).ConfigureAwait(false);

        return RedirectToPage("/Admin/Tenants");
    }

    private void SetPageState()
    {
        ViewData["Title"] = "کارگزاری جدید | مدیریت InsuHub";
        ViewData["Heading"] = "کارگزاری جدید";
        ViewData["IsCreate"] = true;
        ViewData["CanManageStatus"] = true;
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
