using InsuHub.Domain.Orders;

namespace InsuHub.Application.Orders;

public sealed record AccountantQueueItem(
    Guid PaymentId,
    string OrderId,
    long Amount,
    string Leg,
    PaymentStatus Status,
    DateTimeOffset CreatedAt,
    string? TrackingCode = null,
    string? SourceOwnerType = null,
    string? SourceCardNumber = null,
    string? SourceAccountNumber = null,
    string? SourceBankName = null,
    Guid? SellerId = null,
    string? SellerNameSnapshot = null,
    string? SellerPhoneSnapshot = null,
    string? SellerEmailSnapshot = null,
    string? ReceiptFileUrl = null,
    string? RejectReason = null);

public interface IAccountantQueueService
{
    Task<IReadOnlyList<AccountantQueueItem>> ListPendingAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<bool> ApproveAsync(string tenantCode, Guid paymentId, Guid accountantId, CancellationToken cancellationToken = default);

    Task<bool> RejectAsync(string tenantCode, Guid paymentId, Guid accountantId, string reason, CancellationToken cancellationToken = default);
}