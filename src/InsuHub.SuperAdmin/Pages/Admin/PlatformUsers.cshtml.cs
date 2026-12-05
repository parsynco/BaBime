using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// FR-ADM-007: platform support/admin accounts, separate from tenant users. Only a platform admin
/// can invite or change these accounts; self-suspension and removing the last admin are blocked.
/// </summary>
[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class PlatformUsersModel(IPlatformUserService platformUsers) : PageModel
{
    public IReadOnlyList<StaffUser> Users { get; private set; } = [];

    public IReadOnlyList<SelectListItem> RoleOptions { get; } =
    [
        new(StaffRoles.DisplayName(StaffRoles.PlatformSupport), StaffRoles.PlatformSupport),
        new(StaffRoles.DisplayName(StaffRoles.PlatformAdmin), StaffRoles.PlatformAdmin),
    ];

    public Guid CurrentUserId { get; private set; }

    public string? InviteLink { get; private set; }

    public string? StatusMessage { get; private set; }

    public string? ErrorMessage { get; private set; }

    [BindProperty]
    public InviteInput Input { get; set; } = new();

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        SetPageState();
        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostInviteAsync(CancellationToken cancellationToken)
    {
        SetPageState();
        if (!ModelState.IsValid)
        {
            await LoadAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        var result = await platformUsers
            .InviteAsync(
                new PlatformUserInviteCommand(Input.Email, Input.DisplayName, Input.Role, Actor()),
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
            $"دعوت حساب پلتفرم برای «{Input.DisplayName.Trim()}» ساخته شد؛ لینک تا ۷۲ ساعت معتبر و یک‌بارمصرف است.";
        Input = new InviteInput();
        await LoadAsync(cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public Task<IActionResult> OnPostSuspendAsync(Guid id, CancellationToken cancellationToken) =>
        ActAsync(
            token => platformUsers.SuspendAsync(new PlatformUserActionCommand(id, Actor()), token),
            "دسترسی حساب پلتفرم تعلیق شد.",
            cancellationToken);

    public Task<IActionResult> OnPostActivateAsync(Guid id, CancellationToken cancellationToken) =>
        ActAsync(
            token => platformUsers.ActivateAsync(new PlatformUserActionCommand(id, Actor()), token),
            "دسترسی حساب پلتفرم فعال شد.",
            cancellationToken);

    public Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken cancellationToken) =>
        ActAsync(
            token => platformUsers.DeleteAsync(new PlatformUserActionCommand(id, Actor()), token),
            "حساب پلتفرم حذف شد.",
            cancellationToken);

    private async Task<IActionResult> ActAsync(
        Func<CancellationToken, Task<StaffManagementResult>> action,
        string successMessage,
        CancellationToken cancellationToken)
    {
        SetPageState();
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

    private async Task LoadAsync(CancellationToken cancellationToken) =>
        Users = await platformUsers.ListAsync(cancellationToken).ConfigureAwait(false);

    private void SetPageState()
    {
        ViewData["Title"] = "حساب‌های پلتفرم | مدیریت InsuHub";
        ViewData["Heading"] = "حساب‌های پلتفرم";
        CurrentUserId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed)
            ? parsed
            : Guid.Empty;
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

    public sealed class InviteInput
    {
        [Required(ErrorMessage = "ایمیل کاربر را وارد کنید.")]
        [EmailAddress(ErrorMessage = "ایمیل معتبر نیست.")]
        [Display(Name = "ایمیل")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "نام نمایشی را وارد کنید.")]
        [StringLength(200, MinimumLength = 2, ErrorMessage = "نام نمایشی باید بین ۲ تا ۲۰۰ نویسه باشد.")]
        [Display(Name = "نام نمایشی")]
        public string DisplayName { get; set; } = string.Empty;

        [Required(ErrorMessage = "نقش را انتخاب کنید.")]
        [Display(Name = "نقش")]
        public string Role { get; set; } = StaffRoles.PlatformSupport;
    }
}
