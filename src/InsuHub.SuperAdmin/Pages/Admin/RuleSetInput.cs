using System.ComponentModel.DataAnnotations;

namespace InsuHub.SuperAdmin.Pages.Admin;

public sealed class RuleSetInput
{
    [Required(ErrorMessage = "کد RuleSet الزامی است.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "کد باید ۲ تا ۶۰ نویسه باشد.")]
    [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "کد فقط حروف انگلیسی، رقم و خط تیره.")]
    public string Code { get; set; } = string.Empty;

    [Range(1, long.MaxValue, ErrorMessage = "واحد گرد کردن باید بزرگ‌تر از صفر باشد.")]
    public long RoundingUnit { get; set; }

    [Range(0, 100, ErrorMessage = "سقف تخفیف باید بین ۰ تا ۱۰۰ باشد.")]
    public decimal MaxDiscountPercent { get; set; }

    [Range(0, long.MaxValue, ErrorMessage = "مبلغ عوارض نمی‌تواند منفی باشد.")]
    public long DefaultLeviesAmount { get; set; }
}
