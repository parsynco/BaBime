using InsuHub.Application.Orders;
using InsuHub.Domain.Orders;

namespace InsuHub.Infrastructure.Orders;

public sealed class InMemoryOrderWorkflowService : IOrderWorkflowService
{
    public Task EnsureSeededAsync(string tenantCode, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<OrderStatusDefinition>> ListStatusesAsync(string tenantCode, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OrderStatusDefinition>>([]);
    public Task<IReadOnlyList<OrderTransitionDefinition>> ListTransitionsAsync(string tenantCode, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OrderTransitionDefinition>>([]);
    public Task<(bool Success, string? Error)> TransitionAsync(Order order, string toStatus, WorkflowTransitionContext context, CancellationToken cancellationToken = default)
    {
        order.SetStatusCode(toStatus);
        if (toStatus is "issued" or "cancelled") order.SetCompleted(true);
        return Task.FromResult<(bool, string?)>((true, null));
    }
    public Task<IReadOnlyList<OrderTransition>> ListHistoryAsync(string orderId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OrderTransition>>([]);
    public Task<(bool Success, string? Error)> SaveWorkflowAsync(string tenantCode, IReadOnlyList<WorkflowStatusInput> statuses, IReadOnlyList<WorkflowTransitionInput> transitions, CancellationToken cancellationToken = default)
    {
        var error = WorkflowValidation.Validate(statuses, transitions);
        return Task.FromResult<(bool, string?)>(error is null ? (true, null) : (false, error));
    }
}

public sealed class InMemoryOrderCommentService : IOrderCommentService
{
    public Task<OrderComment> AddNoteAsync(string tenantCode, string orderId, Guid? authorUserId, string? authorRole, string body, CancellationToken cancellationToken = default)
    {
        if (authorRole is "finance" or "accountant") throw new InvalidOperationException("Accountant cannot add general comments.");
        return Task.FromResult(new OrderComment { TenantCode = tenantCode, OrderId = orderId, AuthorUserId = authorUserId, AuthorRole = authorRole, Type = "note", Body = body, At = DateTimeOffset.UtcNow });
    }
    public Task<OrderComment> AddCallLogAsync(string tenantCode, string orderId, Guid? authorUserId, string? authorRole, string body, CancellationToken cancellationToken = default)
    {
        if (authorRole != "support") throw new InvalidOperationException("Only support can log calls.");
        return Task.FromResult(new OrderComment { TenantCode = tenantCode, OrderId = orderId, AuthorUserId = authorUserId, AuthorRole = authorRole, Type = "call_log", Body = body, At = DateTimeOffset.UtcNow });
    }
    public Task<OrderComment> AddSystemAsync(string tenantCode, string orderId, string body, CancellationToken cancellationToken = default)
        => Task.FromResult(new OrderComment { TenantCode = tenantCode, OrderId = orderId, Type = "system", Body = body, At = DateTimeOffset.UtcNow });
    public Task<IReadOnlyList<OrderComment>> ListAsync(string tenantCode, string orderId, string? viewerRole = null, CancellationToken cancellationToken = default) =>
        viewerRole is "finance" or "accountant"
            ? Task.FromResult<IReadOnlyList<OrderComment>>([])
            : Task.FromResult<IReadOnlyList<OrderComment>>([]);
}

public sealed class InMemoryOrderDocumentService : IOrderDocumentService
{
    public Task<OrderDocument> AddAsync(string tenantCode, string orderId, Guid? uploadedBy, string? uploadedByRole, string fileUrl, CancellationToken cancellationToken = default)
        => Task.FromResult(new OrderDocument { TenantCode = tenantCode, OrderId = orderId, UploadedBy = uploadedBy, UploadedByRole = uploadedByRole, FileUrl = fileUrl, At = DateTimeOffset.UtcNow });
    public Task<IReadOnlyList<OrderDocument>> ListAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OrderDocument>>([]);
}

public sealed class InMemoryPriceProposalService : IPriceProposalService
{
    public Task<PriceProposal> CreateAsync(string tenantCode, string orderId, long amount, string reason, Guid? userId, string? role, CancellationToken cancellationToken = default) => Task.FromResult(new PriceProposal { TenantCode = tenantCode, OrderId = orderId, Amount = amount, Reason = reason, Status = "pending" });
    public Task<PriceProposal?> GetAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default) => Task.FromResult<PriceProposal?>(null);
    public Task<IReadOnlyList<PriceProposal>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PriceProposal>>([]);
    public Task<bool> AcceptAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<bool> RejectAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public sealed class InMemoryIssuerReassignmentService : IIssuerReassignmentService
{
    public Task<IssuerReassignmentResult> ReassignAsync(string tenantCode, string orderId, Guid newIssuerId, string allowedStatusesConfig, string reason, string? comment, Guid actorId, CancellationToken cancellationToken = default)
        => Task.FromResult(IssuerReassignmentResult.Fail("NOT_SUPPORTED", "Not supported in memory mode."));
}

public sealed class InMemoryPaymentLinkService : IPaymentLinkService
{
    public Task<PaymentLink> CreateAsync(string tenantCode, string orderId, long amount, Guid reasonId, Guid? proposalId, Guid? userId, string? role, int expirySeconds, CancellationToken cancellationToken = default) { var t = Guid.NewGuid().ToString("N"); return Task.FromResult(new PaymentLink { TenantCode = tenantCode, OrderId = orderId, Amount = amount, ReasonId = reasonId, ProposalId = proposalId, TokenHash = t, Token = t, ExpiresAt = DateTimeOffset.UtcNow.AddHours(1) }); }
    public Task<PaymentLink?> GetByTokenHashAsync(string tenantCode, string tokenHash, CancellationToken cancellationToken = default) => Task.FromResult<PaymentLink?>(null);
    public Task<IReadOnlyList<PaymentLink>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PaymentLink>>([]);
    public Task<bool> MarkPaidAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<int> ResendAsync(string tenantCode, Guid id, int maxResend, int expirySeconds, CancellationToken cancellationToken = default) => Task.FromResult(-1);
}

public sealed class InMemoryAccountantQueueService : IAccountantQueueService
{
    public Task<IReadOnlyList<AccountantQueueItem>> ListPendingAsync(string tenantCode, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AccountantQueueItem>>([]);
    public Task<bool> ApproveAsync(string tenantCode, Guid paymentId, Guid accountantId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<bool> RejectAsync(string tenantCode, Guid paymentId, Guid accountantId, string reason, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public sealed class InMemorySupportPoolService : ISupportPoolService
{
    public Task<SupportPool> EnsureDefaultPoolAsync(string tenantCode, CancellationToken cancellationToken = default) => Task.FromResult(new SupportPool { TenantCode = tenantCode, Name = "Default", IsDefault = true, RulesJson = "{}", Priority = 0 });
    public Task<IReadOnlyList<SupportPool>> ListPoolsAsync(string tenantCode, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<SupportPool>>([]);
    public Task<SupportPool> AddPoolAsync(string tenantCode, string name, bool isDefault, string? rulesJson, int priority, CancellationToken cancellationToken = default) => Task.FromResult(new SupportPool { TenantCode = tenantCode, Name = name, IsDefault = isDefault, RulesJson = rulesJson, Priority = priority });
    public Task AddMemberAsync(Guid poolId, Guid supportUserId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemoveMemberAsync(Guid poolId, Guid supportUserId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<Guid?> PickAssigneeAsync(string tenantCode, string? orderType, CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(null);
}