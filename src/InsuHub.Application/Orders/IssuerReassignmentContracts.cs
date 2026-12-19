using InsuHub.Domain.Orders;

namespace InsuHub.Application.Orders;

public sealed record IssuerReassignmentResult(bool Succeeded, string? ErrorCode, string? ErrorMessage)
{
    public static IssuerReassignmentResult Ok() => new(true, null, null);
    public static IssuerReassignmentResult Fail(string code, string message) => new(false, code, message);
}

public interface IIssuerReassignmentService
{
    Task<IssuerReassignmentResult> ReassignAsync(
        string tenantCode,
        string orderId,
        Guid newIssuerId,
        string allowedStatusesConfig,
        string reason,
        string? comment,
        Guid actorId,
        CancellationToken cancellationToken = default);
}