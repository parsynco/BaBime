using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Orders;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Application.Platform;
using InsuHub.Application.Policies;
using InsuHub.Application.Security;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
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
            ClaimsPrincipal user,
            int days = 365,
            CancellationToken cancellationToken = default) =>
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Max(1, days));
            var removed = await retention.PurgeBeforeAsync(cutoff, cancellationToken).ConfigureAwait(false);
            var actorEmail = user.FindFirstValue(ClaimTypes.Email) ?? user.Identity?.Name ?? "platform";
            var actorId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : (Guid?)null;
            await audit.RecordAsync(new AuditEntry(
                "audit.retention.purge",
                $"حذف {removed} رکورد حسابرسی قدیمی‌تر از {cutoff:O}",
                TenantCode: null,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "audit_log"), cancellationToken).ConfigureAwait(false);
            return Results.Ok(new { cutoff, removed });
        });

        group.MapPost("/reprocess", async (
            [FromBody] ReprocessRequest request,
            ClaimsPrincipal user,
            IIssuanceService issuance,
            IPaymentReconciliationService reconciliation,
            IPolicyStore policies,
            IPolicyLifecycleService lifecycle,
            IAuditLog audit,
            CancellationToken cancellationToken) =>
        {
            var tenantCode = (request.TenantCode ?? string.Empty).Trim().ToLowerInvariant();
            var actorEmail = user.FindFirstValue(ClaimTypes.Email) ?? user.Identity?.Name ?? "platform";
            var actorId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : Guid.Empty;

            // FR-ADM-011: a request may target a policy directly (rebuild-only) or an order.
            Guid? policyId = request.PolicyId;
            if (policyId is null && request.RebuildDocument && !string.IsNullOrWhiteSpace(request.OrderId))
            {
                var orderPolicy = await policies
                    .FindByOrderAsync(tenantCode, request.OrderId.Trim(), cancellationToken)
                    .ConfigureAwait(false);
                policyId = orderPolicy?.Id;
            }

            string? issuanceOutcome = null;
            if (policyId is null && !string.IsNullOrWhiteSpace(request.OrderId))
            {
                var issuanceResult = await issuance.TryIssueAsync(tenantCode, request.OrderId.Trim(), cancellationToken).ConfigureAwait(false);
                issuanceOutcome = issuanceResult.Outcome.ToString();
                policyId = issuanceResult.Policy?.Id;
            }

            var reconciliationReport = await reconciliation.ReconcileAsync(tenantCode, cancellationToken).ConfigureAwait(false);

            string? documentRebuilt = null;
            if (request.RebuildDocument && policyId is { } targetPolicyId)
            {
                var rebuild = await lifecycle.RebuildDocumentAsync(tenantCode, targetPolicyId, actorId, cancellationToken).ConfigureAwait(false);
                documentRebuilt = rebuild.Succeeded ? "rebuilt" : rebuild.ErrorCode;
            }
            else if (request.RebuildDocument)
            {
                documentRebuilt = "policy_not_found";
            }

            await audit.RecordAsync(new AuditEntry(
                "maintenance.reprocess",
                $"پرونده {request.OrderId ?? policyId?.ToString() ?? "policy"} بازپردازش شد. صدور: {issuanceOutcome ?? "skipped"}; تسویه: {reconciliationReport.Verified} تأیید شد. دلیل: {request.Reason}",
                TenantCode: tenantCode,
                ActorId: actorId == Guid.Empty ? null : actorId,
                ActorEmail: actorEmail,
                EntityType: "order",
                EntityId: request.OrderId), cancellationToken).ConfigureAwait(false);

            return Results.Ok(new
            {
                orderId = request.OrderId,
                policyId,
                issuanceOutcome,
                documentRebuilt,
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
            bool? encrypted,
            ClaimsPrincipal user,
            IAggregateRepository repository,
            IEncryptionService encryption,
            ITenantExportStore exports,
            ITenantExportLinkService links,
            IAuditLog audit,
            CancellationToken cancellationToken) =>
        {
            var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
            var actorEmail = user.FindFirstValue(ClaimTypes.Email) ?? user.Identity?.Name ?? "platform";
            var actorId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : (Guid?)null;

            var data = new Dictionary<string, object>();
            foreach (var type in ExportRecordTypes)
            {
                try
                {
                    var records = await repository.ListAsync(code, type, cancellationToken).ConfigureAwait(false);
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

            var exportedAt = DateTimeOffset.UtcNow;
            if (encrypted == true)
            {
                // FR-ADM-012: encrypted file content + short-lived signed link.
                var payload = JsonSerializer.Serialize(new { tenantCode = code, exportedAt, data });
                var content = Encoding.UTF8.GetBytes(encryption.Encrypt(payload));
                var export = new TenantExport(
                    Guid.NewGuid(),
                    code,
                    $"tenant-export-{code}-{exportedAt:yyyyMMddHHmmss}.json.enc",
                    content,
                    exportedAt,
                    exportedAt.AddMinutes(15),
                    actorEmail);
                await exports.SaveAsync(export, cancellationToken).ConfigureAwait(false);

                await audit.RecordAsync(new AuditEntry(
                    "maintenance.export",
                    $"خروجی رمزنگاری‌شده کارگزاری {code} آماده شد.",
                    TenantCode: code,
                    ActorId: actorId,
                    ActorEmail: actorEmail,
                    EntityType: "tenant_export",
                    EntityId: export.Id.ToString()), cancellationToken).ConfigureAwait(false);

                return Results.Ok(new
                {
                    tenantCode = code,
                    exportedAt,
                    expiresAt = export.ExpiresAt,
                    encrypted = true,
                    fileName = export.FileName,
                    exportId = export.Id,
                    downloadUrl = links.BuildPath(export.Id, code),
                    contentBase64 = Convert.ToBase64String(content),
                });
            }

            await audit.RecordAsync(new AuditEntry(
                "maintenance.export",
                $"خروجی داده کارگزاری {code} صادر شد.",
                TenantCode: code,
                ActorId: actorId,
                ActorEmail: actorEmail,
                EntityType: "tenant_export"), cancellationToken).ConfigureAwait(false);

            return Results.Ok(new
            {
                tenantCode = code,
                exportedAt,
                data,
            });
        });

        group.MapGet("/export-download/{exportId:guid}", async (
            Guid exportId,
            string tenantCode,
            string token,
            ITenantExportStore exports,
            ITenantExportLinkService links,
            CancellationToken cancellationToken) =>
        {
            var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
            if (!links.TryValidate(exportId, code, token))
            {
                return Results.NotFound();
            }

            var export = await exports.FindAsync(exportId, cancellationToken).ConfigureAwait(false);
            if (export is null
                || !string.Equals(export.TenantCode, code, StringComparison.Ordinal)
                || export.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                return Results.NotFound();
            }

            return Results.File(export.Content, "application/octet-stream", export.FileName);
        });

        return app;
    }
}

public sealed record ReprocessRequest(string TenantCode, string? OrderId, string Reason, bool RebuildDocument = false, Guid? PolicyId = null);
