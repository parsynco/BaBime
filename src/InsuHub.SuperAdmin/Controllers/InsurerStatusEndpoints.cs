using InsuHub.Application.Auditing;
using InsuHub.Application.Policies;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace InsuHub.Web.Api;

public static class InsurerStatusEndpoints
{
    public static IEndpointRouteBuilder MapInsurerStatusEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/insurer-status")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        group.MapGet("/query", async (
            string tenantCode,
            string insurerCode,
            string policyNumber,
            IInsurerPolicyStatusSync sync,
            IPolicyStore policies,
            IAuditLog audit,
            CancellationToken cancellationToken) =>
        {
            var result = await sync.QueryAsync(insurerCode, policyNumber, cancellationToken).ConfigureAwait(false);
            if (result is null)
            {
                return Results.NotFound();
            }

            var code = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
            var policy = string.IsNullOrWhiteSpace(code)
                ? null
                : await policies.FindByNumberAsync(code, insurerCode, policyNumber, cancellationToken).ConfigureAwait(false);

            // FR-POL-007: persist a real insurer status onto the local policy; "unknown" never overwrites.
            var synced = false;
            if (policy is not null)
            {
                synced = policy.ApplyInsurerStatus(result.Status, result.LastCheckedAt);
                if (synced)
                {
                    await policies.SaveAsync(policy, cancellationToken).ConfigureAwait(false);
                }
            }

            if (policy is not null
                && !string.IsNullOrWhiteSpace(result.Status)
                && !string.Equals(result.Status, "unknown", StringComparison.OrdinalIgnoreCase))
            {
                await audit.RecordAsync(
                    new AuditEntry(
                        "policy.insurer_status_synced",
                        $"وضعیت بیمه‌نامه {policyNumber} از شرکت {insurerCode} دریافت شد: {result.Status}",
                        TenantCode: code,
                        EntityType: "policy",
                        EntityId: policy.Id.ToString()),
                    cancellationToken).ConfigureAwait(false);
            }

            return Results.Ok(new
            {
                tenantCode = code,
                insurerCode,
                policyNumber = result.PolicyNumber,
                status = result.Status,
                lastCheckedAt = result.LastCheckedAt,
                matchedPolicyId = policy?.Id,
                localStatus = policy?.Status.ToString(),
                insurerStatus = policy?.InsurerStatus,
                insurerStatusCheckedAt = policy?.InsurerStatusCheckedAt,
                synced,
            });
        });

        return app;
    }
}
