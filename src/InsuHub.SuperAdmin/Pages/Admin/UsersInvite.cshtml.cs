using System.Security.Claims;
using InsuHub.Application.Common;
using InsuHub.Application.Identity;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class UsersInviteModel(
    ITenantUserService tenantUsers,
    ITenantDirectory tenants,
    ITenantContext tenantContext) : PageModel
{
    public IReadOnlyList<SelectListItem> RoleOptions { get; } = TenantStaffRoles.Assignable
        .Select(role => new SelectListItem(StaffRoles.DisplayName(role), role))
        .ToArray();

    [BindProperty(SupportsGet = true, Name = "tenant")]
    public string? SelectedTenant { get; set; }

    public string? TenantCode { get; private set; }

    public bool CanManage { get; private set; }

    [BindProperty]
    public InviteInput Input { get; set; } = new();

    private readonly ITenantDirectory _tenants = tenants;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public string? InviteLink { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        await ResolveTenantAsync(cancellationToken).ConfigureAwait(false);
        SetPageState();
        if (!CanManage) return Forbid();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await ResolveTenantAsync(cancellationToken).ConfigureAwait(false);
        SetPageState();
        if (!CanManage) return Forbid();

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var result = await tenantUsers
            .InviteAsync(
                new StaffInviteCommand(TenantCode!, Input.Email, Input.DisplayName, Input.Role, Actor()),
                cancellationToken)
            .ConfigureAwait(false);

        if (!result.Succeeded)
        {
            ErrorMessage = result.ErrorMessage;
            return Page();
        }

        InviteLink = Url.Page(
            "/Admin/Invite",
            pageHandler: null,
            values: new { token = result.InviteToken },
            protocol: Request.Scheme);
        StatusMessage = $"دعوت برای «{Input.DisplayName.Trim()}» ساخته شد؛ لینک زیر تا ۷۲ ساعت معتبر و یک‌بارمصرف است.";
        Input = new InviteInput();
        return Page();
    }

    private async Task ResolveTenantAsync(CancellationToken cancellationToken)
    {
        if (!User.IsInRole(StaffRoles.PlatformAdmin))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedTenant))
        {
            return;
        }

        var code = Tenant.NormalizeCode(SelectedTenant);
        if (await _tenants.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false) is null)
        {
            SelectedTenant = null;
        }
    }

    private void SetPageState()
    {
        ViewData["Title"] = "دعوت کاربر | مدیریت InsuHub";
        ViewData["Heading"] = "دعوت کاربر جدید";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        if (User.IsInRole(StaffRoles.PlatformAdmin))
        {
            TenantCode = string.IsNullOrWhiteSpace(SelectedTenant)
                ? null
                : Tenant.NormalizeCode(SelectedTenant);
            CanManage = !string.IsNullOrWhiteSpace(TenantCode);
        }
        else
        {
            TenantCode = tenantContext.TenantCode;
            CanManage = !string.IsNullOrWhiteSpace(TenantCode)
                && User.IsInRole(StaffRoles.TenantAdmin);
        }
    }

    private StaffActor Actor()
    {
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;
        var name = User.FindFirstValue(StaffClaims.DisplayName) ?? email ?? "کاربر";
        var id = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed)
            ? parsed
            : Guid.Empty;

        return new StaffActor(id, name, email);
    }
}