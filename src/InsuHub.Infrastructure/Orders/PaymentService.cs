using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Notifications;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Domain.Orders;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Orders;

/// <summary>
/// Idempotency-Key (FR-PAY-001) callback
/// (FR-PAY-002) (FR-PAY-007). callback
/// « authority».
/// </summary>
public sealed partial class PaymentService(
    IOrderStore orders,
    IPaymentStore payments,
    IPaymentGateway gateway,
    IIssuanceService issuance,
    ICustomerNotificationService customerNotifications,
    IAuditLog audit,
    IInstallmentService installments,
    OrderOptions options,
    TimeProvider timeProvider,
    ILogger<PaymentService> logger) : IPaymentService
{
    public async Task<PaymentInitiationResult> InitiateAsync(
        string tenantCode,
        Guid customerId,
        string orderId,
        string idempotencyKey,
        Guid? installmentPlanId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return PaymentInitiationResult.Fail(
                OrderFailure.PaymentNotFound, "PAYMENT_IDEMPOTENCY_KEY_REQUIRED", "هدر Idempotency-Key الزامی است.");
        }

        var order = await orders.FindAsync(tenantCode, orderId, cancellationToken);
        if (order is null || order.CustomerId != customerId)
        {
            return PaymentInitiationResult.Fail(OrderFailure.OrderNotFound, "ORDER_NOT_FOUND", "سفارش یافت نشد.");
        }

        var now = timeProvider.GetUtcNow();

        var replay = await payments.FindByIdempotencyKeyAsync(tenantCode, idempotencyKey, cancellationToken);
        if (replay is not null)
        {
            // →.
            //.
            return replay.OrderId == order.Id
                ? PaymentInitiationResult.Ok(replay, order, RedirectFor(replay))
                : PaymentInitiationResult.Fail(
                    OrderFailure.OrderNotPayable,
                    "PAYMENT_IDEMPOTENCY_KEY_REUSED",
                    "این کلید ایدمپوتنسی برای سفارش دیگری استفاده شده است.");
        }

        if (order.StatusCode == "paid")
        {
            return PaymentInitiationResult.Fail(
                OrderFailure.PaymentAlreadySettled, "ORDER_ALREADY_PAID", "این سفارش قبلاً پرداخت شده است.");
        }

        if (order.StatusCode != "pending_payment")
        {
            return PaymentInitiationResult.Fail(
                OrderFailure.OrderNotPayable, "ORDER_STATE_INVALID", "این سفارش در وضعیت قابل پرداخت نیست.");
        }

        if (!order.IsPaymentWindowOpen(now))
        {
            return PaymentInitiationResult.Fail(
                OrderFailure.PaymentDeadlinePassed, "ORDER_PAYMENT_EXPIRED", "مهلت پرداخت این سفارش به پایان رسیده است.");
        }

        var attempts = await payments.ListForOrderAsync(tenantCode, orderId, cancellationToken);
        var recentAttempts = attempts.Count(p => now - p.CreatedAt <= options.PaymentAttemptWindow);
        if (recentAttempts >= options.MaxPaymentAttempts)
        {
            return PaymentInitiationResult.Fail(
                OrderFailure.PaymentAttemptLimit, "PAYMENT_ATTEMPT_LIMIT", "تعداد تلاش پرداخت زیاد است؛ چند دقیقه بعد دوباره تلاش کنید.");
        }

        var payment = new Payment(
            Guid.NewGuid(),
            tenantCode,
            order.Id,
            gateway.Name,
            order.TotalAmount,
            idempotencyKey,
            now);

        var gatewayResult = await gateway.RequestAsync(
            new GatewayPaymentRequest(
                payment.Id,
                tenantCode,
                order.TotalAmount,
                $"سفارش {order.OrderNo} — {order.CompanyName}",
                $"/api/v1/payments/callback/{gateway.Name}"),
            cancellationToken);

        if (!gatewayResult.Succeeded || gatewayResult.Authority is null || gatewayResult.RedirectUrl is null)
        {
            payment.MarkFailed(gatewayResult.ErrorCode ?? "GATEWAY_UNAVAILABLE");
            await payments.AddAsync(payment, cancellationToken);
            LogGatewayFailure(logger, order.Id, gatewayResult.ErrorCode);
            return PaymentInitiationResult.Fail(
                OrderFailure.GatewayUnavailable,
                "INTEGRATION_UNAVAILABLE",
                gatewayResult.ErrorMessage ?? "درگاه پرداخت در دسترس نیست.");
        }

        payment.MarkRedirected(gatewayResult.Authority);
        await payments.AddAsync(payment, cancellationToken);

        if (installmentPlanId is { } planId)
        {
            try
            {
                await installments.CreateScheduleAsync(
                    tenantCode,
                    planId,
                    order.Id,
                    order.TotalAmount,
                    now,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogInstallmentScheduleFailure(logger, order.Id, ex);
            }
        }

        await audit.RecordAsync(
            new AuditEntry(
                "payment.initiated",
                $"پرداخت {payment.Amount} ریالی برای سفارش {order.OrderNo} آغاز شد.",
                TenantCode: tenantCode,
                ActorId: customerId,
                EntityType: "payment",
                EntityId: payment.Id.ToString()),
            cancellationToken);

        return PaymentInitiationResult.Ok(payment, order, gatewayResult.RedirectUrl);
    }

    public async Task<PaymentCallbackResult> HandleCallbackAsync(
        PaymentCallbackCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var payment = await payments.FindByAuthorityAsync(command.Authority, cancellationToken);
        if (payment is null || !string.Equals(payment.Gateway, command.Gateway, StringComparison.OrdinalIgnoreCase))
        {
            return PaymentCallbackResult.Fail(OrderFailure.PaymentNotFound, "PAYMENT_NOT_FOUND", "تراکنش یافت نشد.");
        }

        // callback:.
        if (payment.Status == PaymentStatus.Verified)
        {
            var existingOrder = await orders.FindAsync(payment.TenantCode, payment.OrderId, cancellationToken);
            return existingOrder is null
                ? PaymentCallbackResult.Fail(OrderFailure.OrderNotFound, "ORDER_NOT_FOUND", "سفارش یافت نشد.")
                : PaymentCallbackResult.Ok(payment, existingOrder);
        }

        var now = timeProvider.GetUtcNow();
        var order = await orders.FindAsync(payment.TenantCode, payment.OrderId, cancellationToken);
        if (order is null)
        {
            return PaymentCallbackResult.Fail(OrderFailure.OrderNotFound, "ORDER_NOT_FOUND", "سفارش یافت نشد.");
        }

        if (!string.Equals(command.Status, "OK", StringComparison.OrdinalIgnoreCase))
        {
            payment.MarkFailed("PAYMENT_REJECTED");
            await payments.SaveAsync(payment, cancellationToken);
            return PaymentCallbackResult.Fail(
                OrderFailure.PaymentVerificationFailed, "PAYMENT_FAILED", "پرداخت ناموفق بود.");
        }

        if (!order.IsPaymentWindowOpen(now))
        {
            payment.MarkFailed("PAYMENT_WINDOW_EXPIRED");
            await payments.SaveAsync(payment, cancellationToken);
            return PaymentCallbackResult.Fail(
                OrderFailure.PaymentDeadlinePassed, "ORDER_PAYMENT_EXPIRED", "مهلت پرداخت این سفارش به پایان رسیده است.");
        }

        var verification = await gateway.VerifyAsync(command.Authority, payment.Amount, cancellationToken);
        if (!verification.Succeeded)
        {
            payment.MarkFailed(verification.ErrorCode ?? "PAYMENT_VERIFY_FAILED");
            await payments.SaveAsync(payment, cancellationToken);
            LogVerificationFailure(logger, payment.Id, verification.ErrorCode);
            return PaymentCallbackResult.Fail(
                OrderFailure.PaymentVerificationFailed,
                "PAYMENT_FAILED",
                verification.ErrorMessage ?? "تأیید پرداخت انجام نشد.");
        }

        payment.MarkVerified(verification.ReferenceId ?? command.Authority, payment.Amount, now);
        order.MarkPaid(payment.Id, now);

        // Persist the verified payment and paid order before issuance reads them back.
        await payments.SaveAsync(payment, cancellationToken);
        await orders.SaveAsync(order, cancellationToken);

        //..
        var issuanceResult = await issuance.TryIssueAsync(payment.TenantCode, order.Id, cancellationToken);
        LogIssuanceOutcome(logger, order.Id, issuanceResult.Outcome.ToString(), issuanceResult.ReasonCode);

        await audit.RecordAsync(
            new AuditEntry(
                "payment.verified",
                $"پرداخت سفارش {order.OrderNo} تأیید شد؛ شماره پیگیری {payment.ReferenceId}.",
                TenantCode: payment.TenantCode,
                ActorId: order.CustomerId,
                EntityType: "payment",
                EntityId: payment.Id.ToString()),
            cancellationToken);

        try
        {
            await customerNotifications.NotifyAsync(
                new CustomerNotification(
                    order.TenantCode,
                    order.CustomerId,
                    "پرداخت موفق",
                    $"پرداخت سفارش {order.OrderNo} به مبلغ {payment.Amount:N0} ریال با موفقیت تأیید شد.",
                    EmailSubject: $"تأیید پرداخت سفارش {order.OrderNo}"),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogNotificationFailure(logger, order.Id, ex);
        }

        return PaymentCallbackResult.Ok(payment, order);
    }

    public async Task<PaymentRefundResult> RefundOrderPaymentAsync(
        string tenantCode,
        string orderId,
        string reason,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        var candidates = await payments.ListForOrderAsync(tenantCode, orderId, cancellationToken);
        var payment = candidates.FirstOrDefault(p => p.Status == PaymentStatus.Verified)
            ?? candidates.FirstOrDefault(p => p.Status == PaymentStatus.Refunded);

        if (payment is null)
        {
            return PaymentRefundResult.Ok(payment: null);
        }

        if (payment.Status == PaymentStatus.Refunded)
        {
            return PaymentRefundResult.Ok(payment);
        }

        if (string.IsNullOrWhiteSpace(payment.Authority))
        {
            return PaymentRefundResult.Fail(
                "PAYMENT_REFUND_FAILED",
                "شناسه مرجع درگاه برای بازگشت وجه در دسترس نیست.",
                payment);
        }

        var result = await gateway.RefundAsync(payment.Authority, payment.Amount, cancellationToken);
        if (!result.Succeeded || string.IsNullOrWhiteSpace(result.RefundReferenceId))
        {
            LogRefundFailure(logger, payment.Id, orderId, result.ErrorCode);
            return PaymentRefundResult.Fail(
                result.ErrorCode ?? "PAYMENT_REFUND_FAILED",
                result.ErrorMessage ?? "بازگشت وجه انجام نشد.",
                payment);
        }

        var now = timeProvider.GetUtcNow();
        payment.MarkRefunded(result.RefundReferenceId, now);
        await payments.SaveAsync(payment, cancellationToken);

        await audit.RecordAsync(
            new AuditEntry(
                "payment.refunded",
                $"پرداخت سفارش بازگشت داده شد ({reason}). شماره مرجع بازگشت: {result.RefundReferenceId}.",
                TenantCode: tenantCode,
                ActorId: actorId,
                EntityType: "payment",
                EntityId: payment.Id.ToString()),
            cancellationToken);

        LogRefunded(logger, payment.Id, orderId, result.RefundReferenceId);
        return PaymentRefundResult.Ok(payment);
    }

    public async Task<PaymentRefundResult> RegisterOfflineAsync(
        RegisterOfflinePaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantCode = (command.TenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var order = await orders.FindAsync(tenantCode, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return PaymentRefundResult.Fail("ORDER_NOT_FOUND", "سفارش یافت نشد.");
        }

        var now = timeProvider.GetUtcNow();
        var payment = new Payment(
            Guid.NewGuid(),
            tenantCode,
            order.Id,
            "offline",
            command.Amount,
            Guid.NewGuid().ToString("N"),
            now);
        payment.RegisterOffline(
            command.TrackingCode,
            command.Leg,
            command.SourceOwnerType,
            command.SourceCardNumber,
            command.SourceAccountNumber,
            command.SourceBankName,
            command.SellerId,
            command.SellerNameSnapshot,
            command.SellerPhoneSnapshot,
            command.SellerEmailSnapshot,
            command.ReceiptFileUrl);

        await payments.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        order.SetStatusCode("awaiting_accountant_approval");
        await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);

        await audit.RecordAsync(
            new AuditEntry(
                "payment.registered_offline",
                $"پرداخت آفلاین {payment.Amount} ریالی برای سفارش {order.OrderNo} ثبت شد.",
                TenantCode: tenantCode,
                ActorId: command.SellerId,
                EntityType: "payment",
                EntityId: payment.Id.ToString()),
            cancellationToken).ConfigureAwait(false);

        return PaymentRefundResult.Ok(payment);
    }

    public async Task<Payment?> GetAsync(
        string tenantCode,
        Guid customerId,
        Guid paymentId,
        CancellationToken cancellationToken = default)
    {
        var payment = await payments.FindAsync(tenantCode, paymentId, cancellationToken);
        if (payment is null)
        {
            return null;
        }

        var order = await orders.FindAsync(tenantCode, payment.OrderId, cancellationToken);
        return order is null || order.CustomerId != customerId ? null : payment;
    }

    private string RedirectFor(Payment payment) =>
        payment.Status == PaymentStatus.Redirected && payment.Authority is not null
            ? gateway.RedirectUrlFor(payment.Authority)
            : $"/pay/failed?paymentId={payment.Id}";

    [LoggerMessage(EventId = 5004, Level = LogLevel.Information,
        Message = "Issuance for order {OrderId}: {Outcome} ({ReasonCode}).")]
    private static partial void LogIssuanceOutcome(ILogger logger, string orderId, string outcome, string? reasonCode);

    [LoggerMessage(EventId = 5002, Level = LogLevel.Warning,
        Message = "Gateway rejected payment request for order {OrderId} ({ErrorCode}).")]
    private static partial void LogGatewayFailure(ILogger logger, string orderId, string? errorCode);

    [LoggerMessage(EventId = 5003, Level = LogLevel.Warning,
        Message = "Server-side verification failed for payment {PaymentId} ({ErrorCode}).")]
    private static partial void LogVerificationFailure(ILogger logger, Guid paymentId, string? errorCode);

    [LoggerMessage(EventId = 5005, Level = LogLevel.Warning,
        Message = "Refund failed for payment {PaymentId} of order {OrderId} ({ErrorCode}).")]
    private static partial void LogRefundFailure(ILogger logger, Guid paymentId, string orderId, string? errorCode);

    [LoggerMessage(EventId = 5006, Level = LogLevel.Information,
        Message = "Refunded payment {PaymentId} of order {OrderId} ({RefundReferenceId}).")]
    private static partial void LogRefunded(ILogger logger, Guid paymentId, string orderId, string refundReferenceId);

    [LoggerMessage(EventId = 5007, Level = LogLevel.Error,
        Message = "Could not enqueue the payment notification for order {OrderId}.")]
    private static partial void LogNotificationFailure(ILogger logger, string orderId, Exception exception);

    [LoggerMessage(EventId = 5008, Level = LogLevel.Warning,
        Message = "Could not create installment schedule for order {OrderId}.")]
    private static partial void LogInstallmentScheduleFailure(ILogger logger, string orderId, Exception exception);
}
