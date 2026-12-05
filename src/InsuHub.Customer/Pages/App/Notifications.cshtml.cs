using InsuHub.Web.Hosting;
using System.Security.Claims;
using InsuHub.Application.Notifications;
using InsuHub.Application.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace InsuHub.Customer.Pages.App;

public sealed class NotificationsModel(
    IInAppNotificationService notifications,
    INotificationPreferenceStore preferences,
    IOptions<PlatformOptions> platform) : PageModel
{
    public bool IsAuthenticated => User.Identity?.IsAuthenticated == true;
    public string TenantCode { get; private set; } = string.Empty;
    public IReadOnlyList<InAppNotification> Items { get; private set; } = Array.Empty<InAppNotification>();
    public NotificationPreference? Preference { get; private set; }
    public string? Error { get; set; }
    public string? Message { get; set; }

    [BindProperty] public bool SmsEnabled { get; set; } = true;
    [BindProperty] public bool EmailEnabled { get; set; } = true;
    [BindProperty] public bool InAppEnabled { get; set; } = true;

    private string ResolveTenant() => TenantHost.GetTenantCode(Request.Host.Host, platform.Value.BaseDomain) ?? platform.Value.DefaultTenantCode;

    private bool TryCaller(out string tenantCode, out Guid customerId)
    {
        tenantCode = User.FindFirstValue("tenant_code") ?? string.Empty;
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        customerId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(tenantCode)) tenantCode = ResolveTenant();
        return Guid.TryParse(idValue, out customerId);
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        ViewData["Title"] = "اعلان‌ها | InsuHub";
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        Items = await notifications.ListAsync(TenantCode, customerId, NotificationOwnerTypes.Customer, unreadOnly: false, take: 50, ct);
        Preference = await preferences.FindAsync(TenantCode, customerId, NotificationOwnerTypes.Customer, ct);
        if (Preference is not null)
        {
            SmsEnabled = Preference.SmsEnabled;
            EmailEnabled = Preference.EmailEnabled;
            InAppEnabled = Preference.InAppEnabled;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostPreferenceAsync(CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        var pref = new NotificationPreference(customerId, NotificationOwnerTypes.Customer, SmsEnabled, EmailEnabled, InAppEnabled, DateTimeOffset.UtcNow);
        await preferences.UpsertAsync(TenantCode, pref, ct);
        Message = "ترجیحات ذخیره شد.";
        return RedirectToPage("Notifications");
    }

    public async Task<IActionResult> OnPostReadAsync(Guid id, CancellationToken ct)
    {
        TenantCode = ResolveTenant();
        if (!IsAuthenticated || !TryCaller(out var tc, out var customerId))
        {
            return Redirect("/app/login");
        }
        TenantCode = tc;
        await notifications.MarkReadAsync(TenantCode, customerId, NotificationOwnerTypes.Customer, id, ct);
        return RedirectToPage("Notifications");
    }
}