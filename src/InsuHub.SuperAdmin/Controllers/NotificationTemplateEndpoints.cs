using System.Security.Claims;
using InsuHub.Application.Auditing;
using InsuHub.Application.Notifications;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

/// <summary>FR-NOTIF-006: platform-admin template management with preview and versioning.</summary>
public static class NotificationTemplateEndpoints
{
    public sealed record TemplateRequest(string Key, string Channel, string? Subject, string Body, bool Active = true);
    public sealed record PreviewRequest(IReadOnlyDictionary<string, string>? Variables);

    public static IEndpointRouteBuilder MapNotificationTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var admin = app.MapGroup("/api/v1/admin/notification-templates")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        admin.MapGet("/", async (
            INotificationTemplateService service,
            bool? includeInactive,
            CancellationToken ct) =>
        {
            var items = await service.ListAsync(includeInactive ?? false, ct).ConfigureAwait(false);
            return Results.Ok(new { data = items });
        });

        admin.MapGet("/{key}/{channel}", async (
            string key,
            string channel,
            INotificationTemplateService service,
            CancellationToken ct) =>
        {
            var items = await service.ListAsync(includeInactive: true, ct).ConfigureAwait(false);
            var item = items
                .Where(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t.Channel, channel, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.Version)
                .FirstOrDefault();
            return item is null
                ? NotFound()
                : Results.Ok(new { data = item });
        });

        admin.MapPost("/", async (
            [FromBody] TemplateRequest? body,
            ClaimsPrincipal user,
            INotificationTemplateService service,
            IAuditLog audit,
            CancellationToken ct) =>
        {
            if (body is null || string.IsNullOrWhiteSpace(body.Key) || string.IsNullOrWhiteSpace(body.Body))
            {
                return BadRequest("TEMPLATE_INVALID", "کلید و متن قالب الزامی است.");
            }

            NotificationTemplate saved;
            try
            {
                saved = await service.SaveAsync(body.Key, body.Channel, body.Subject ?? string.Empty, body.Body, body.Active, ct).ConfigureAwait(false);
            }
            catch (ArgumentException ex)
            {
                return BadRequest("TEMPLATE_INVALID", ex.Message);
            }

            var actorEmail = user.FindFirstValue(ClaimTypes.Email) ?? user.Identity?.Name ?? "platform";
            await audit.RecordAsync(
                new AuditEntry(
                    "notification.template_saved",
                    $"قالب اعلان {saved.Key} ({saved.Channel}) نسخه {saved.Version} ذخیره شد.",
                    ActorEmail: actorEmail,
                    ActorId: ParseActorId(user),
                    EntityType: "notification_template",
                    EntityId: saved.Id.ToString()),
                ct).ConfigureAwait(false);

            return Results.Created($"/api/v1/admin/notification-templates/{saved.Key}/{saved.Channel}", new { data = saved });
        });

        admin.MapPost("/{key}/{channel}/preview", async (
            string key,
            string channel,
            [FromBody] PreviewRequest? body,
            INotificationTemplateService service,
            CancellationToken ct) =>
        {
            var preview = await service.PreviewAsync(key, channel, body?.Variables, ct).ConfigureAwait(false);
            return preview is null
                ? NotFound()
                : Results.Ok(new { data = preview });
        });

        return app;
    }

    private static Guid? ParseActorId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private static IResult NotFound() =>
        Results.Json(new { error = new { code = "TEMPLATE_NOT_FOUND", message = "قالب یافت نشد." } }, statusCode: StatusCodes.Status404NotFound);

    private static IResult BadRequest(string code, string message) =>
        Results.Json(new { error = new { code, message } }, statusCode: StatusCodes.Status400BadRequest);
}
