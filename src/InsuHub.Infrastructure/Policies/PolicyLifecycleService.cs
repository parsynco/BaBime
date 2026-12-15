using InsuHub.Application.Auditing;
using InsuHub.Application.Notifications;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Application.Tenancy;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Policies;

/// <summary>
/// FR-POL-006: audited cancellation/endorsement with document regeneration and refund handling.
/// </summary>
public sealed partial class PolicyLifecycleService(
    IPolicyStore policies,
    IPaymentService payments,
    IPolicyDocumentGenerator documentGenerator,
    IPolicyDocumentStore documents,
    IInAppNotificationService notifications,
    ITenantDirectory tenants,
    IAuditLog audit,
    TimeProvider timeProvider,
    ILogger<PolicyLifecycleService> logger) : IPolicyLifecycleService
{
    public async Task<PolicyChangeResult> CancelAsync(
        PolicyChangeCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var policy = await policies
            .FindAsync(command.TenantCode, command.PolicyId, cancellationToken)
            .ConfigureAwait(false);
        if (policy is null)
        {
            return PolicyChangeResult.Fail("POLICY_NOT_FOUND", "بیمه‌نامه یافت نشد.");
        }

        if (policy.Status == InsuHub.Domain.Policies.PolicyStatus.Cancelled)
        {
            return PolicyChangeResult.Ok(policy);
        }

        if (policy.Status == InsuHub.Domain.Policies.PolicyStatus.Expired)
        {
            return PolicyChangeResult.Fail("POLICY_EXPIRED", "بیمه‌نامه منقضی‌شده قابل لغو نیست.");
        }

        var now = timeProvider.GetUtcNow();
        try
        {
            policy.Cancel(command.Reason, now);
        }
        catch (InvalidOperationException ex)
        {
            return PolicyChangeResult.Fail("POLICY_STATE_INVALID", ex.Message);
        }

        await policies.SaveAsync(policy, cancellationToken).ConfigureAwait(false);

        var refund = await payments
            .RefundOrderPaymentAsync(
                command.TenantCode,
                policy.OrderId,
                $"cancel policy {policy.PolicyNumber}: {command.Reason.Trim()}",
                command.ActorId,
                cancellationToken)
            .ConfigureAwait(false);

        await audit.RecordAsync(
            new AuditEntry(
                "policy.cancelled",
                $"بیمه‌نامه {policy.PolicyNumber} توسط {command.ActorName} لغو شد. دلیل: {policy.CancellationReason}",
                TenantCode: command.TenantCode,
                ActorId: command.ActorId,
                EntityType: "policy",
                EntityId: policy.Id.ToString()),
            cancellationToken);

        await RegenerateAsync(policy, command.TenantCode, cancellationToken).ConfigureAwait(false);
        await notifications.PublishAsync(
            command.TenantCode,
            policy.CustomerId,
            NotificationOwnerTypes.Customer,
            "بیمه‌نامه لغو شد",
            $"بیمه‌نامه {policy.PolicyNumber} لغو شد. در صورت واریز وجه، مبلغ به حساب شما بازمی‌گردد.",
            cancellationToken: cancellationToken).ConfigureAwait(false);

        LogCancelled(logger, policy.PolicyNumber, policy.Id);

        return refund.Succeeded
            ? PolicyChangeResult.Ok(policy)
            : new PolicyChangeResult(
                true,
                policy,
                false,
                refund.ErrorCode ?? "PAYMENT_REFUND_FAILED",
                refund.ErrorMessage ?? "بیمه‌نامه لغو شد اما بازگشت وجه انجام نشد.");
    }

    public async Task<PolicyChangeResult> EndorseAsync(
        PolicyEndorsementCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var policy = await policies
            .FindAsync(command.TenantCode, command.PolicyId, cancellationToken)
            .ConfigureAwait(false);
        if (policy is null)
        {
            return PolicyChangeResult.Fail("POLICY_NOT_FOUND", "بیمه‌نامه یافت نشد.");
        }

        var now = timeProvider.GetUtcNow();
        try
        {
            policy.Endorse(command.VehiclePlate, command.OwnerNationalId, now);
        }
        catch (ArgumentException)
        {
            return PolicyChangeResult.Fail("POLICY_NO_CHANGES", "حداقل یکی از اطلاعات پلاک یا مالک باید تغییر کند.");
        }
        catch (InvalidOperationException ex)
        {
            return PolicyChangeResult.Fail("POLICY_STATE_INVALID", ex.Message);
        }

        await policies.SaveAsync(policy, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "policy.endorsed",
                $"بیمه‌نامه {policy.PolicyNumber} توسط {command.ActorName} اصلاح شد (اصلاحیه {policy.EndorsementCount}).",
                TenantCode: command.TenantCode,
                ActorId: command.ActorId,
                EntityType: "policy",
                EntityId: policy.Id.ToString()),
            cancellationToken);

        await RegenerateAsync(policy, command.TenantCode, cancellationToken).ConfigureAwait(false);
        await notifications.PublishAsync(
            command.TenantCode,
            policy.CustomerId,
            NotificationOwnerTypes.Customer,
            "اصلاحیه بیمه‌نامه صادر شد",
            $"اطلاعات بیمه‌نامه {policy.PolicyNumber} اصلاح شد و نسخه جدید سند در دسترس است.",
            cancellationToken: cancellationToken).ConfigureAwait(false);

        LogEndorsed(logger, policy.PolicyNumber, policy.Id, policy.EndorsementCount);
        return PolicyChangeResult.Ok(policy);
    }

    public async Task<PolicyChangeResult> RebuildDocumentAsync(
        string tenantCode,
        Guid policyId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var policy = await policies
            .FindAsync(tenantCode, policyId, cancellationToken)
            .ConfigureAwait(false);
        if (policy is null)
        {
            return PolicyChangeResult.Fail("POLICY_NOT_FOUND", "بیمه‌نامه یافت نشد.");
        }

        await RegenerateAsync(policy, tenantCode, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                "policy.document_rebuilt",
                $"سند بیمه‌نامه {policy.PolicyNumber} بازتولید شد.",
                TenantCode: tenantCode,
                ActorId: actorId,
                EntityType: "policy",
                EntityId: policy.Id.ToString()),
            cancellationToken);
        return PolicyChangeResult.Ok(policy);
    }

    private async Task RegenerateAsync(
        InsuHub.Domain.Policies.Policy policy,
        string tenantCode,
        CancellationToken cancellationToken)
    {
        try
        {
            var tenant = (await tenants.ListAsync(cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(candidate => candidate.Code == tenantCode);
            var displayName = tenant?.Branding.DisplayName ?? "InsuHub";
            var document = await documentGenerator
                .GenerateAsync(policy, displayName, cancellationToken)
                .ConfigureAwait(false);
            await documents.SaveAsync(policy.Id, document, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            LogDocumentFailure(logger, policy.Id, ex);
        }
    }

    [LoggerMessage(EventId = 6100, Level = LogLevel.Information, Message = "Policy {PolicyNumber} ({PolicyId}) cancelled.")]
    private static partial void LogCancelled(ILogger logger, string policyNumber, Guid policyId);

    [LoggerMessage(EventId = 6101, Level = LogLevel.Information, Message = "Policy {PolicyNumber} ({PolicyId}) endorsed, count {Count}.")]
    private static partial void LogEndorsed(ILogger logger, string policyNumber, Guid policyId, int count);

    [LoggerMessage(EventId = 6102, Level = LogLevel.Warning, Message = "Could not regenerate document for policy {PolicyId}.")]
    private static partial void LogDocumentFailure(ILogger logger, Guid policyId, Exception exception);
}
