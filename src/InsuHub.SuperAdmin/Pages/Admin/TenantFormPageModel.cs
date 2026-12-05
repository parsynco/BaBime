using InsuHub.Application.Auditing;
using InsuHub.Application.Common;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

public abstract class TenantFormPageModel(
    ITenantDirectory tenants,
    IAuditLog audit,
    ITenantContext tenantContext) : PageModel
{
    private static readonly HashSet<string> ReservedCodes = new(StringComparer.Ordinal)
    {
        "admin",
        "api",
        "app",
        "assets",
        "health",
        "issuer",
        "mail",
        "panel",
        "start",
        "static",
        "support",
        "www",
    };

    private readonly ITenantContext _tenantContext = tenantContext;

    protected ITenantDirectory Tenants { get; } = tenants;

    protected ITenantContext TenantContext => _tenantContext;

    protected bool IsPlatformAdmin => User.IsInRole(StaffRoles.PlatformAdmin);

    protected async Task<bool> ValidateAsync(
        TenantFormInput input,
        bool isCreate,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        input.Code = Tenant.NormalizeCode(input.Code);

        if (isCreate)
        {
            if (ReservedCodes.Contains(input.Code))
            {
                ModelState.AddModelError(
                    "Input.Code",
                    "این کد برای مسیرهای داخلی رزرو شده است؛ کد دیگری انتخاب کنید.");
            }
            else if (await Tenants.FindByCodeAsync(input.Code, cancellationToken).ConfigureAwait(false) is not null)
            {
                ModelState.AddModelError("Input.Code", "کارگزاری با این کد قبلاً ثبت شده است.");
            }
        }

        if (string.IsNullOrWhiteSpace(input.DisplayName))
        {
            ModelState.AddModelError("Input.DisplayName", "نام نمایشی نمی‌تواند خالی باشد.");
        }

        if (BrandingColor.TryNormalizeHex(input.PrimaryColor, out var primary))
        {
            input.PrimaryColor = primary;
            if (BrandingColor.ContrastRatio(primary, "#FFFFFF") < BrandingColor.MinimumPrimaryContrast)
            {
                ModelState.AddModelError(
                    "Input.PrimaryColor",
                    "رنگ اصلی باید حداقل کنتراست ۴.۵ با متن سفید داشته باشد.");
            }
        }
        else
        {
            ModelState.AddModelError("Input.PrimaryColor", "رنگ اصلی معتبر نیست.");
        }

        if (BrandingColor.TryNormalizeHex(input.SecondaryColor, out var secondary))
        {
            input.SecondaryColor = secondary;
        }
        else
        {
            ModelState.AddModelError("Input.SecondaryColor", "رنگ ثانویه معتبر نیست.");
        }

        if (!string.IsNullOrWhiteSpace(input.LogoUrl) && !IsAllowedLogoUrl(input.LogoUrl.Trim()))
        {
            ModelState.AddModelError(
                "Input.LogoUrl",
                "آدرس لوگو باید با http/https یا مسیر داخلی / شروع شود.");
        }

        return ModelState.IsValid;
    }

    protected async Task RecordAuditAsync(
        string action,
        string summary,
        string tenantCode,
        CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry(
                action,
                summary,
                TenantCode: tenantCode,
                ActorId: _tenantContext.UserId,
                ActorEmail: User.Identity?.Name,
                EntityType: "tenant",
                EntityId: tenantCode,
                IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken).ConfigureAwait(false);
    }

    private static bool IsAllowedLogoUrl(string value)
    {
        if (value.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        if (value.StartsWith('/'))
        {
            return true;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
