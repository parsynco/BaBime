using System.Security.Claims;
using InsuHub.Application.Auditing;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace InsuHub.Web.Auth;

public static class PlatformSsoDefaults
{
    public const string Scheme = "PlatformSso";
    public const string CallbackPath = "/admin/sso/callback";
}

/// <summary>
/// FR-AUTH-007: standards-based OIDC SSO for platform staff. Accounts are linked by a verified
/// email claim only; TOTP and enrollment gates still apply after the external identity is accepted.
/// </summary>
public static class PlatformSsoExtensions
{
    public static AuthenticationBuilder AddPlatformSso(
        this AuthenticationBuilder builder,
        IConfiguration configuration,
        bool requireHttpsMetadata)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(PlatformSsoOptions.SectionName);
        var options = section.Get<PlatformSsoOptions>() ?? new PlatformSsoOptions();
        builder.Services.Configure<PlatformSsoOptions>(section);
        if (!options.Enabled)
        {
            return builder;
        }

        Validate(options, requireHttpsMetadata);

        return builder.AddOpenIdConnect(PlatformSsoDefaults.Scheme, openId =>
        {
            openId.SignInScheme = "Cookies";
            openId.Authority = options.Authority.TrimEnd('/');
            openId.ClientId = options.ClientId;
            openId.ClientSecret = options.ClientSecret;
            openId.CallbackPath = PlatformSsoDefaults.CallbackPath;
            openId.ResponseType = OpenIdConnectResponseType.Code;
            openId.UsePkce = true;
            openId.GetClaimsFromUserInfoEndpoint = true;
            openId.SaveTokens = false;
            openId.RequireHttpsMetadata = requireHttpsMetadata;
            openId.TokenValidationParameters.NameClaimType = "name";
            openId.Scope.Clear();
            foreach (var scope in options.Scopes.Distinct(StringComparer.Ordinal))
            {
                openId.Scope.Add(scope);
            }

            openId.Events = new OpenIdConnectEvents
            {
                OnTokenValidated = context => CompleteSignInAsync(context, options),
                OnRemoteFailure = context => FailAsync(
                    context.HttpContext,
                    "remote_failure",
                    context.Failure?.Message,
                    context.Failure),
                OnAccessDenied = context => FailAsync(
                    context.HttpContext,
                    "access_denied",
                    null,
                    null),
            };
        });
    }

    private static async Task CompleteSignInAsync(TokenValidatedContext context, PlatformSsoOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        var http = context.HttpContext;
        var principal = context.Principal;
        var email = principal?.FindFirstValue(ClaimTypes.Email)
            ?? principal?.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(email))
        {
            context.Fail("The identity provider did not return an email claim.");
            return;
        }

        if (options.RequireVerifiedEmail && !IsVerified(principal))
        {
            context.Fail("The identity provider did not confirm a verified email address.");
            return;
        }

        var normalizedEmail = StaffUser.NormalizeEmail(email);
        if (options.AllowedEmailDomains.Length > 0)
        {
            var domain = normalizedEmail[(normalizedEmail.LastIndexOf('@') + 1)..];
            if (!options.AllowedEmailDomains.Any(allowed =>
                    string.Equals(domain, allowed.Trim().TrimStart('@'), StringComparison.OrdinalIgnoreCase)))
            {
                context.Fail("The email domain is not allowed for platform SSO.");
                return;
            }
        }

        var services = http.RequestServices;
        var staff = services.GetRequiredService<IStaffDirectory>();
        var user = await staff.FindByEmailAsync(normalizedEmail, http.RequestAborted);
        if (user is null
            || !user.IsActive
            || (user.Role != StaffRoles.PlatformAdmin && user.Role != StaffRoles.PlatformSupport))
        {
            context.Fail("No active platform account matches this identity.");
            return;
        }

        var mfa = services.GetRequiredService<IOptions<StaffMfaOptions>>().Value;
        var enrollmentRequired = mfa.RequirePlatformAdminTotp
            && user.Role == StaffRoles.PlatformAdmin
            && !user.IsTotpEnabled;
        var totpRequired = !enrollmentRequired && user.IsTotpEnabled;
        var properties = context.Properties ?? new AuthenticationProperties();
        context.Properties = properties;
        var returnUrl = StaffRedirects.LocalOrAdmin(properties.RedirectUri);
        var now = DateTimeOffset.UtcNow;

        if (totpRequired)
        {
            StaffPendingLoginCookie.Set(http, new StaffPendingLogin(
                string.Empty,
                user.Id,
                RememberMe: false,
                returnUrl,
                now.AddMinutes(5),
                TotpRequired: true));
        }

        context.Principal = StaffClaims.Create(
            user,
            totpRequired,
            enrollmentRequired,
            mfaVerified: !totpRequired && !enrollmentRequired && user.IsTotpEnabled);
        properties.IsPersistent = false;
        properties.ExpiresUtc = now.AddHours(8);
        properties.RedirectUri = enrollmentRequired
            ? "/admin/security?required=1"
            : totpRequired
                ? "/admin/login/totp"
                : returnUrl;

        if (totpRequired || enrollmentRequired)
        {
            await AuditAsync(
                services,
                http,
                "staff.sso.mfa_required",
                "ورود سازمانی پذیرفته شد؛ تکمیل احراز هویت دومرحله‌ای لازم است",
                user);
            return;
        }

        await staff.UpdateLastLoginAsync(user.Id, now, http.RequestAborted);
        var refreshTokens = services.GetRequiredService<IStaffRefreshTokenService>();
        var refresh = await refreshTokens.IssueAsync(user, http.RequestAborted);
        StaffRefreshCookies.Append(http, refresh);
        await AuditAsync(
            services,
            http,
            "staff.sso.succeeded",
            "ورود موفق به پنل مدیریت با SSO سازمانی",
            user);
    }

    private static Task FailAsync(
        HttpContext http,
        string reason,
        string? message,
        Exception? failure)
    {
        ArgumentNullException.ThrowIfNull(http);
        var logger = http.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("PlatformSso");
        PlatformSsoLog.Failure(logger, reason, message, failure);
        http.Response.Redirect("/admin/login?sso_error=1");
        return Task.CompletedTask;
    }

    private static bool IsVerified(ClaimsPrincipal? principal)
    {
        var value = principal?.FindFirstValue("email_verified");
        return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "1", StringComparison.Ordinal);
    }

    private static async Task AuditAsync(
        IServiceProvider services,
        HttpContext http,
        string action,
        string summary,
        StaffUser user)
    {
        try
        {
            await services.GetRequiredService<IAuditLog>().RecordAsync(
                new AuditEntry(
                    action,
                    summary,
                    TenantCode: user.TenantCode,
                    ActorId: user.Id,
                    ActorEmail: user.Email,
                    EntityType: "staff_user",
                    EntityId: user.Id.ToString(),
                    IpAddress: http.Connection.RemoteIpAddress?.ToString()),
                http.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var logger = services.GetRequiredService<ILoggerFactory>()
                .CreateLogger("PlatformSso");
            PlatformSsoLog.AuditFailure(logger, action, ex);
        }
    }

    private static void Validate(PlatformSsoOptions options, bool requireHttpsMetadata)
    {
        if (string.IsNullOrWhiteSpace(options.Authority)
            || !Uri.TryCreate(options.Authority, UriKind.Absolute, out var authority))
        {
            throw new InvalidOperationException(
                "StaffSso:Authority must be an absolute URL when platform SSO is enabled.");
        }

        if (requireHttpsMetadata && authority.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("StaffSso:Authority must use HTTPS outside development.");
        }

        if (string.IsNullOrWhiteSpace(options.ClientId)
            || string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            throw new InvalidOperationException(
                "StaffSso:ClientId and StaffSso:ClientSecret are required when platform SSO is enabled.");
        }

        if (!options.Scopes.Contains("openid", StringComparer.Ordinal))
        {
            throw new InvalidOperationException("StaffSso:Scopes must include openid.");
        }
    }

    private static class PlatformSsoLog
    {
        internal static readonly Action<ILogger, string, string?, Exception?> Failure =
            LoggerMessage.Define<string, string?>(
                LogLevel.Warning,
                new EventId(2001, "PlatformSsoFailure"),
                "Platform SSO failed: {Reason}. {Message}");

        internal static readonly Action<ILogger, string, Exception?> AuditFailure =
            LoggerMessage.Define<string>(
                LogLevel.Warning,
                new EventId(2002, "PlatformSsoAuditFailure"),
                "Could not record SSO audit event {Action}.");
    }
}
