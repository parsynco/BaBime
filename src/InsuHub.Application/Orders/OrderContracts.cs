using InsuHub.Domain.Orders;

namespace InsuHub.Application.Orders;

public sealed class OrderOptions
{
    public const string SectionName = "Orders";

    /// <summary>Payment deadline after Quote acceptance; default 30 minutes (.).</summary>
    public int PaymentWindowSeconds { get; set; } = 1800;

    /// <summary>Maximum payment attempts in window (FR-PAY-007).</summary>
    public int MaxPaymentAttempts { get; set; } = 3;

    public int PaymentAttemptWindowSeconds { get; set; } = 900;

    public TimeSpan PaymentWindow => TimeSpan.FromSeconds(Math.Clamp(PaymentWindowSeconds, 60, 3600));

    public TimeSpan PaymentAttemptWindow => TimeSpan.FromSeconds(Math.Clamp(PaymentAttemptWindowSeconds, 60, 3600));
}

public interface IOrderStore
{
    Task<long> NextOrderNumberAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task AddAsync(Order order, CancellationToken cancellationToken = default);

    /// <summary>Persists transitions of an existing order.</summary>
    Task SaveAsync(Order order, CancellationToken cancellationToken = default);

    Task<Order?> FindAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);

    Task<Order?> FindByQuoteAsync(string tenantCode, Guid quoteId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Order>> ListForCustomerAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>All tenant orders for expert queue (FR-EXP-001) ordered by last change.</summary>
    Task<IReadOnlyList<Order>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default);
}

public interface IPaymentStore
{
    Task AddAsync(Payment payment, CancellationToken cancellationToken = default);

    /// <summary>Persists transitions of an existing payment.</summary>
    Task SaveAsync(Payment payment, CancellationToken cancellationToken = default);

    Task<Payment?> FindAsync(string tenantCode, Guid paymentId, CancellationToken cancellationToken = default);

    Task<Payment?> FindByAuthorityAsync(string authority, CancellationToken cancellationToken = default);

    Task<Payment?> FindByIdempotencyKeyAsync(string tenantCode, string idempotencyKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Payment>> ListForOrderAsync(
    string tenantCode,
    string orderId,
    CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Payment>> ListPendingAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);

    /// <summary>All payments of the tenant, including payments without an order (FR-PAY-008).</summary>
    Task<IReadOnlyList<Payment>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);
}

/// <summary>Payment gateway contract; S5 implementation is mock and real gateway plugs in with same contract.</summary>
public interface IPaymentGateway
{
    string Name { get; }

    Task<GatewayRequestResult> RequestAsync(GatewayPaymentRequest request, CancellationToken cancellationToken = default);

    Task<GatewayVerifyResult> VerifyAsync(string authority, long expectedAmount, CancellationToken cancellationToken = default);

    Task<GatewayRefundResult> RefundAsync(string authority, long amount, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reconciles a payment that never reached the callback (FR-PAY-003).
    /// Gateways that cannot report status return <see cref="GatewayStatusResult.Unsupported"/>.
    /// </summary>
    Task<GatewayStatusResult> GetStatusAsync(string authority, CancellationToken cancellationToken = default) =>
        Task.FromResult(GatewayStatusResult.Unsupported());

    /// <summary>Redirect URL for an existing authority (for idempotent replay).</summary>
    string RedirectUrlFor(string authority);
}

public sealed record GatewayStatusResult(
    bool Succeeded,
    bool Paid,
    string? ReferenceId,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static GatewayStatusResult Unsupported() =>
        new(false, false, null, "GATEWAY_STATUS_UNSUPPORTED", "درگاه امکان استعلام وضعیت را ندارد.");

    public static GatewayStatusResult PaidStatus(string? referenceId) =>
        new(true, true, referenceId, null, null);

    public static GatewayStatusResult PendingStatus() => new(true, false, null, null, null);
}

public sealed record PaymentReconciliationReport(
    int Scanned,
    int Verified,
    int StillPending,
    int Failed);

/// <summary>Server-side sweep of redirected payments that missed their callback (FR-PAY-003).</summary>
public interface IPaymentReconciliationService
{
    Task<PaymentReconciliationReport> ReconcileAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);
}

public sealed record GatewayPaymentRequest(
    Guid PaymentId,
    string TenantCode,
    long Amount,
    string Description,
    string CallbackUrl);

public sealed record GatewayRequestResult(
    bool Succeeded,
    string? Authority,
    string? RedirectUrl,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static GatewayRequestResult Ok(string authority, string redirectUrl) =>
        new(true, authority, redirectUrl, null, null);

    public static GatewayRequestResult Fail(string code, string message) =>
        new(false, null, null, code, message);
}

public sealed record GatewayVerifyResult(
    bool Succeeded,
    string? ReferenceId,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static GatewayVerifyResult Ok(string referenceId) => new(true, referenceId, null, null);

    public static GatewayVerifyResult Fail(string code, string message) => new(false, null, code, message);
}

public sealed record GatewayRefundResult(
    bool Succeeded,
    string? RefundReferenceId,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static GatewayRefundResult Ok(string refundReferenceId) => new(true, refundReferenceId, null, null);

    public static GatewayRefundResult Fail(string code, string message) => new(false, null, code, message);
}

public sealed record AcceptQuoteCommand(
    string TenantCode,
    Guid CustomerId,
    Guid QuoteId,
    Guid? AdditionalQuoteId = null);

public enum OrderFailure
{
    None = 0,
    QuoteNotFound = 1,
    QuoteExpired = 2,
    OrderNotFound = 3,
    OrderNotPayable = 4,
    PaymentDeadlinePassed = 5,
    PaymentAttemptLimit = 6,
    PaymentNotFound = 7,
    PaymentAlreadySettled = 8,
    PaymentVerificationFailed = 9,
    GatewayUnavailable = 10,
    PlanLimitReached = 11,
    AdditionalQuoteInvalid = 12,
}

public sealed record OrderResult(Order? Order, OrderFailure Failure, string? ErrorCode, string? ErrorMessage, string? RedirectUrl = null)
{
    public bool Succeeded => Order is not null && Failure == OrderFailure.None;

    public static OrderResult Ok(Order order) => new(order, OrderFailure.None, null, null);

    public static OrderResult Fail(OrderFailure failure, string code, string message) =>
        new(null, failure, code, message);
}

public sealed record PaymentInitiationResult(
    Payment? Payment,
    Order? Order,
    string? RedirectUrl,
    OrderFailure Failure,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Payment is not null && Failure == OrderFailure.None;

    public static PaymentInitiationResult Ok(Payment payment, Order order, string redirectUrl) =>
        new(payment, order, redirectUrl, OrderFailure.None, null, null);

    public static PaymentInitiationResult Fail(OrderFailure failure, string code, string message) =>
        new(null, null, null, failure, code, message);
}

public sealed record PaymentCallbackCommand(string Gateway, string Authority, string Status);

public sealed record PaymentCallbackResult(
    Payment? Payment,
    Order? Order,
    OrderFailure Failure,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Payment is not null && Failure == OrderFailure.None;

    public static PaymentCallbackResult Ok(Payment payment, Order order) =>
        new(payment, order, OrderFailure.None, null, null);

    public static PaymentCallbackResult Fail(OrderFailure failure, string code, string message) =>
        new(null, null, failure, code, message);
}

public sealed record CreateOrderOnBehalfCommand(
    string TenantCode,
    Guid SellerId,
    Guid CustomerId,
    string CompanyCode,
    string CompanyName,
    long Amount,
    string Type,
    string? PaymentMode,
    Guid? PaymentLinkReasonId = null);

public interface IOrderService
{
    /// <summary>Accept Quote and create order; repeated acceptance of same Quote returns existing order.</summary>
    Task<OrderResult> AcceptQuoteAsync(AcceptQuoteCommand command, CancellationToken cancellationToken = default);

    Task<Order?> GetAsync(string tenantCode, Guid customerId, string orderId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Order>> ListAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default);

    Task<OrderResult> CancelAsync(string tenantCode, Guid customerId, string orderId, CancellationToken cancellationToken = default);

    Task<OrderResult> CreateOnBehalfAsync(CreateOrderOnBehalfCommand command, CancellationToken cancellationToken = default);
}

public sealed record PaymentRefundResult(
    bool Succeeded,
    Payment? Payment,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static PaymentRefundResult Ok(Payment? payment) => new(true, payment, null, null);

    public static PaymentRefundResult Fail(string code, string message, Payment? payment = null) =>
        new(false, payment, code, message);
}

public sealed record RegisterOfflinePaymentCommand(
    string TenantCode,
    string OrderId,
    Guid SellerId,
    string TrackingCode,
    string Leg,
    string SourceOwnerType,
    string? SourceCardNumber,
    string? SourceAccountNumber,
    string? SourceBankName,
    long Amount,
    string? SellerNameSnapshot,
    string? SellerPhoneSnapshot,
    string? SellerEmailSnapshot,
    string? ReceiptFileUrl);

public interface IPaymentService
{
    Task<PaymentInitiationResult> InitiateAsync(
        string tenantCode,
        Guid customerId,
        string orderId,
        string idempotencyKey,
        Guid? installmentPlanId = null,
        CancellationToken cancellationToken = default);

    Task<PaymentCallbackResult> HandleCallbackAsync(PaymentCallbackCommand command, CancellationToken cancellationToken = default);

    Task<Payment?> GetAsync(string tenantCode, Guid customerId, Guid paymentId, CancellationToken cancellationToken = default);

    /// <summary>Refund confirmed order payment (FR-PAY-004). Returns Ok if no confirmed payment exists.</summary>
    Task<PaymentRefundResult> RefundOrderPaymentAsync(
        string tenantCode,
        string orderId,
        string reason,
        Guid? actorId,
        CancellationToken cancellationToken = default);

    /// <summary>Registers a seller offline payment (2-leg) and moves order to awaiting accountant approval (Phase 7).</summary>
    Task<PaymentRefundResult> RegisterOfflineAsync(
        RegisterOfflinePaymentCommand command,
        CancellationToken cancellationToken = default);
}
