using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using InsuHub.Application.Common;
using InsuHub.Application.Identity;
using InsuHub.Application.Platform;
using InsuHub.Application.Policies;
using InsuHub.Application.Tenancy;
using InsuHub.Infrastructure;
using InsuHub.Infrastructure.Identity;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Security;
using InsuHub.Web.Api;
using InsuHub.Web.Auth;
using InsuHub.Web.Diagnostics;
using InsuHub.Web.Hosting;
using InsuHub.Web.Middleware;

namespace InsuHub.Web.Hosting;

public static class InsuHubPlatformExtensions
{
    public static WebApplicationBuilder AddInsuHubPlatform(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<PlatformOptions>(
            builder.Configuration.GetSection(PlatformOptions.SectionName));
        builder.Services.Configure<StaffMfaOptions>(
            builder.Configuration.GetSection(StaffMfaOptions.SectionName));
        builder.Services.Configure<PlatformSsoOptions>(
            builder.Configuration.GetSection(PlatformSsoOptions.SectionName));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
        builder.Services.AddInsuHubInfrastructure(builder.Configuration);

        var dataProtection = builder.Services.AddDataProtection().SetApplicationName("InsuHub");
        var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
        if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
        {
            Directory.CreateDirectory(dataProtectionKeysPath);
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
        }

        var jwtOptions = builder.Configuration.GetSection(CustomerJwtOptions.SectionName).Get<CustomerJwtOptions>()
            ?? new CustomerJwtOptions();

        builder.Services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "insuhub.staff.auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
                options.LoginPath = "/admin/login";
                options.AccessDeniedPath = "/admin/denied";
                options.ReturnUrlParameter = "returnUrl";
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;

                options.Events.OnValidatePrincipal = StaffSessionValidator.ValidateAsync;

                options.Events.OnRedirectToLogin = context =>
                {
                    if (context.Request.Path.StartsWithSegments("/api"))
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return Task.CompletedTask;
                    }

                    context.Response.Redirect(context.RedirectUri);
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    if (context.Request.Path.StartsWithSegments("/api"))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return Task.CompletedTask;
                    }

                    context.Response.Redirect(context.RedirectUri);
                    return Task.CompletedTask;
                };
            })
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters = new CustomerJwtIssuer(
                    Microsoft.Extensions.Options.Options.Create(jwtOptions)).BuildValidationParameters();
                options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (string.IsNullOrWhiteSpace(context.Token)
                            && context.Request.Cookies.TryGetValue("insuhub.customer.access", out var cookieToken)
                            && !string.IsNullOrWhiteSpace(cookieToken))
                        {
                            context.Token = cookieToken;
                        }
                        return Task.CompletedTask;
                    },
                };
            })
            .AddPlatformSso(builder.Configuration, requireHttpsMetadata: !builder.Environment.IsDevelopment());

        if (!builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = 100,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                            AutoReplenishment = true,
                        }));
                options.OnRejected = async (context, cancellationToken) =>
                {
                    context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
                    await context.HttpContext.Response.WriteAsync(
                        "{\"error\":{\"code\":\"RATE_LIMITED\",\"message\":\"تعداد درخواست‌ها بیش از حد مجاز است؛ کمی بعد دوباره تلاش کنید.\"}}",
                        cancellationToken);
                };
            });
        }

        builder.Services.AddAuthorization(options =>
        {
            StaffPolicies.Configure(options);
            options.AddPolicy("Customer", policy =>
                policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                    .RequireAuthenticatedUser()
                    .RequireRole("customer"));
        });

        builder.Services.AddRazorPages(options =>
        {
            options.Conventions.AuthorizeFolder("/Admin");
            options.Conventions.AuthorizeFolder("/Issuer", StaffPolicies.Expert);
            options.Conventions.AuthorizeFolder("/SuperAdmin", StaffPolicies.PlatformAdmin);
            options.Conventions.AuthorizeFolder("/TenantPanel", StaffPolicies.Seller);
            options.Conventions.AllowAnonymousToPage("/Admin/Login");
            options.Conventions.AllowAnonymousToPage("/Admin/LoginOtp");
            options.Conventions.AllowAnonymousToPage("/Admin/LoginTotp");
            options.Conventions.AllowAnonymousToPage("/Admin/ForgotPassword");
            options.Conventions.AllowAnonymousToPage("/Admin/ResetPassword");
            options.Conventions.AllowAnonymousToPage("/Admin/Denied");
            options.Conventions.AuthorizePage("/Admin/Tenants", StaffPolicies.PlatformAdmin);
            options.Conventions.AuthorizePage("/Admin/Create", StaffPolicies.PlatformAdmin);
            options.Conventions.AuthorizePage("/Admin/Edit", StaffPolicies.TenantAdmin);
            options.Conventions.AuthorizePage("/Admin/Audit", StaffPolicies.AuditReader);
        });

        builder.Services.AddSingleton<HtmlEncoder>(
            HtmlEncoder.Create(UnicodeRanges.All));

        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
            {
                Title = "InsuHub API",
                Version = "v1",
                Description = "Public and staff HTTP APIs for the InsuHub platform.",
            });
        });

        return builder;
    }

    public static void ValidateInsuHubConfiguration(this WebApplication app)
    {
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        {
            return;
        }

        var policyOptions = app.Services.GetRequiredService<PolicyOptions>();
        EnsureConfiguredSecret(policyOptions.DocumentTokenKey, "Policies:DocumentTokenKey");
        if (string.IsNullOrWhiteSpace(policyOptions.DocumentTokenKeyId)
            || policyOptions.DocumentTokenKeyId.Contains('.', StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Policies:DocumentTokenKeyId must be non-empty and must not contain a dot.");
        }

        foreach (var previous in policyOptions.PreviousDocumentTokenKeys())
        {
            EnsureConfiguredSecret(
                previous.Value,
                $"Policies:DocumentTokenPreviousKeys[{previous.Key}]");
        }

        var jwtOptions = app.Configuration.GetSection(CustomerJwtOptions.SectionName).Get<CustomerJwtOptions>()
            ?? new CustomerJwtOptions();
        EnsureConfiguredSecret(jwtOptions.SigningKey, "Jwt:SigningKey");

        var encryptionOptions = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<EncryptionOptions>>().Value;
        if (string.IsNullOrWhiteSpace(encryptionOptions.Key) && string.IsNullOrWhiteSpace(encryptionOptions.Passphrase))
        {
            throw new InvalidOperationException(
                "Encryption:Key (base64 32 bytes) or Encryption:Passphrase is required outside development.");
        }
    }

    public static WebApplication UseInsuHubPlatform(this WebApplication app)
    {
        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor
                | ForwardedHeaders.XForwardedProto
                | ForwardedHeaders.XForwardedHost,
        });

        if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
        {
            app.UseExceptionHandler("/Error");
            app.UseHsts();
            app.UseHttpsRedirection();
        }

        app.UseSwagger();
        if (app.Environment.IsDevelopment())
        {
            app.UseSwaggerUI();
        }

        app.UseMiddleware<TraceIdMiddleware>();
        app.UseMiddleware<MetricsMiddleware>();
        app.Use(async (context, next) =>
        {
            var nonceBytes = new byte[16];
            System.Security.Cryptography.RandomNumberGenerator.Fill(nonceBytes);
            var nonce = Convert.ToBase64String(nonceBytes);
            context.Items["csp-nonce"] = nonce;

            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            context.Response.Headers["Content-Security-Policy"] =
                "default-src 'self'; "
                + $"script-src 'self' 'nonce-{nonce}'; "
                + "style-src 'self' 'unsafe-inline'; "
                + "img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws: wss:; object-src 'none'; "
                + "base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
            await next(context);
        });
        app.UseMiddleware<TenantSurfaceMiddleware>();

        app.UseRouting();
        app.UseWhen(context => !IsSpaEntryRequest(context), branch => branch.UseStaticFiles());

        app.UseAuthentication();
        app.UseMiddleware<ApiKeyAuthenticationMiddleware>();
        app.UseMiddleware<StaffMfaEnforcementMiddleware>();
        app.UseMiddleware<SubscriptionEnforcementMiddleware>();
        app.UseMiddleware<FileUploadSecurityMiddleware>();
        app.UseAuthorization();
        if (!app.Environment.IsEnvironment("Testing"))
        {
            app.UseRateLimiter();
        }

        return app;
    }

    public static WebApplication MapInsuHubPlatformEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/metrics", (InsuHub.Infrastructure.Observability.MetricsRegistry registry) =>
            Results.Text(registry.Render(), "text/plain; version=0.0.4; charset=utf-8"));

        app.MapGet(
            "/api/v1/public/tenant",
            async (
                string? code,
                HttpContext http,
                ITenantDirectory tenants,
                IOptions<PlatformOptions> platform,
                CancellationToken cancellationToken) =>
            {
                var resolvedCode = string.IsNullOrWhiteSpace(code)
                    ? TenantHost.GetTenantCode(http.Request.Host.Host, platform.Value.BaseDomain)
                      ?? platform.Value.DefaultTenantCode
                    : code;

                var tenant = await tenants.FindByCodeAsync(resolvedCode, cancellationToken);
                if (tenant is null || !tenant.IsActive)
                {
                    return Results.NotFound();
                }

                http.Response.Headers.CacheControl = "public, max-age=300";
                return Results.Ok(new TenantBrandingResponse(
                    tenant.Code,
                    tenant.Branding.DisplayName,
                    tenant.Branding.LogoUrl,
                    tenant.Branding.PrimaryColor,
                    tenant.Branding.SecondaryColor,
                    tenant.Branding.SupportPhone));
            });

        var authApi = app.MapGroup("/api/v1/auth");
        const string CustomerRefreshCookie = "insuhub.customer.refresh";

        static void SetRefreshCookie(HttpContext http, string refreshToken, DateTimeOffset expiresAt)
        {
            http.Response.Cookies.Append(CustomerRefreshCookie, refreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = !http.Request.IsHttps ? false : true,
                SameSite = SameSiteMode.Lax,
                Path = "/api/v1/auth",
                Expires = expiresAt,
            });
        }

        static void ClearRefreshCookie(HttpContext http)
        {
            http.Response.Cookies.Delete(CustomerRefreshCookie, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Path = "/api/v1/auth",
            });
        }

        authApi.MapPost("/otp/request", async (
            OtpRequestDto dto,
            ICustomerOtpService otp,
            CancellationToken ct) =>
        {
            var result = await otp.RequestAsync(
                new OtpRequestCommand(dto.TenantCode ?? string.Empty, dto.PhoneNumber ?? string.Empty),
                ct);
            if (!result.Succeeded)
            {
                return Results.Json(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
                    statusCode: result.ErrorCode == "AUTH_OTP_RATE_LIMIT" ? StatusCodes.Status429TooManyRequests : StatusCodes.Status400BadRequest);
            }

            return Results.Ok(new { data = new { sent = true, expiresAt = result.ExpiresAt } });
        });

        authApi.MapPost("/otp/verify", async (
            OtpVerifyDto dto,
            HttpContext http,
            ICustomerOtpService otp,
            CancellationToken ct) =>
        {
            var result = await otp.VerifyAsync(
                new OtpVerifyCommand(dto.TenantCode ?? string.Empty, dto.PhoneNumber ?? string.Empty, dto.Code ?? string.Empty),
                ct);
            if (!result.Succeeded || result.Auth is null || result.RefreshToken is null || result.RefreshTokenExpiresAt is null)
            {
                var status = result.ErrorCode == "AUTH_OTP_EXPIRED" ? StatusCodes.Status401Unauthorized : StatusCodes.Status400BadRequest;
                return Results.Json(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } }, statusCode: status);
            }

            SetRefreshCookie(http, result.RefreshToken, result.RefreshTokenExpiresAt.Value);
            return Results.Ok(new
            {
                data = new
                {
                    accessToken = result.Auth.AccessToken,
                    accessTokenExpiresAt = result.Auth.AccessTokenExpiresAt,
                    user = new { id = result.Auth.UserId, tenantCode = result.Auth.TenantCode, phoneNumber = result.Auth.PhoneNumber },
                }
            });
        });

        authApi.MapPost("/refresh", async (HttpContext http, ICustomerOtpService otp, CancellationToken ct) =>
        {
            if (!http.Request.Cookies.TryGetValue(CustomerRefreshCookie, out var refreshToken) || string.IsNullOrWhiteSpace(refreshToken))
            {
                return Results.Json(new { error = new { code = "AUTH_REFRESH_INVALID", message = "نشست معتبر نیست." } },
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            var result = await otp.RefreshAsync(refreshToken, ct);
            if (!result.Succeeded || result.Auth is null || result.RefreshToken is null || result.RefreshTokenExpiresAt is null)
            {
                ClearRefreshCookie(http);
                return Results.Json(new { error = new { code = result.ErrorCode, message = result.ErrorMessage } },
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            SetRefreshCookie(http, result.RefreshToken, result.RefreshTokenExpiresAt.Value);
            return Results.Ok(new
            {
                data = new
                {
                    accessToken = result.Auth.AccessToken,
                    accessTokenExpiresAt = result.Auth.AccessTokenExpiresAt,
                    user = new { id = result.Auth.UserId, tenantCode = result.Auth.TenantCode, phoneNumber = result.Auth.PhoneNumber },
                }
            });
        });

        authApi.MapPost("/logout", async (HttpContext http, ICustomerOtpService otp, CancellationToken ct) =>
        {
            if (http.Request.Cookies.TryGetValue(CustomerRefreshCookie, out var refreshToken) && !string.IsNullOrWhiteSpace(refreshToken))
            {
                await otp.RevokeRefreshTokenAsync(refreshToken, ct);
            }

            ClearRefreshCookie(http);
            return Results.Ok(new { data = new { loggedOut = true } });
        });

        authApi.MapGet("/me", (ClaimsPrincipal user) =>
        {
            if (user.Identity?.IsAuthenticated != true)
            {
                return Results.Json(new { error = new { code = "AUTH_UNAUTHORIZED", message = "احراز هویت نشده است." } },
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            return Results.Ok(new
            {
                data = new
                {
                    id = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"),
                    tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim),
                    phoneNumber = user.FindFirstValue("phone"),
                    role = user.FindFirstValue(ClaimTypes.Role),
                }
            });
        }).RequireAuthorization("Customer");

        // Shared endpoints that remain in Web.Auth:
        app.MapDataSubjectEndpoints();
        app.MapOrderEndpoints();
        app.MapPolicyEndpoints();
        app.MapRefundEndpoints();

        if (app.Configuration.GetValue<bool>($"{PlatformSsoOptions.SectionName}:Enabled"))
        {
            app.MapGet(
                    "/admin/sso",
                    (string? returnUrl) => Results.Challenge(
                        new AuthenticationProperties
                        {
                            RedirectUri = StaffRedirects.LocalOrAdmin(returnUrl),
                        },
                        [PlatformSsoDefaults.Scheme]))
                .AllowAnonymous();
        }
        // Module-owned endpoints are registered by each host/module aggregator.

        app.MapRazorPages();

        return app;
    }

    private static bool IsSpaEntryRequest(HttpContext context)
    {
        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        {
            return false;
        }

        var path = context.Request.Path.Value?.TrimEnd('/') ?? string.Empty;
        return path.Equals("/app", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/app/index.html", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/issuer", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/issuer/index.html", StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureConfiguredSecret(string value, string key)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.StartsWith("dev-only", StringComparison.OrdinalIgnoreCase)
            || value.Length < 32)
        {
            throw new InvalidOperationException(
                $"{key} must be set to a non-development secret of at least 32 characters outside Development/Testing.");
        }
    }
}

file sealed record OtpRequestDto(string? TenantCode, string? PhoneNumber);
file sealed record OtpVerifyDto(string? TenantCode, string? PhoneNumber, string? Code);