using InsuHub.Web.Hosting;
using System.Globalization;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Platform;
using InsuHub.Domain.Inquiries;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

[IgnoreAntiforgeryToken]
public sealed class DetailsModel(
    IInquiryService inquiries,
    IOptions<PlatformOptions> platform) : PageModel
{
    public string TenantCode { get; private set; } = string.Empty;
    public string Plate { get; set; } = string.Empty;
    public string NationalId { get; set; } = string.Empty;
    public string VehicleType { get; set; } = "car";

    [BindProperty(SupportsGet = true)] public string? BirthDate { get; set; }
    [BindProperty] public string? Mobile { get; set; }
    [BindProperty] public string? PostalCode { get; set; }

    public string? Error { get; set; }

    public void OnGet(string? plate, string? nationalId, string? tenantCode, string? vehicleType)
    {
        ViewData["Title"] = "اطلاعات تکمیلی | InsuHub";
        Plate = plate ?? "";
        NationalId = nationalId ?? "";
        TenantCode = tenantCode ?? platform.Value.DefaultTenantCode;
        VehicleType = vehicleType ?? "car";
    }

    public async Task<IActionResult> OnPostAsync(
        string? plate, string? nationalId, string? tenantCode, string? vehicleType, CancellationToken ct)
    {
        Plate = plate ?? "";
        NationalId = nationalId ?? "";
        TenantCode = tenantCode ?? platform.Value.DefaultTenantCode;
        VehicleType = vehicleType ?? "car";

        var birth = BirthDate ?? "";
        var mobileVal = (Mobile ?? "").Trim();
        var postal = (PostalCode ?? "").Trim();

        if (string.IsNullOrWhiteSpace(birth))
        {
            Error = "تاریخ تولد را وارد کنید.";
            return Page();
        }
        if (mobileVal.Length < 10)
        {
            Error = "شماره موبایل را به صورت کامل وارد کنید.";
            return Page();
        }
        if (postal.Length != 10)
        {
            Error = "کد پستی باید ۱۰ رقم باشد.";
            return Page();
        }

        var input = InquiryInput.Create(Plate, NationalId, birth, mobileVal, postal);
        var result = await inquiries.StartAsync(
            new StartInquiryCommand(TenantCode, Guid.Empty, input), ct);

        if (!result.Accepted || result.Inquiry is null)
        {
            Error = result.ErrorCode == "INQUIRY_RATE_LIMITED"
                ? "تعداد استعلام برای این کد ملی بیش از حد مجاز است؛ یک ساعت دیگر تلاش کنید."
                : "اطلاعات فرم استعلام معتبر نیست.";
            return Page();
        }

        return RedirectToPage("Progress", new
        {
            inquiryId = result.Inquiry.Id,
            tenantCode = TenantCode,
        });
    }
}
