using InsuHub.Application.Auditing;
using InsuHub.Application.Common;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class EditModel(
    ITenantDirectory tenants,
    IAuditLog audit,
    ITenantContext tenantContext) : TenantFormPageModel(tenants, audit, tenantContext)
{
    [BindProperty]
    public TenantFormInput Input { get; set; } = new();

    public string Code { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(string code, CancellationToken cancellationToken)
    {
        Code = Tenant.NormalizeCode(code);
        SetPageState();

        if (!CanEdit(Code))
        {
            return Forbid();
        }

        var tenant = await Tenants.FindByCodeAsync(Code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return NotFound();
        }

        Input = TenantFormInput.FromTenant(tenant);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string code, CancellationToken cancellationToken)
    {
        Code = Tenant.NormalizeCode(code);
        SetPageState();

        if (!CanEdit(Code))
        {
            return Forbid();
        }

        var tenant = await Tenants.FindByCodeAsync(Code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return NotFound();
        }

        if (!await ValidateAsync(Input, isCreate: false, cancellationToken).ConfigureAwait(false))
        {
            return Page();
        }

        tenant.Branding = Input.ToBranding();
        if (IsPlatformAdmin)
        {
            tenant.Status = Input.Status;
        }

        if (!await Tenants.UpdateAsync(tenant, cancellationToken).ConfigureAwait(false))
        {
            return NotFound();
        }

        await RecordAuditAsync(
            "tenant.updated",
            $"برندینگ کارگزاری «{tenant.Branding.DisplayName}» به‌روزرسانی شد.",
            tenant.Code,
            cancellationToken).ConfigureAwait(false);

        return RedirectToPage(IsPlatformAdmin ? "/Admin/Tenants" : "/Admin/Index");
    }

    private bool CanEdit(string code) =>
        IsPlatformAdmin
        || string.Equals(code, TenantContext.TenantCode, StringComparison.Ordinal);

    private void SetPageState()
    {
        ViewData["Title"] = "ویرایش کارگزاری | مدیریت InsuHub";
        ViewData["Heading"] = "ویرایش کارگزاری";
        ViewData["IsCreate"] = false;
        ViewData["CanManageStatus"] = IsPlatformAdmin;
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }
}
