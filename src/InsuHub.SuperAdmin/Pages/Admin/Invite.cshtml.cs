using System.ComponentModel.DataAnnotations;
using InsuHub.Application.Identity;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// (FR-RBAC-006): single-use
/// </summary>
[AllowAnonymous]
public sealed class InviteModel(
    ITenantUserService tenantUsers,
    IStaffInvitationStore invitations,
    IStaffDirectory staff,
    ITenantDirectory tenants) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? Token { get; set; }

    [BindProperty]
    public AcceptInput Input { get; set; } = new();

    public bool InvalidToken { get; private set; }

    public bool Accepted { get; private set; }

    public string? Email { get; private set; }

    public string? DisplayName { get; private set; }

    public string? TenantName { get; private set; }

    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        SetPageState();
        await LoadTicketAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        SetPageState();

        if (!ModelState.IsValid)
        {
            await LoadTicketAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        if (!string.Equals(Input.Password, Input.ConfirmPassword, StringComparison.Ordinal))
        {
            ErrorMessage = "تکرار رمز عبور با رمز واردشده یکسان نیست.";
            await LoadTicketAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        var result = await tenantUsers
            .AcceptInviteAsync(Token ?? string.Empty, Input.Password, cancellationToken)
            .ConfigureAwait(false);

        if (!result.Succeeded)
        {
            ErrorMessage = result.ErrorMessage;
            await LoadTicketAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        Accepted = true;
        Email = result.User?.Email;
        DisplayName = result.User?.DisplayName;
        await LoadTenantNameAsync(result.User?.TenantCode, cancellationToken).ConfigureAwait(false);
        return Page();
    }

    private async Task LoadTicketAsync(CancellationToken cancellationToken)
    {
        InvalidToken = false;
        if (string.IsNullOrWhiteSpace(Token))
        {
            InvalidToken = true;
            return;
        }

        var ticket = await invitations.PeekAsync(Token, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            InvalidToken = true;
            return;
        }

        var user = await staff.FindByIdAsync(ticket.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null
            || user.Status != StaffUserStatus.Invited
            || !string.Equals(user.TenantCode ?? string.Empty, ticket.TenantCode, StringComparison.Ordinal))
        {
            InvalidToken = true;
            return;
        }

        Email = user.Email;
        DisplayName = user.DisplayName;
        await LoadTenantNameAsync(user.TenantCode, cancellationToken).ConfigureAwait(false);
    }

    private async Task LoadTenantNameAsync(string? tenantCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantCode))
        {
            return;
        }

        var tenant = await tenants.FindByCodeAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        TenantName = tenant?.Branding.DisplayName ?? tenantCode;
    }

    private void SetPageState()
    {
        ViewData["Title"] = "پذیرش دعوت | مدیریت InsuHub";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    public sealed class AcceptInput
    {
        [Required(ErrorMessage = "رمز عبور را وارد کنید.")]
        [StringLength(128, MinimumLength = 10, ErrorMessage = "رمز عبور باید حداقل ۱۰ نویسه باشد.")]
        [Display(Name = "رمز عبور")]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "تکرار رمز عبور را وارد کنید.")]
        [Display(Name = "تکرار رمز عبور")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
