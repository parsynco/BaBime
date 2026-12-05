using System.ComponentModel.DataAnnotations;
using InsuHub.Domain.Tenancy;

namespace InsuHub.SuperAdmin.Pages.Admin;

public sealed class TenantFormInput
{
    [Required(ErrorMessage = "کد کارگزاری را وارد کنید.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "کد باید بین ۲ تا ۵۰ نویسه باشد.")]
    [RegularExpression(
        "^[A-Za-z0-9](?:[A-Za-z0-9-]{0,48}[A-Za-z0-9])?$",
        ErrorMessage = "کد فقط می‌تواند حروف لاتین، عدد و خط تیره باشد و با حرف/عدد شروع و تمام شود.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام نمایشی را وارد کنید.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "نام نمایشی باید بین ۲ تا ۲۰۰ نویسه باشد.")]
    public string DisplayName { get; set; } = string.Empty;

    [Required(ErrorMessage = "رنگ اصلی را وارد کنید.")]
    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "رنگ اصلی باید به شکل #RRGGBB باشد.")]
    public string PrimaryColor { get; set; } = "#0F6F5C";

    [Required(ErrorMessage = "رنگ ثانویه را وارد کنید.")]
    [RegularExpression("^#[0-9A-Fa-f]{6}$", ErrorMessage = "رنگ ثانویه باید به شکل #RRGGBB باشد.")]
    public string SecondaryColor { get; set; } = "#F2B544";

    [StringLength(500, ErrorMessage = "آدرس لوگو بیش از حد طولانی است.")]
    public string? LogoUrl { get; set; }

    [StringLength(32, ErrorMessage = "شماره پشتیبانی بیش از حد طولانی است.")]
    public string? SupportPhone { get; set; }

    public TenantStatus Status { get; set; } = TenantStatus.Active;

    public Tenant ToTenant(string? customDomain = null)
    {
        return new Tenant
        {
            Code = Tenant.NormalizeCode(Code),
            Branding = ToBranding(),
            Status = Status,
            CustomDomain = customDomain,
        };
    }

    public TenantBranding ToBranding() => new()
    {
        DisplayName = DisplayName.Trim(),
        PrimaryColor = PrimaryColor.ToUpperInvariant(),
        SecondaryColor = SecondaryColor.ToUpperInvariant(),
        LogoUrl = string.IsNullOrWhiteSpace(LogoUrl) ? null : LogoUrl.Trim(),
        SupportPhone = string.IsNullOrWhiteSpace(SupportPhone) ? null : SupportPhone.Trim(),
    };

    public static TenantFormInput FromTenant(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        return new TenantFormInput
        {
            Code = tenant.Code,
            DisplayName = tenant.Branding.DisplayName,
            PrimaryColor = tenant.Branding.PrimaryColor,
            SecondaryColor = tenant.Branding.SecondaryColor,
            LogoUrl = tenant.Branding.LogoUrl,
            SupportPhone = tenant.Branding.SupportPhone,
            Status = tenant.Status,
        };
    }
}
