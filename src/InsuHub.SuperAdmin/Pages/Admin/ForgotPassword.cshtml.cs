using System.ComponentModel.DataAnnotations;
using InsuHub.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[AllowAnonymous]
public sealed class ForgotPasswordModel(IStaffPasswordResetService resets) : PageModel
{
    [BindProperty]
    [Required(ErrorMessage = "ایمیل را وارد کنید.")]
    [EmailAddress(ErrorMessage = "ایمیل معتبر نیست.")]
    [StringLength(254)]
    public string Email { get; set; } = string.Empty;

    public bool Submitted { get; private set; }

    public void OnGet() => ViewData["Title"] = "بازیابی رمز عبور | InsuHub";

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "بازیابی رمز عبور | InsuHub";
        if (!ModelState.IsValid)
        {
            return Page();
        }

        await resets.RequestAsync(Email, cancellationToken).ConfigureAwait(false);
        Submitted = true;
        return Page();
    }
}
