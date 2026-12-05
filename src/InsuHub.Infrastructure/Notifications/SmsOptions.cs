namespace InsuHub.Infrastructure.Notifications;

/// <summary>
/// (FR-AUTH-001 FR-NOTIF-001). `mock` for pilot, `kavenegar`, `smsir` or `farazsms` with an API key.
/// BaseUrl overrides the provider default (FarazSMS defaults to https://api.iranpayamak.com).
/// </summary>
public sealed class SmsOptions
{
    public const string SectionName = "Sms";

    public string Provider { get; set; } = "mock";

    public string? ApiKey { get; set; }

    public string? Sender { get; set; }

    public string? BaseUrl { get; set; }

    /// <summary>FarazSMS pattern code used for OTP; falls back to the keyword path when empty.</summary>
    public string? OtpPatternCode { get; set; }

    /// <summary>Variable name expected by the configured OTP pattern (default: code).</summary>
    public string? OtpPatternVariable { get; set; }

    /// <summary>Digits sent to the provider: english (default) or persian.</summary>
    public string? NumberFormat { get; set; }
}
