using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Orders;

public sealed class OrderCommentService(InsuHubDbContext db, TimeProvider timeProvider) : IOrderCommentService
{
    public async Task<OrderComment> AddNoteAsync(string tenantCode, string orderId, Guid? authorUserId, string? authorRole, string body, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        if (authorRole is "finance" or "accountant")
            throw new InvalidOperationException("Accountant cannot add general comments.");
        var comment = new OrderComment
        {
            TenantCode = tenantCode,
            OrderId = orderId,
            AuthorUserId = authorUserId,
            AuthorRole = authorRole,
            Type = "note",
            Body = body,
            At = timeProvider.GetUtcNow(),
        };
        db.OrderComments.Add(comment);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return comment;
    }

    public async Task<OrderComment> AddCallLogAsync(string tenantCode, string orderId, Guid? authorUserId, string? authorRole, string body, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        // Doc 20: only Support logs calls.
        if (authorRole != "support")
            throw new InvalidOperationException("Only support can log calls.");
        var comment = new OrderComment
        {
            TenantCode = tenantCode,
            OrderId = orderId,
            AuthorUserId = authorUserId,
            AuthorRole = authorRole,
            Type = "call_log",
            Body = body,
            At = timeProvider.GetUtcNow(),
        };
        db.OrderComments.Add(comment);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return comment;
    }

    public async Task<OrderComment> AddSystemAsync(string tenantCode, string orderId, string body, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        var comment = new OrderComment
        {
            TenantCode = tenantCode,
            OrderId = orderId,
            Type = "system",
            Body = body,
            At = timeProvider.GetUtcNow(),
        };
        db.OrderComments.Add(comment);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return comment;
    }

    public async Task<IReadOnlyList<OrderComment>> ListAsync(string tenantCode, string orderId, string? viewerRole = null, CancellationToken cancellationToken = default)
    {
        if (viewerRole == "finance" || viewerRole == "accountant")
            return Array.Empty<OrderComment>();
        var query = db.OrderComments
            .AsNoTracking()
            .Where(c => c.TenantCode == tenantCode && c.OrderId == orderId);
        // Doc 29: customer cannot see internal call logs or system notes.
        if (viewerRole == "customer")
            query = query.Where(c => c.Type == "note");
        return await query
            .OrderBy(c => c.At)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}

public sealed class OrderDocumentService(InsuHubDbContext db, TimeProvider timeProvider) : IOrderDocumentService
{
    public async Task<OrderDocument> AddAsync(string tenantCode, string orderId, Guid? uploadedBy, string? uploadedByRole, string fileUrl, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileUrl);
        if (uploadedByRole is "finance" or "accountant")
            throw new InvalidOperationException("Accountant cannot upload documents.");
        var document = new OrderDocument
        {
            TenantCode = tenantCode,
            OrderId = orderId,
            UploadedBy = uploadedBy,
            UploadedByRole = uploadedByRole,
            FileUrl = fileUrl,
            At = timeProvider.GetUtcNow(),
        };
        db.OrderDocuments.Add(document);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return document;
    }

    public async Task<IReadOnlyList<OrderDocument>> ListAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default)
        => await db.OrderDocuments
            .AsNoTracking()
            .Where(d => d.TenantCode == tenantCode && d.OrderId == orderId)
            .OrderBy(d => d.At)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}