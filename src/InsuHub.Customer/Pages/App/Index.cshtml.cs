using InsuHub.Web.Hosting;
using InsuHub.Application.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

[IgnoreAntiforgeryToken]
public sealed class IndexModel(
    IOptions<PlatformOptions> platform) : PageModel
{
    public PlatformOptions PlatformOptions => platform.Value;

    public string TenantCode { get; private set; } = string.Empty;

    [BindProperty(SupportsGet = true)]
    public string? VehicleType { get; set; } = "car";

    [BindProperty] public string? Plate2 { get; set; }
    [BindProperty] public string? PlateChar { get; set; }
    [BindProperty] public string? Plate3 { get; set; }
    [BindProperty] public string? PlateIran { get; set; }
    [BindProperty] public string? MotoCode { get; set; }
    [BindProperty] public string? MotoSerial { get; set; }
    [BindProperty] public string? NationalId { get; set; }

    public string? Error { get; set; }

    public void OnGet()
    {
        ViewData["Title"] = "استعلام بیمه خودرو | InsuHub";
        TenantCode = ResolveTenantCode() ?? platform.Value.DefaultTenantCode;
    }

    public IActionResult OnPost()
    {
        TenantCode = ResolveTenantCode() ?? platform.Value.DefaultTenantCode;

        var isMoto = string.Equals(VehicleType, "moto", StringComparison.OrdinalIgnoreCase);
        string plate;
        if (isMoto)
        {
            var mc = (MotoCode ?? "").Trim();
            var ms = (MotoSerial ?? "").Trim();
            if (mc.Length < 3 || ms.Length < 5)
            {
                Error = "پلاک موتورسیکلت را به صورت کامل وارد کنید.";
                return Page();
            }
            plate = $"{mc}{ms}";
        }
        else
        {
            if ((Plate2 ?? "").Trim().Length < 2 || string.IsNullOrWhiteSpace(PlateChar)
                || (Plate3 ?? "").Trim().Length < 3 || (PlateIran ?? "").Trim().Length < 2)
            {
                Error = "پلاک خودرو را به صورت کامل وارد کنید.";
                return Page();
            }
            plate = $"{Plate2}{PlateChar}{Plate3}{PlateIran}";
        }

        if ((NationalId ?? "").Trim().Length != 10)
        {
            Error = "کد ملی باید ۱۰ رقم باشد.";
            return Page();
        }

        return RedirectToPage("Details", new
        {
            plate,
            nationalId = NationalId!.Trim(),
            tenantCode = TenantCode,
            vehicleType = isMoto ? "moto" : "car",
        });
    }

    private string? ResolveTenantCode()
    {
        return TenantHost.GetTenantCode(Request.Host.Host, platform.Value.BaseDomain);
    }
}
