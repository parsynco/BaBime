using Babimeh.Application.Auditing;
using Babimeh.Application.Billing;
using Babimeh.Application.Identity;
using Babimeh.Application.Inquiries;
using Babimeh.Application.Notifications;
using Babimeh.Application.Orders;
using Babimeh.Application.Policies;
using Babimeh.Application.Tenancy;
using Babimeh.Domain.Inquiries;
using Babimeh.Domain.Orders;
using Babimeh.Domain.Policies;
using Babimeh.Domain.Pricing;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.Policies;

/// <summary>
///. (FR-POL-001): PROCEED
/// verified adapter.
/// pending_review (S7).
/// </summary>
public sealed partial class IssuanceService(
    IOrderStore orders,
    IInquiryStore inquiries,
    IPolicyStore policies,
    IEnumerable<IPolicyIssuer> issuers,
    IPolicyDocumentGenerator documentGenerator,
    IPolicyDocumentStore documents,
    IDocumentTokenService tokens,
    IPolicyNotificationSender notifications,
    IPolicyEmailNotifier emailNotifier,
    IInAppNotificationService inAppNotifications,
    ICustomerProfileDirectory customers,
    ITenantDirectory tenants,
    IAuditLog audit,
    IConsumptionCounter consumption,
    PolicyOptions options,
    TimeProvider timeProvider,
    ILogger<IssuanceService> logger) : IIssuanceService
{
    public async Task<IssuanceResult> TryIssueAsync(
        string tenantCode,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken);
        if (order is null)
        {
            return new IssuanceResult(IssuanceOutcome.OrderNotFound, null, "ORDER_NOT_FOUND", "سفارش یافت نشد.");
        }

        var existing = await policies.FindByOrderAsync(tenantCode, orderId, cancellationToken);
        if (existing is not null)
        {
            return new IssuanceResult(IssuanceOutcome.AlreadyIssued, existing, null, null);
        }

        if (order.Status != OrderStatus.Paid)
        {
            return new IssuanceResult(
                IssuanceOutcome.NotPaid, null, "ORDER_NOT_PAID", "صدور فقط برای سفارش پرداخت‌شده ممکن است.");
        }

        var now = timeProvider.GetUtcNow();
        var inquiry = await inquiries.FindAsync(tenantCode, order.InquiryId, cancellationToken);

        var blocker = CheckAutoIssuanceConditions(order, inquiry, now);
        if (blocker is not null)
        {
            order.RequireReview(now, blocker.Value.Code);
            await orders.SaveAsync(order, cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "policy.review_required",
                    $"سفارش {order.OrderNo} برای بررسی کارشناس ارجاع شد ({blocker.Value.Code}).",
                    TenantCode: tenantCode,
                    EntityType: "order",
                    EntityId: order.Id.ToString()),
                cancellationToken);

            LogReviewRequired(logger, order.OrderNo, blocker.Value.Code);
            return new IssuanceResult(IssuanceOutcome.PendingReview, null, blocker.Value.Code, blocker.Value.Message);
        }

        order.StartIssuing(now);
        await orders.SaveAsync(order, cancellationToken);
        var issued = await RunAdapterAsync(
            order, inquiry, tenantCode, now, order.CustomerId, "integration", cancellationToken);
        if (issued.Outcome == IssuanceOutcome.Issued)
        {
            await TryIssueAdditionalPolicyAsync(order, inquiry, tenantCode, now, order.CustomerId, "integration", cancellationToken)
                .ConfigureAwait(false);
        }

        return issued;
    }

    public async Task<IssuanceResult> IssueManuallyAsync(
        string tenantCode,
        Guid orderId,
        string policyNumber,
        string? trackingCode,
        Guid staffUserId,
        string staffName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(staffName);

        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken);
        if (order is null)
        {
            return new IssuanceResult(IssuanceOutcome.OrderNotFound, null, "ORDER_NOT_FOUND", "سفارش یافت نشد.");
        }

        var existing = await policies.FindByOrderAsync(tenantCode, orderId, cancellationToken);
        if (existing is not null)
        {
            return new IssuanceResult(IssuanceOutcome.AlreadyIssued, existing, null, null);
        }

        if (order.Status != OrderStatus.PendingReview)
        {
            return new IssuanceResult(
                IssuanceOutcome.NotPaid,
                null,
                "ORDER_NOT_IN_REVIEW",
                "صدور دستی فقط برای پرونده در صف بررسی ممکن است.");
        }

        var normalizedNumber = policyNumber.Trim();
        if (await policies.FindByNumberAsync(tenantCode, order.CompanyCode, normalizedNumber, cancellationToken) is not null)
        {
            return new IssuanceResult(
                IssuanceOutcome.PendingReview,
                null,
                "POLICY_NUMBER_TAKEN",
                "این شماره بیمه‌نامه قبلاً برای همین شرکت ثبت شده است.");
        }

        var now = timeProvider.GetUtcNow();
        var inquiry = await inquiries.FindAsync(tenantCode, order.InquiryId, cancellationToken);

        order.StartIssuing(now, "staff");
        await orders.SaveAsync(order, cancellationToken);
        var issued = await PersistIssuedPolicyAsync(
            order,
            inquiry,
            tenantCode,
            now,
            normalizedNumber,
            string.IsNullOrWhiteSpace(trackingCode) ? null : trackingCode.Trim(),
            IssueMode.Manual,
            staffUserId,
            "staff",
            "policy.issued_manually",
            $"بیمه‌نامه {normalizedNumber} توسط {staffName} برای سفارش {order.OrderNo} دستی ثبت شد.",
            options.ProductCode,
            order.TotalAmount - order.AdditionalAmount,
            cancellationToken);
        if (issued.Outcome == IssuanceOutcome.Issued)
        {
            await TryIssueAdditionalPolicyAsync(order, inquiry, tenantCode, now, staffUserId, "staff", cancellationToken)
                .ConfigureAwait(false);
        }

        return issued;
    }

    public async Task<IssuanceResult> IssueViaAdapterAsync(
        string tenantCode,
        Guid orderId,
        Guid staffUserId,
        string staffName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(staffName);

        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken);
        if (order is null)
        {
            return new IssuanceResult(IssuanceOutcome.OrderNotFound, null, "ORDER_NOT_FOUND", "سفارش یافت نشد.");
        }

        var existing = await policies.FindByOrderAsync(tenantCode, orderId, cancellationToken);
        if (existing is not null)
        {
            return new IssuanceResult(IssuanceOutcome.AlreadyIssued, existing, null, null);
        }

        if (order.Status != OrderStatus.PendingReview)
        {
            return new IssuanceResult(
                IssuanceOutcome.NotPaid,
                null,
                "ORDER_NOT_IN_REVIEW",
                "صدور از صف بررسی فقط برای پرونده در انتظار بررسی ممکن است.");
        }

        var issuer = issuers.FirstOrDefault(i =>
            string.Equals(i.CompanyCode, order.CompanyCode, StringComparison.OrdinalIgnoreCase));
        if (issuer is null)
        {
            return new IssuanceResult(
                IssuanceOutcome.PendingReview,
                null,
                "ISSUER_UNAVAILABLE",
                "adapter صدور این شرکت در دسترس نیست؛ شماره بیمه‌نامه را دستی ثبت کنید.");
        }

        var now = timeProvider.GetUtcNow();
        var inquiry = await inquiries.FindAsync(tenantCode, order.InquiryId, cancellationToken);
        order.StartIssuing(now, "staff");
        await orders.SaveAsync(order, cancellationToken);
        var issued = await RunAdapterAsync(order, inquiry, tenantCode, now, staffUserId, "staff", cancellationToken);
        if (issued.Outcome == IssuanceOutcome.Issued)
        {
            await TryIssueAdditionalPolicyAsync(order, inquiry, tenantCode, now, staffUserId, "staff", cancellationToken)
                .ConfigureAwait(false);
        }

        return issued;
    }

    /// <summary> adapter →.</summary>
    private async Task<IssuanceResult> RunAdapterAsync(
        Order order,
        Inquiry? inquiry,
        string tenantCode,
        DateTimeOffset now,
        Guid actorId,
        string actorType,
        CancellationToken cancellationToken)
    {
        var issuer = issuers.FirstOrDefault(i =>
            string.Equals(i.CompanyCode, order.CompanyCode, StringComparison.OrdinalIgnoreCase));

        if (issuer is null)
        {
            order.RequireReview(now, "ISSUER_UNAVAILABLE");
            await orders.SaveAsync(order, cancellationToken);
            LogReviewRequired(logger, order.OrderNo, "ISSUER_UNAVAILABLE");
            return new IssuanceResult(
                IssuanceOutcome.PendingReview, null, "ISSUER_UNAVAILABLE", "adapter صدور این شرکت در دسترس نیست.");
        }

        var startsAt = DateOnly.FromDateTime(now.UtcDateTime);
        var issueResult = await issuer.IssueAsync(
            new PolicyIssuanceRequest(
                tenantCode,
                order.Id,
                order.CompanyCode,
                order.CompanyName,
                order.TotalAmount - order.AdditionalAmount,
                options.ProductCode,
                startsAt,
                startsAt.AddMonths(options.CoverageMonths)),
            cancellationToken);

        if (!issueResult.Succeeded || string.IsNullOrWhiteSpace(issueResult.PolicyNumber))
        {
            order.RequireReview(now, issueResult.ErrorCode ?? "ISSUER_FAILED");
            await orders.SaveAsync(order, cancellationToken);
            LogIssuerFailure(logger, order.OrderNo, issueResult.ErrorCode);
            return new IssuanceResult(
                IssuanceOutcome.PendingReview,
                null,
                issueResult.ErrorCode ?? "ISSUER_FAILED",
                issueResult.ErrorMessage ?? "صدور در شرکت بیمه انجام نشد.");
        }

        return await PersistIssuedPolicyAsync(
            order,
            inquiry,
            tenantCode,
            now,
            issueResult.PolicyNumber,
            issueResult.TrackingCode,
            IssueMode.Auto,
            actorId,
            actorType,
            "policy.issued",
            $"بیمه‌نامه {issueResult.PolicyNumber} برای سفارش {order.OrderNo} صادر شد.",
            options.ProductCode,
            order.TotalAmount - order.AdditionalAmount,
            cancellationToken);
    }

    /// <summary>FR-QUOTE-005/FR-PAY-006: issues the body-liability policy of a combined order.</summary>
    private async Task TryIssueAdditionalPolicyAsync(
        Order order,
        Inquiry? inquiry,
        string tenantCode,
        DateTimeOffset now,
        Guid actorId,
        string actorType,
        CancellationToken cancellationToken)
    {
        if (order.AdditionalQuoteId is null || order.AdditionalPolicyId is not null)
        {
            return;
        }

        var issuer = issuers.FirstOrDefault(i =>
            string.Equals(i.CompanyCode, order.CompanyCode, StringComparison.OrdinalIgnoreCase));
        if (issuer is null)
        {
            await RecordAdditionalFailureAsync(order, tenantCode, now, "ISSUER_UNAVAILABLE", cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var startsAt = DateOnly.FromDateTime(now.UtcDateTime);
        var result = await issuer.IssueAsync(
            new PolicyIssuanceRequest(
                tenantCode,
                order.Id,
                order.CompanyCode,
                order.CompanyName,
                order.AdditionalAmount,
                InsuranceProducts.Body,
                startsAt,
                startsAt.AddMonths(options.CoverageMonths)),
            cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded || string.IsNullOrWhiteSpace(result.PolicyNumber))
        {
            await RecordAdditionalFailureAsync(
                order,
                tenantCode,
                now,
                result.ErrorCode ?? "ISSUER_FAILED",
                cancellationToken).ConfigureAwait(false);
            return;
        }

        await PersistIssuedPolicyAsync(
            order,
            inquiry,
            tenantCode,
            now,
            result.PolicyNumber,
            result.TrackingCode,
            IssueMode.Auto,
            actorId,
            actorType,
            "policy.body_issued",
            $"بیمه‌نامه بدنه {result.PolicyNumber} برای سفارش {order.OrderNo} صادر شد.",
            InsuranceProducts.Body,
            order.AdditionalAmount,
            cancellationToken,
            additional: true).ConfigureAwait(false);
    }

    private async Task RecordAdditionalFailureAsync(
        Order order,
        string tenantCode,
        DateTimeOffset now,
        string code,
        CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry(
                "policy.body_issue_failed",
                $"صدور بیمه‌نامه بدنه سفارش {order.OrderNo} انجام نشد ({code})؛ نیاز به پیگیری کارشناس دارد.",
                TenantCode: tenantCode,
                EntityType: "order",
                EntityId: order.Id.ToString()),
            cancellationToken).ConfigureAwait(false);
        LogIssuerFailure(logger, order.OrderNo, code);
    }

    private async Task<IssuanceResult> PersistIssuedPolicyAsync(
        Order order,
        Inquiry? inquiry,
        string tenantCode,
        DateTimeOffset now,
        string policyNumber,
        string? trackingCode,
        IssueMode issueMode,
        Guid actorId,
        string actorType,
        string auditAction,
        string auditMessage,
        string productCode,
        long amount,
        CancellationToken cancellationToken,
        bool additional = false)
    {
        var startsAt = DateOnly.FromDateTime(now.UtcDateTime);
        var policy = new Policy(
            Guid.NewGuid(),
            tenantCode,
            order.Id,
            order.CustomerId,
            order.CompanyCode,
            order.CompanyName,
            policyNumber,
            trackingCode,
            productCode,
            startsAt,
            startsAt.AddMonths(options.CoverageMonths),
            now,
            issueMode,
            inquiry?.Input.Plate,
            inquiry?.Input.OwnerNationalId,
            amount);

        try
        {
            await policies.AddAsync(policy, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // per (FR-POL-005) —.
            order.RequireReview(now, "POLICY_NUMBER_TAKEN");
            await orders.SaveAsync(order, cancellationToken);
            LogReviewRequired(logger, order.OrderNo, "POLICY_NUMBER_TAKEN");
            return new IssuanceResult(
                IssuanceOutcome.PendingReview, null, "POLICY_NUMBER_TAKEN", "این شماره بیمه‌نامه قبلاً ثبت شده است.");
        }

        var tenant = await tenants.FindByCodeAsync(tenantCode, cancellationToken);
        var document = await documentGenerator.GenerateAsync(
            policy, tenant?.Branding.DisplayName ?? order.CompanyName, cancellationToken);
        await documents.SaveAsync(policy.Id, document, cancellationToken);

        if (additional)
        {
            order.MarkAdditionalPolicyIssued(policy.Id, now, actorType);
        }
        else
        {
            order.MarkIssued(policy.Id, now, actorType);
        }

        await orders.SaveAsync(order, cancellationToken);

        if (inquiry is not null)
        {
            var documentPath = BuildDocumentPath(policy);
            await notifications.SendPolicyIssuedAsync(
                inquiry.Input.Mobile, policy.PolicyNumber, documentPath, cancellationToken);
            await consumption.RecordAsync(tenantCode, ConsumptionKinds.Sms, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            var customer = await customers
                .FindByPhoneAsync(tenantCode, inquiry.Input.Mobile, cancellationToken)
                .ConfigureAwait(false);

            if (!string.IsNullOrWhiteSpace(customer?.Email))
            {
                await emailNotifier.SendPolicyIssuedAsync(
                    customer.Email,
                    customer.DisplayName ?? "مشتری",
                    policy.PolicyNumber,
                    policy.TrackingCode,
                    documentPath,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        await inAppNotifications.PublishAsync(
            tenantCode,
            order.CustomerId,
            NotificationOwnerTypes.Customer,
            "بیمه‌نامه شما صادر شد",
            $"بیمه‌نامه {policy.PolicyNumber} برای سفارش {order.OrderNo} صادر شد.",
            $"/me/policies/{policy.Id}",
            cancellationToken).ConfigureAwait(false);

        await audit.RecordAsync(
            new AuditEntry(
                auditAction,
                auditMessage,
                TenantCode: tenantCode,
                ActorId: actorId,
                EntityType: "policy",
                EntityId: policy.Id.ToString()),
            cancellationToken);

        LogIssued(logger, policy.PolicyNumber, order.OrderNo);
        return new IssuanceResult(IssuanceOutcome.Issued, policy, null, null);
    }

    public async Task<Policy?> GetAsync(
        string tenantCode,
        Guid customerId,
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        var policy = await policies.FindAsync(tenantCode, policyId, cancellationToken);
        return policy is null || policy.CustomerId != customerId ? null : policy;
    }

    public Task<IReadOnlyList<Policy>> ListAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        policies.ListForCustomerAsync(tenantCode, customerId, cancellationToken);

    public async Task<PolicyDocument?> GetDocumentAsync(
        string tenantCode,
        Guid customerId,
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        var policy = await GetAsync(tenantCode, customerId, policyId, cancellationToken);
        return policy is null ? null : await documents.GetAsync(policy.Id, cancellationToken);
    }

    public string BuildDocumentPath(Policy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return $"/api/v1/policies/{policy.Id}/document?token={Uri.EscapeDataString(tokens.Issue(policy.Id))}";
    }

    private (string Code, string Message)? CheckAutoIssuanceConditions(
        Order order,
        Inquiry? inquiry,
        DateTimeOffset now)
    {
        if (inquiry is null || inquiry.Decision is not { } decision)
        {
            return ("VERIFICATION_MISSING", "نتیجه استعلام برای این سفارش موجود نیست.");
        }

        if (decision.Outcome != InquiryDecisionOutcome.Approved)
        {
            return ("VERIFICATION_NOT_PROCEED", "نتیجه استعلام اجازه صدور خودکار نمی‌دهد.");
        }

        if (inquiry.Status != InquiryStatus.Completed || inquiry.CompletedAt is null)
        {
            return ("VERIFICATION_NOT_COMPLETED", "استعلام تکمیل نشده است.");
        }

        if (now - inquiry.CompletedAt.Value > options.VerificationValidity)
        {
            return ("VERIFICATION_EXPIRED", "اعتبار نتیجه استعلام برای صدور به پایان رسیده است.");
        }

        var unhealthy = inquiry.Services.FirstOrDefault(s => s.State != VerificationServiceState.Success);
        if (unhealthy is not null)
        {
            return ("VERIFICATION_SERVICE_UNHEALTHY", $"سرویس {unhealthy.Kind} سالم نیست.");
        }

        if (order.PaymentId is null || order.PaidAt is null)
        {
            return ("PAYMENT_NOT_VERIFIED", "پرداخت سفارش تأیید نشده است.");
        }

        // (S8) (/ provider)
        //.
        return null;
    }

    [LoggerMessage(EventId = 5021, Level = LogLevel.Information,
        Message = "Order {OrderNo} routed to pending_review ({ReasonCode}).")]
    private static partial void LogReviewRequired(ILogger logger, long orderNo, string reasonCode);

    [LoggerMessage(EventId = 5022, Level = LogLevel.Warning,
        Message = "Issuer failed for order {OrderNo} ({ErrorCode}).")]
    private static partial void LogIssuerFailure(ILogger logger, long orderNo, string? errorCode);

    [LoggerMessage(EventId = 5023, Level = LogLevel.Information,
        Message = "Policy {PolicyNumber} issued for order {OrderNo}.")]
    private static partial void LogIssued(ILogger logger, string policyNumber, long orderNo);
}
