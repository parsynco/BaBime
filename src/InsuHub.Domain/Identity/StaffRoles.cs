namespace InsuHub.Domain.Identity;

/// <summary>
/// </summary>
public static class StaffRoles
{
    public const string Customer = "customer";
    public const string IssuanceExpert = "issuance_expert";
    public const string IssuanceSupervisor = "issuance_supervisor";
    public const string TenantAdmin = "tenant_admin";
    public const string TenantFinance = "tenant_finance";
    public const string Seller = "seller";
    public const string Support = "support";
    public const string PlatformSupport = "platform_support";
    public const string PlatformAdmin = "platform_admin";
    public const string ServiceAccount = "service_account";

    public static bool IsValid(string? role) => role is
        Customer
        or IssuanceExpert
        or IssuanceSupervisor
        or TenantAdmin
        or TenantFinance
        or Seller
        or Support
        or PlatformSupport
        or PlatformAdmin
        or ServiceAccount;

    public static bool IsPlatformRole(string? role) => role is PlatformAdmin or PlatformSupport;

    public static bool IsIssuerPanelRole(string? role) => role is IssuanceExpert or IssuanceSupervisor or Support;

    public static string DisplayName(string role) => role switch
    {
        Customer => "مشتری",
        IssuanceExpert => "کارشناس صدور",
        IssuanceSupervisor => "سرپرست کارشناسان",
        TenantAdmin => "مدیر کارگزاری",
        TenantFinance => "مالی کارگزاری",
        Seller => "فروشنده",
        Support => "پشتیبان",
        PlatformSupport => "پشتیبان پلتفرم",
        PlatformAdmin => "مدیر کل سیستم",
        ServiceAccount => "حساب سرویس",
        _ => role,
    };
}
