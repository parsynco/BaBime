using Babimeh.Application.Identity;
using Microsoft.AspNetCore.Hosting;

namespace Babimeh.Web.Auth;

/// <summary>
/// Staff refresh token cookie (FR-AUTH-003). The token itself is never exposed to JavaScript.
/// </summary>
public static class StaffRefreshCookies
{
    public const string Name = "babimeh.staff.refresh";

    public static void Append(HttpContext http, StaffRefreshTokenIssue issue)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(issue);

        http.Response.Cookies.Append(Name, issue.Token, Options(http, issue.ExpiresAt));
    }

    public static void Clear(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        http.Response.Cookies.Delete(Name, Options(http, expiresAt: null));
    }

    public static string? Read(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return http.Request.Cookies.TryGetValue(Name, out var token) && !string.IsNullOrWhiteSpace(token)
            ? token
            : null;
    }

    private static CookieOptions Options(HttpContext http, DateTimeOffset? expiresAt)
    {
        var environment = http.RequestServices.GetRequiredService<IWebHostEnvironment>();
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = !environment.IsDevelopment() || http.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            IsEssential = true,
            Expires = expiresAt,
        };
    }
}
