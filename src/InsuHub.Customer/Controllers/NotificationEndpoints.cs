using System.Security.Claims;
using InsuHub.Application.Notifications;
using InsuHub.Infrastructure.Identity;

namespace InsuHub.Web.Api;

/// <summary>Customer in-app inbox (FR-NOTIF-003).</summary>
public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var customer = app.MapGroup("/api/v1").RequireAuthorization("Customer");

        customer.MapGet("/me/notifications", async (
            bool? unreadOnly,
            int? take,
            ClaimsPrincipal user,
            IInAppNotificationService notifications,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var items = await notifications.ListAsync(
                tenantCode,
                customerId,
                NotificationOwnerTypes.Customer,
                unreadOnly ?? false,
                take ?? 50,
                ct);
            return Results.Ok(new
            {
                data = items.Select(item => new
                {
                    id = item.Id,
                    title = item.Title,
                    body = item.Body,
                    url = item.Url,
                    createdAt = item.CreatedAt,
                    readAt = item.ReadAt,
                }),
            });
        });

        customer.MapPost("/me/notifications/{id:guid}/read", async (
            Guid id,
            ClaimsPrincipal user,
            IInAppNotificationService notifications,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var found = await notifications.MarkReadAsync(
                tenantCode,
                customerId,
                NotificationOwnerTypes.Customer,
                id,
                ct);
            return found
                ? Results.NoContent()
                : Results.Json(
                    new { error = new { code = "NOTIFICATION_NOT_FOUND", message = "اعلان یافت نشد." } },
                    statusCode: StatusCodes.Status404NotFound);
        });

        customer.MapGet("/me/notification-preferences", async (
            ClaimsPrincipal user,
            INotificationPreferenceStore preferences,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId)) return Unauthorized();
            var pref = await preferences.FindAsync(tenantCode, customerId, NotificationOwnerTypes.Customer, ct);
            pref ??= new NotificationPreference(customerId, NotificationOwnerTypes.Customer, true, true, true, DateTimeOffset.UtcNow);
            return Results.Ok(new { data = new { smsEnabled = pref.SmsEnabled, emailEnabled = pref.EmailEnabled, inAppEnabled = pref.InAppEnabled, updatedAt = pref.UpdatedAt } });
        });

        customer.MapPut("/me/notification-preferences", async (
            NotificationPreferenceRequest? body,
            ClaimsPrincipal user,
            INotificationPreferenceStore preferences,
            TimeProvider time,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId)) return Unauthorized();
            if (body is null) return Results.Json(new { error = new { code = "PREFERENCE_INVALID", message = "بدنه درخواست معتبر نیست." } }, statusCode: StatusCodes.Status400BadRequest);
            var pref = new NotificationPreference(customerId, NotificationOwnerTypes.Customer, body.SmsEnabled ?? true, body.EmailEnabled ?? true, body.InAppEnabled ?? true, time.GetUtcNow());
            await preferences.UpsertAsync(tenantCode, pref, ct);
            return Results.Ok(new { data = new { smsEnabled = pref.SmsEnabled, emailEnabled = pref.EmailEnabled, inAppEnabled = pref.InAppEnabled, updatedAt = pref.UpdatedAt } });
        });

        return app;
    }

    public sealed record NotificationPreferenceRequest(bool? SmsEnabled, bool? EmailEnabled, bool? InAppEnabled);

    private static bool TryReadCaller(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId);
    }

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "AUTH_UNAUTHORIZED", message = "احراز هویت نشده است." } },
        statusCode: StatusCodes.Status401Unauthorized);
}
