using System.ComponentModel.DataAnnotations;

namespace InsuHub.SuperAdmin.Pages.Admin;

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
    public string Role { get; set; } = "issuance_expert";
}