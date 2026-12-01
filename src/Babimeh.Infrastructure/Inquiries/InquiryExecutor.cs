using Babimeh.Application.Auditing;
using Babimeh.Application.Inquiries;
using Babimeh.Domain.Inquiries;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.Inquiries;

/// <summary>
///. timeout retry
/// Circuit Breaker /
/// (FR-VER-*-05 NFR-AVL-005).
/// </summary>
public sealed partial class InquiryExecutor(
    IInquiryStore store,
    IEnumerable<IVerificationAdapter> adapters,
    VerificationInvoker invoker,
    IAuditLog audit,
    TimeProvider timeProvider,
    ILogger<InquiryExecutor> logger)
{
    public async Task ExecuteAsync(InquiryExecutionItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        var inquiry = await store.FindAsync(item.TenantCode, item.InquiryId, cancellationToken);
        if (inquiry is null)
        {
            LogMissing(logger, item.InquiryId, item.TenantCode);
            return;
        }

        var request = new VerificationRequest(inquiry.TenantCode, inquiry.Id, inquiry.Input);
        var tasks = adapters
            .GroupBy(a => a.Kind)
            .Select(group => group.First())
            .Select(adapter => RunOneAsync(inquiry, adapter, request, cancellationToken))
            .ToArray();

        await Task.WhenAll(tasks).ConfigureAwait(false);

        // All adapters mutate the same aggregate, so persist once after they finish.
        await store.SaveAsync(inquiry, cancellationToken).ConfigureAwait(false);

        if (inquiry.TryComplete())
        {
            await store.SaveAsync(inquiry, cancellationToken).ConfigureAwait(false);
            await RecordAuditAsync(inquiry, cancellationToken);
        }
    }

    private async Task RunOneAsync(
        Inquiry inquiry,
        IVerificationAdapter adapter,
        VerificationRequest request,
        CancellationToken cancellationToken)
    {
        inquiry.MarkRunning(adapter.Kind);
        var startedAt = timeProvider.GetTimestamp();

        try
        {
            var outcome = await invoker.InvokeAsync(adapter, request, cancellationToken).ConfigureAwait(false);
            var duration = ElapsedMs(startedAt);

            inquiry.Record(outcome.Succeeded
                ? VerificationServiceResult.Success(adapter.Kind, outcome.Provider, duration, outcome.Data)
                : outcome.Failure == VerificationFailure.Transient
                    ? VerificationServiceResult.Unavailable(
                        adapter.Kind,
                        outcome.Provider,
                        duration,
                        outcome.ErrorCode ?? "INTEGRATION_UNAVAILABLE",
                        outcome.ErrorMessage ?? "سرویس استعلام موقتاً در دسترس نیست.")
                    : VerificationServiceResult.Failed(
                        adapter.Kind,
                        outcome.Provider,
                        duration,
                        outcome.ErrorCode ?? "VERIFICATION_FAILED",
                        outcome.ErrorMessage ?? "سرویس استعلام پاسخ معتبری برنگرداند."));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            inquiry.Record(VerificationServiceResult.Unavailable(
                adapter.Kind,
                adapter.Kind.ToString(),
                ElapsedMs(startedAt),
                "VERIFICATION_CANCELLED",
                "اجرای استعلام لغو شد."));
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogServiceFailure(logger, adapter.Kind, inquiry.Id, ex);
            inquiry.Record(VerificationServiceResult.Failed(
                adapter.Kind,
                adapter.Kind.ToString(),
                ElapsedMs(startedAt),
                "VERIFICATION_ERROR",
                "خطای غیرمنتظره در سرویس استعلام رخ داد."));
        }
    }

    private int ElapsedMs(long startedAt) =>
        (int)Math.Clamp(timeProvider.GetElapsedTime(startedAt).TotalMilliseconds, 0, int.MaxValue);

    private async Task RecordAuditAsync(Inquiry inquiry, CancellationToken cancellationToken)
    {
        var decision = inquiry.Decision;
        var summary = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"استعلام {inquiry.Id} با نتیجه {decision?.Outcome} تکمیل شد.");

        try
        {
            await audit.RecordAsync(
                new AuditEntry(
                    "inquiry.completed",
                    summary,
                    TenantCode: inquiry.TenantCode,
                    ActorId: inquiry.CustomerId,
                    EntityType: "inquiry",
                    EntityId: inquiry.Id.ToString()),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAuditFailure(logger, inquiry.Id, ex);
        }
    }

    [LoggerMessage(EventId = 3001, Level = LogLevel.Warning,
        Message = "Inquiry {InquiryId} of tenant {TenantCode} not found for execution.")]
    private static partial void LogMissing(ILogger logger, Guid inquiryId, string tenantCode);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Error,
        Message = "Verification service {Kind} failed unexpectedly for inquiry {InquiryId}.")]
    private static partial void LogServiceFailure(ILogger logger, VerificationServiceKind kind, Guid inquiryId, Exception exception);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Error,
        Message = "Could not record audit for inquiry {InquiryId}.")]
    private static partial void LogAuditFailure(ILogger logger, Guid inquiryId, Exception exception);
}
