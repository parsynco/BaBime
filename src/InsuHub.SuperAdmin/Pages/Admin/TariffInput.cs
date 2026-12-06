using System.ComponentModel.DataAnnotations;

namespace InsuHub.SuperAdmin.Pages.Admin;

public sealed class TariffInput
{
    [Required(ErrorMessage = "شرکت را انتخاب کنید.")]
    public string CompanyCode { get; set; } = string.Empty;

    [Range(1300, 1500, ErrorMessage = "سال تعرفه معتبر نیست.")]
    public int Year { get; set; }

    [Range(1, long.MaxValue, ErrorMessage = "مبلغ پایه باید بزرگ‌تر از صفر باشد.")]
    public long PremiumBase { get; set; }

    [Range(0, 100, ErrorMessage = "سقف تخفیف باید بین ۰ تا ۱۰۰ باشد.")]
    public decimal MaxDiscountPercent { get; set; }

    [Range(0, 100, ErrorMessage = "درصد کمیسیون باید بین ۰ تا ۱۰۰ باشد.")]
    public decimal CommissionPercent { get; set; }

    [Required(ErrorMessage = "تاریخ اعتبار الزامی است.")]
    public string EffectiveFrom { get; set; } = string.Empty;
}