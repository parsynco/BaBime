using InsuHub.Domain.Orders;

namespace InsuHub.Application.Orders;

public interface IPriceProposalService
{
    Task<PriceProposal> CreateAsync(string tenantCode, string orderId, long amount, string reason, Guid? userId, string? role, CancellationToken cancellationToken = default);
    Task<PriceProposal?> GetAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PriceProposal>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);
    Task<bool> AcceptAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default);
    Task<bool> RejectAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default);
}

public interface IPaymentLinkService
{
    Task<PaymentLink> CreateAsync(string tenantCode, string orderId, long amount, Guid reasonId, Guid? proposalId, Guid? userId, string? role, int expirySeconds, CancellationToken cancellationToken = default);
    Task<PaymentLink?> GetByTokenHashAsync(string tenantCode, string tokenHash, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaymentLink>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);
    Task<bool> MarkPaidAsync(string tenantCode, Guid id, CancellationToken cancellationToken = default);
    Task<int> ResendAsync(string tenantCode, Guid id, int maxResend, int expirySeconds, CancellationToken cancellationToken = default);
}