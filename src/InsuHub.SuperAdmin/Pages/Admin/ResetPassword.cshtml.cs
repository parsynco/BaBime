using System.ComponentModel.DataAnnotations;
using InsuHub.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[AllowAnonymous]
public sealed class ResetPasswordModel(IStaffPasswordResetService resets) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? Token { get; set; }

    [BindProperty]
    [Required(ErrorMessage = "رمز عبور جدید را وارد کنید.")]
    [StringLength(200, MinimumLength = 10, ErrorMessage = "رمز عبور باید حداقل ۱۰ نویسه باشد.")]
    public string NewPassword { get; set; } = string.Empty;

    [BindProperty]
    [Compare(nameof(NewPassword), ErrorMessage = "تکرار رمز عبور یکسان نیست.")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public bool Completed { get; private set; }

    public IActionResult OnGet()
    {
        ViewData["Title"] = "تعیین رمز عبور جدید | InsuHub";
        return string.IsNullOrWhiteSpace(Token) ? RedirectToPage("/Admin/ForgotPassword") : Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "تعیین رمز عبور جدید | InsuHub";
        if (string.IsNullOrWhiteSpace(Token))
        {
            return RedirectToPage("/Admin/ForgotPassword");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var result = await resets.ConfirmAsync(Token, NewPassword, cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "بازیابی رمز عبور ممکن نشد.");
            return Page();
        }

        Completed = true;
        return Page();
    }
}
