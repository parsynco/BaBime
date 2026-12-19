using InsuHub.Domain.Orders;

namespace InsuHub.Application.Orders;

public interface IOrderCommentService
{
    Task<OrderComment> AddNoteAsync(string tenantCode, string orderId, Guid? authorUserId, string? authorRole, string body, CancellationToken cancellationToken = default);

    Task<OrderComment> AddCallLogAsync(string tenantCode, string orderId, Guid? authorUserId, string? authorRole, string body, CancellationToken cancellationToken = default);

    Task<OrderComment> AddSystemAsync(string tenantCode, string orderId, string body, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderComment>> ListAsync(string tenantCode, string orderId, string? viewerRole = null, CancellationToken cancellationToken = default);
}

public interface IOrderDocumentService
{
    Task<OrderDocument> AddAsync(string tenantCode, string orderId, Guid? uploadedBy, string? uploadedByRole, string fileUrl, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderDocument>> ListAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);
}