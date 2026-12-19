namespace InsuHub.Application.Platform;

/// <summary>Per-tenant feature switches (FR-ADM-010). Unknown keys default to enabled.</summary>
public interface IFeatureFlagService
{
    Task<IReadOnlyList<FeatureFlag>> ListAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task<bool> IsEnabledAsync(
        string tenantCode,
        string key,
        CancellationToken cancellationToken = default);

    Task SetAsync(
        string tenantCode,
        string key,
        bool enabled,
        string? updatedBy = null,
        CancellationToken cancellationToken = default);
}

public sealed record FeatureFlag(string Key, bool Enabled, DateTimeOffset? UpdatedAt, string? UpdatedBy)
{
    public static FeatureFlag Default(string key) => new(key, true, null, null);

    public static FeatureFlag Default(string key, bool enabled) => new(key, enabled, null, null);
}

public static class FeatureFlagKeys
{
    public const string Ocr = "module.ocr";
    public const string DiscountTransfer = "module.discount_transfer";
    public const string SmsNotifications = "notify.sms";
    public const string EmailNotifications = "notify.email";
    public const string FlowsV2 = "flows-v2";

    public static readonly (string Key, string Title, bool DefaultEnabled)[] Catalog =
    [
        (Ocr, "پردازش مدرک با OCR", true),
        (DiscountTransfer, "انتقال تخفیف", true),
        (SmsNotifications, "اعلان پیامکی", true),
        (EmailNotifications, "اعلان ایمیلی", true),
        (FlowsV2, "جریان‌های جدید (v2)", false),
    ];

    public static bool DefaultEnabled(string key) =>
        Catalog.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal)).DefaultEnabled;

    public static bool IsKnown(string key) =>
        Catalog.Any(item => string.Equals(item.Key, key, StringComparison.Ordinal));
}
