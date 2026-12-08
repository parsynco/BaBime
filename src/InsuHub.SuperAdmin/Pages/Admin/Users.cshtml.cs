using System.ComponentModel.DataAnnotations;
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

/// <summary>
/// Tenant user management (FR-TNT-001/002): single-use
/// /. Platform admin
/// tenant.
/// </summary>
[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class UsersModel(
    ITenantUserService tenantUsers,
    IStaffDirectory staff,
    ITenantDirectory tenants,
    ITenantContext tenantContext) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    [BindProperty(SupportsGet = true, Name = "tenant")]
    public string? SelectedTenant { get; set; }

    public IReadOnlyList<Tenant> TenantOptions { get; private set; } = [];

    private readonly ITenantDirectory _tenants = tenants;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<StaffUser> PagedUsers { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<StaffUser>.Empty();

    public IReadOnlyList<StaffUser> Users { get; private set; } = [];

    public IReadOnlyList<SelectListItem> RoleOptions { get; } = TenantStaffRoles.Assignable
        .Select(role => new SelectListItem(StaffRoles.DisplayName(role), role))
        .ToArray();

    public bool CanManage { get; private set; }

    public string? TenantCode { get; private set; }

    public Guid CurrentUserId { get; private set; }

    public string? InviteLink { get; private set; }

    public string? StatusMessage { get; private set; }

    public string? ErrorMessage { get; private set; }

    [BindProperty]
    public InviteInput Input { get; set; } = new();

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        await ResolveTenantAsync(cancellationToken).ConfigureAwait(false);
        if (User.IsInRole(StaffRoles.PlatformAdmin))
        {
            TenantOptions = await _tenants.ListAsync(cancellationToken).ConfigureAwait(false);
        }
        SetPageState();
        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostInviteAsync(CancellationToken cancellationToken)
    {
        SetPageState();
        if (!CanManage)
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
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
            await LoadAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        InviteLink = Url.Page(
            "/Admin/Invite",
            pageHandler: null,
            values: new { token = result.InviteToken },
            protocol: Request.Scheme);
        StatusMessage =
            $"دعوت برای «{Input.DisplayName.Trim()}» ساخته شد؛ لینک زیر تا ۷۲ ساعت معتبر و یک‌بارمصرف است.";
        Input = new InviteInput();
        await LoadAsync(cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public Task<IActionResult> OnPostChangeRoleAsync(
        Guid id,
        string role,
        CancellationToken cancellationToken) =>
        GuardedActionAsync(
            token => tenantUsers.ChangeRoleAsync(
                new StaffRoleChangeCommand(TenantCode!, id, role, Actor()),
                token),
            "نقش کاربر به‌روزرسانی شد.",
            cancellationToken);

    public Task<IActionResult> OnPostSuspendAsync(Guid id, CancellationToken cancellationToken) =>
        GuardedActionAsync(
            token => tenantUsers.SuspendAsync(new StaffUserActionCommand(TenantCode!, id, Actor()), token),
            "دسترسی کاربر تعلیق شد.",
            cancellationToken);

    public Task<IActionResult> OnPostActivateAsync(Guid id, CancellationToken cancellationToken) =>
        GuardedActionAsync(
            token => tenantUsers.ActivateAsync(new StaffUserActionCommand(TenantCode!, id, Actor()), token),
            "دسترسی کاربر فعال شد.",
            cancellationToken);

    public Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken cancellationToken) =>
        GuardedActionAsync(
            token => tenantUsers.DeleteAsync(new StaffUserActionCommand(TenantCode!, id, Actor()), token),
            "کاربر حذف شد.",
            cancellationToken);

    private async Task<IActionResult> GuardedActionAsync(
        Func<CancellationToken, Task<StaffManagementResult>> action,
        string successMessage,
        CancellationToken cancellationToken)
    {
        SetPageState();
        if (!CanManage)
        {
            return Forbid();
        }

        var result = await action(cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
        {
            StatusMessage = successMessage;
        }
        else
        {
            ErrorMessage = result.ErrorMessage;
        }

        await LoadAsync(cancellationToken).ConfigureAwait(false);
        return Page();
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(TenantCode))
        {
            Users = await staff.ListAsync(cancellationToken).ConfigureAwait(false);
            PagedUsers = InsuHub.SuperAdmin.Infrastructure.PagedResult<StaffUser>.From(Users, CurrentPage, PageSize);
            return;
        }

        Users = await tenantUsers.ListAsync(TenantCode, cancellationToken).ConfigureAwait(false);
        PagedUsers = InsuHub.SuperAdmin.Infrastructure.PagedResult<StaffUser>.From(Users, CurrentPage, PageSize);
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
            ErrorMessage = "کارگزاری انتخاب‌شده یافت نشد.";
            SelectedTenant = null;
        }
    }

    private void SetPageState()
    {
        ViewData["Title"] = "کاربران کارگزاری | مدیریت InsuHub";
        ViewData["Heading"] = "کاربران";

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
        CurrentUserId = tenantContext.UserId ?? Guid.Empty;

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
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
