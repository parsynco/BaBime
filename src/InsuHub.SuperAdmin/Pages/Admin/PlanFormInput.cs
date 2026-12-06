using System.ComponentModel.DataAnnotations;

namespace InsuHub.SuperAdmin.Pages.Admin;

public sealed class PlanFormInput
{
    [Required(ErrorMessage = "کد پلن الزامی است.")]
    [StringLength(40, MinimumLength = 2, ErrorMessage = "کد پلن باید ۲ تا ۴۰ نویسه باشد.")]
    [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "کد پلن فقط حروف انگلیسی، رقم و خط تیره.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام پلن الزامی است.")]
    [StringLength(120, MinimumLength = 2, ErrorMessage = "نام پلن باید ۲ تا ۱۲۰ نویسه باشد.")]
    public string Name { get; set; } = string.Empty;

    [Range(0, long.MaxValue, ErrorMessage = "قیمت ماهانه نمی‌تواند منفی باشد.")]
    public long MonthlyPrice { get; set; }

    [Range(0, long.MaxValue, ErrorMessage = "قیمت سالانه نمی‌تواند منفی باشد.")]
    public long AnnualPrice { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "سقف کاربر باید بزرگ‌تر از صفر باشد یا خالی (نامحدود).")]
    public int? MaxUsers { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "سقف پرونده باید بزرگ‌تر از صفر باشد یا خالی (نامحدود).")]
    public int? MaxCasesPerMonth { get; set; }

    public int? OcrQuota { get; set; }

    public int? SmsQuota { get; set; }

    [StringLength(400, ErrorMessage = "فهرست ماژول‌ها بیش از حد طولانی است.")]
    public string? Modules { get; set; }

    [Range(0, 100, ErrorMessage = "تخفیف فصلی باید بین ۰ تا ۱۰۰ درصد باشد.")]
    public int QuarterlyDiscountPercent { get; set; } = 5;

    [Range(0, 100, ErrorMessage = "تخفیف سالانه باید بین ۰ تا ۱۰۰ درصد باشد.")]
    public int YearlyDiscountPercent { get; set; } = 15;

    public InsuHub.Application.Billing.PlanInput ToPlanInput() => new(
        Name,
        MonthlyPrice,
        AnnualPrice,
        MaxUsers,
        MaxCasesPerMonth,
        OcrQuota,
        SmsQuota,
        Modules,
        QuarterlyDiscountPercent,
        YearlyDiscountPercent);
}