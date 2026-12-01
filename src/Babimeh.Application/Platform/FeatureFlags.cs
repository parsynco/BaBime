namespace Babimeh.Application.Platform;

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
}

public static class FeatureFlagKeys
{
    public const string Ocr = "module.ocr";
    public const string DiscountTransfer = "module.discount_transfer";
    public const string SmsNotifications = "notify.sms";
    public const string EmailNotifications = "notify.email";

    public static readonly (string Key, string Title)[] Catalog =
    [
        (Ocr, "پردازش مدرک با OCR"),
        (DiscountTransfer, "انتقال تخفیف"),
        (SmsNotifications, "اعلان پیامکی"),
        (EmailNotifications, "اعلان ایمیلی"),
    ];

    public static bool IsKnown(string key) =>
        Catalog.Any(item => string.Equals(item.Key, key, StringComparison.Ordinal));
}
