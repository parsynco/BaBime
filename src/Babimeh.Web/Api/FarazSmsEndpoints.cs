using Babimeh.Application.Notifications;
using Babimeh.Web.Auth;

namespace Babimeh.Web.Api;

public static class FarazSmsEndpoints
{
    public static IEndpointRouteBuilder MapFarazSmsEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/v1/admin/sms")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        group.MapGet("/balance", async (IFarazSmsService sms, CancellationToken ct) =>
            Results.Ok(await sms.GetBalanceAsync(ct).ConfigureAwait(false)));

        group.MapGet("/profile", async (IFarazSmsService sms, CancellationToken ct) =>
            Results.Ok(await sms.GetProfileAsync(ct).ConfigureAwait(false)));

        group.MapGet("/lines", async (
            string? search,
            bool? isDedicated,
            IFarazSmsService sms,
            CancellationToken ct) =>
            Results.Ok(await sms.GetAccessibleLinesAsync(search, isDedicated, ct).ConfigureAwait(false)));

        group.MapGet("/patterns", async (
            string? search,
            string? status,
            bool? isShared,
            IFarazSmsService sms,
            CancellationToken ct) =>
            Results.Ok(await sms.GetPatternsAsync(search, status, isShared, ct).ConfigureAwait(false)));

        group.MapGet("/send-requests", async (
            string? search,
            string? status,
            long? lineId,
            int? page,
            int? limit,
            IFarazSmsService sms,
            CancellationToken ct) =>
            Results.Ok(await sms.GetSendRequestsAsync(search, status, lineId, page ?? 1, limit ?? 20, ct).ConfigureAwait(false)));

        group.MapGet("/send-requests/{id}", async (
            string id,
            IFarazSmsService sms,
            CancellationToken ct) =>
            Results.Ok(await sms.GetSendRequestAsync(id, ct).ConfigureAwait(false)));

        group.MapGet("/send-requests/{id}/items", async (
            string id,
            string? search,
            string? status,
            int? page,
            int? limit,
            IFarazSmsService sms,
            CancellationToken ct) =>
            Results.Ok(await sms.GetSendRequestItemsAsync(id, search, status, page ?? 1, limit ?? 50, ct).ConfigureAwait(false)));

        group.MapGet("/delivery-report/{id}", async (
            string id,
            IFarazSmsService sms,
            CancellationToken ct) =>
        {
            var detail = await sms.GetSendRequestAsync(id, ct).ConfigureAwait(false);
            var items = await sms.GetSendRequestItemsAsync(id, null, null, 1, 200, ct).ConfigureAwait(false);
            return Results.Ok(new { detail, items });
        });

        group.MapGet("/inbox", async (
            int? page,
            int? limit,
            IFarazSmsService sms,
            CancellationToken ct) =>
            Results.Ok(await sms.GetInboxAsync(page ?? 1, limit ?? 20, ct).ConfigureAwait(false)));

        return app;
    }
}
