using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Orders;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Application.Policies;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class MaintenanceEndpoints
{
    private static readonly string[] ExportRecordTypes =
    [
        "inquiry", "quote_set", "quote", "order", "payment", "policy", "policy_document",
        "discount_transfer", "discount_document", "customer_user", "customer_consent",
        "in_app_notification", "tenant_domain", "feature_flag", "sms_blocklist",
        "report_export", "case_note", "saved_vehicle", "rejection_reason",
        "notification_preference", "api_key", "refund_request", "corrective_invoice",
        "preservation_certificate", "subscription_invoice",
    ];

    public static IEndpointRouteBuilder MapMaintenanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/maintenance")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        group.MapGet("/audit-retention", async (
            IAuditRetention retention,
            int days = 365,
            CancellationToken cancellationToken = default) =>
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, days));
            var count = await retention.CountBeforeAsync(cutoff, cancellationToken).ConfigureAwait(false);
            return Results.Ok(new { cutoff, retainedDays = days, purgeable = count });
        });

        group.MapPost("/audit-retention/purge", async (
            IAuditRetention retention,
            IAuditLog audit,
            int days = 365,
            CancellationToken cancellationToken = default) =>
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, days));
            var removed = await retention.PurgeBeforeAsync(cutoff, cancellationToken).ConfigureAwait(false);
            await audit.RecordAsync(new AuditEntry(
                "audit.retention.purge",
                $"حذف {removed} رکورد حسابرسی قدیمی‌تر از {cutoff:O}",
                TenantCode: null,
                ActorId: null,
                ActorEmail: "platform",
                EntityType: "audit_log"), cancellationToken).ConfigureAwait(false);
            return Results.Ok(new { cutoff, removed });
        });

        group.MapPost("/reprocess", async (
            [FromBody] ReprocessRequest request,
            IIssuanceService issuance,
            IPaymentReconciliationService reconciliation,
            IAuditLog audit,
            CancellationToken cancellationToken) =>
        {
            var tenantCode = request.TenantCode.Trim().ToLowerInvariant();
            var issuanceResult = await issuance.TryIssueAsync(tenantCode, request.OrderId, cancellationToken).ConfigureAwait(false);
            var reconciliationReport = await reconciliation.ReconcileAsync(tenantCode, cancellationToken).ConfigureAwait(false);

            await audit.RecordAsync(new AuditEntry(
                "maintenance.reprocess",
                $"پرونده {request.OrderId} بازپردازش شد. صدور: {issuanceResult.Outcome}; تسویه: {reconciliationReport.Verified} تأیید شد. دلیل: {request.Reason}",
                TenantCode: tenantCode,
                ActorId: null,
                ActorEmail: "platform",
                EntityType: "order",
                EntityId: request.OrderId.ToString()), cancellationToken).ConfigureAwait(false);

            return Results.Ok(new
            {
                orderId = request.OrderId,
                issuanceOutcome = issuanceResult.Outcome.ToString(),
                reconciliation = new
                {
                    Scanned = reconciliationReport.Scanned,
                    Verified = reconciliationReport.Verified,
                    StillPending = reconciliationReport.StillPending,
                    Failed = reconciliationReport.Failed,
                },
            });
        });

        group.MapGet("/export/{tenantCode}", async (
            string tenantCode,
            IAggregateRepository repository,
            CancellationToken cancellationToken) =>
        {
            var data = new Dictionary<string, object>();
            foreach (var type in ExportRecordTypes)
            {
                try
                {
                    var records = await repository.ListAsync(tenantCode, type, cancellationToken).ConfigureAwait(false);
                    data[type] = records.Select(r => new
                    {
                        r.RecordId,
                        r.Status,
                        r.NaturalKey,
                        r.CreatedAt,
                        r.UpdatedAt,
                        r.Payload,
                    }).ToArray();
                }
                catch
                {
                    // skip types not present
                }
            }

            return Results.Ok(new
            {
                tenantCode,
                exportedAt = DateTimeOffset.UtcNow,
                data,
            });
        });

        return app;
    }
}

public sealed record ReprocessRequest(string TenantCode, string OrderId, string Reason);
