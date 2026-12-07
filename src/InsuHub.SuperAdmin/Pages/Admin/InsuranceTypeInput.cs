using System.ComponentModel.DataAnnotations;

namespace InsuHub.SuperAdmin.Pages.Admin;

public sealed class InsuranceTypeInput
{
    [Required(ErrorMessage = "کد نوع بیمه الزامی است.")]
    [StringLength(40, MinimumLength = 2, ErrorMessage = "کد باید ۲ تا ۴۰ نویسه باشد.")]
    [RegularExpression("^[A-Za-z0-9_-]+$", ErrorMessage = "کد فقط حروف، رقم، خط تیره و زیرخط.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام نوع بیمه الزامی است.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "نام باید ۲ تا ۲۰۰ نویسه باشد.")]
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
