using System.Globalization;
using System.Security.Claims;
using InsuHub.Application.Inquiries;
using InsuHub.Domain.Inquiries;
using InsuHub.Infrastructure.Identity;

namespace InsuHub.Web.Api;

/// <summary>
/// API S2. policy «Customer»
/// tenant claim.
/// </summary>
public static class InquiryEndpoints
{
    private const string InquiriesPath = "/api/v1/inquiries";

    public static IEndpointRouteBuilder MapInquiryEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup(InquiriesPath).RequireAuthorization("Customer");

        group.MapPost("/", async (
            InquiryRequest dto,
            ClaimsPrincipal user,
            IInquiryService inquiries,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var input = InquiryInput.Create(dto.Plate, dto.OwnerNationalId, dto.BirthDate, dto.Mobile, dto.PostalCode);
            var result = await inquiries.StartAsync(new StartInquiryCommand(tenantCode, customerId, input), ct);

            if (!result.Accepted || result.Inquiry is null)
            {
                if (result.ErrorCode == "INQUIRY_RATE_LIMITED")
                {
                    return Results.Json(
                        new { error = new { code = "INQUIRY_RATE_LIMITED", message = "تعداد استعلام برای این کد ملی بیش از حد مجاز است؛ یک ساعت دیگر تلاش کنید." } },
                        statusCode: StatusCodes.Status429TooManyRequests);
                }

                return Results.Json(
                    new
                    {
                        error = new
                        {
                            code = "INQUIRY_INVALID_INPUT",
                            message = "اطلاعات فرم استعلام معتبر نیست.",
                            details = result.ValidationErrors,
                        }
                    },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Accepted(
                $"{InquiriesPath}/{result.Inquiry.Id}",
                new { data = Map(result.Inquiry) });
        });

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal user,
            IInquiryService inquiries,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var result = await inquiries.GetAsync(tenantCode, customerId, id, ct);
            return result.Inquiry is null
                ? NotFound()
                : Results.Ok(new { data = Map(result.Inquiry) });
        });

        group.MapGet("/", async (ClaimsPrincipal user, IInquiryService inquiries, CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var items = await inquiries.ListAsync(tenantCode, customerId, ct);
            return Results.Ok(new { data = items.Select(Map) });
        });

        return app;
    }

    public static IEndpointRouteBuilder MapGuestInquiryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/inquiries/guest", async (
            GuestInquiryRequest dto,
            IInquiryService inquiries,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(dto.TenantCode))
            {
                return Results.Json(
                    new { error = new { code = "TENANT_REQUIRED", message = "کد کارگزاری الزامی است." } },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var input = InquiryInput.Create(dto.Plate, dto.OwnerNationalId, dto.BirthDate, dto.Mobile, dto.PostalCode);
            var result = await inquiries.StartAsync(new StartInquiryCommand(dto.TenantCode, Guid.Empty, input), ct);

            if (!result.Accepted || result.Inquiry is null)
            {
                if (result.ErrorCode == "INQUIRY_RATE_LIMITED")
                {
                    return Results.Json(
                        new { error = new { code = "INQUIRY_RATE_LIMITED", message = "تعداد استعلام برای این کد ملی بیش از حد مجاز است؛ یک ساعت دیگر تلاش کنید." } },
                        statusCode: StatusCodes.Status429TooManyRequests);
                }

                return Results.Json(
                    new
                    {
                        error = new
                        {
                            code = "INQUIRY_INVALID_INPUT",
                            message = "اطلاعات فرم استعلام معتبر نیست.",
                            details = result.ValidationErrors,
                        }
                    },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Accepted(
                $"/api/v1/inquiries/{result.Inquiry.Id}",
                new { data = Map(result.Inquiry) });
        }).AllowAnonymous();

        app.MapGet("/api/v1/inquiries/{id:guid}/guest", async (
            Guid id,
            string tenantCode,
            IInquiryService inquiries,
            CancellationToken ct) =>
        {
            var result = await inquiries.GetGuestAsync(tenantCode, id, ct);
            return result.Inquiry is null
                ? NotFound()
                : Results.Ok(new { data = Map(result.Inquiry) });
        }).AllowAnonymous();

        return app;
    }

    private static bool TryReadCaller(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode)
            && Guid.TryParse(idValue, out customerId);
    }

    private static object Map(Inquiry inquiry) => new
    {
        id = inquiry.Id,
        status = inquiry.Status.ToString().ToLowerInvariant(),
        createdAt = inquiry.CreatedAt,
        completedAt = inquiry.CompletedAt,
        input = new
        {
            plate = inquiry.Input.Plate,
            ownerNationalId = inquiry.Input.OwnerNationalId,
            birthDate = inquiry.Input.BirthDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            mobile = inquiry.Input.Mobile,
            postalCode = inquiry.Input.PostalCode,
        },
        services = inquiry.Services
            .OrderBy(s => s.Kind)
            .Select(s => new
            {
                kind = KindKey(s.Kind),
                label = Label(s.Kind),
                state = s.State.ToString().ToLowerInvariant(),
                provider = s.Provider,
                durationMs = s.DurationMs,
                error = s.ErrorMessage,
                completedAt = s.CompletedAt,
            }),
        decision = inquiry.Decision is null
            ? null
            : new
            {
                outcome = inquiry.Decision.Outcome.ToString().ToLowerInvariant(),
                canContinueToQuotes = inquiry.Decision.CanContinueToQuotes,
                canRetryLater = inquiry.Decision.CanRetryLater,
                noClaimDiscountPercent = inquiry.Decision.NoClaimDiscountPercent,
                decidedAt = inquiry.Decision.DecidedAt,
                reasons = inquiry.Decision.Reasons.Select(r => new { code = r.Code, message = r.Message }),
            },
    };

    private static string KindKey(VerificationServiceKind kind) => kind switch
    {
        VerificationServiceKind.Identity => "identity",
        VerificationServiceKind.PostalCode => "postalCode",
        VerificationServiceKind.InsuranceHistory => "insuranceHistory",
        _ => kind.ToString().ToLowerInvariant(),
    };

    private static string Label(VerificationServiceKind kind) => kind switch
    {
        VerificationServiceKind.Identity => "احراز هویت مالک",
        VerificationServiceKind.PostalCode => "اعتبارسنجی کدپستی",
        VerificationServiceKind.InsuranceHistory => "سابقه بیمه و تخفیف",
        _ => kind.ToString(),
    };

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "AUTH_UNAUTHORIZED", message = "احراز هویت نشده است." } },
        statusCode: StatusCodes.Status401Unauthorized);

    private static IResult NotFound() => Results.Json(
        new { error = new { code = "INQUIRY_NOT_FOUND", message = "پرونده استعلام یافت نشد." } },
        statusCode: StatusCodes.Status404NotFound);

    private sealed record InquiryRequest(
        string? Plate,
        string? OwnerNationalId,
        string? BirthDate,
        string? Mobile,
        string? PostalCode);

    private sealed record GuestInquiryRequest(
        string? TenantCode,
        string? Plate,
        string? OwnerNationalId,
        string? BirthDate,
        string? Mobile,
        string? PostalCode);
}
