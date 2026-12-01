namespace Babimeh.Application.Inquiries;

public sealed record InquiryExecutionItem(string TenantCode, Guid InquiryId);

/// <summary>
/// Inquiry execution queue. S2 implementation is in-process and in S3 moves to a durable queue
/// (Hangfire) the contract remains stable for web and inquiry service layers.
/// </summary>
public interface IInquiryExecutionDispatcher
{
    ValueTask EnqueueAsync(InquiryExecutionItem item, CancellationToken cancellationToken = default);
}
