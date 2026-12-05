using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace InsuHub.Web.Auth;

/// <summary>Protected short-lived state shared by password, device OTP, TOTP, and SSO sign-in.</summary>
public sealed record StaffPendingLogin(
    string ChallengeId,
    Guid UserId,
    bool RememberMe,
    string? ReturnUrl,
    DateTimeOffset ExpiresAt,
    bool TotpRequired = false);

public static class StaffPendingLoginCookie
{
    public const string Name = "insuhub.staff.otp";
    private const string Purpose = "InsuHub.Staff.PendingOtp.v1";

    public static void Set(HttpContext http, StaffPendingLogin payload)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(payload);

        var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector(Purpose);
        var protectedValue = protector.Protect(JsonSerializer.Serialize(payload));
        http.Response.Cookies.Append(Name, protectedValue, Options(http, payload.ExpiresAt.AddMinutes(5)));
    }

    public static StaffPendingLogin? Read(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (!http.Request.Cookies.TryGetValue(Name, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector(Purpose);
            var payload = JsonSerializer.Deserialize<StaffPendingLogin>(protector.Unprotect(raw));
            return payload is not null && payload.ExpiresAt > DateTimeOffset.UtcNow ? payload : null;
        }
        catch (Exception ex) when (ex is JsonException or System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    public static void Clear(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        http.Response.Cookies.Delete(Name, Options(http, expiresAt: null));
    }

    private static CookieOptions Options(HttpContext http, DateTimeOffset? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = http.Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        Expires = expiresAt,
    };
}
