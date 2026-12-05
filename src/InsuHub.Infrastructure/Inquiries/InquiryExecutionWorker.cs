using InsuHub.Application.Inquiries;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Inquiries;

/// <summary>
/// scope.
/// worker.
/// </summary>
public sealed partial class InquiryExecutionWorker(
    InquiryExecutionDispatcher queue,
    IServiceScopeFactory scopeFactory,
    ILogger<InquiryExecutionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in queue.DequeueAllAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var executor = scope.ServiceProvider.GetRequiredService<InquiryExecutor>();
                await executor.ExecuteAsync(item, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogExecutionFailure(logger, item.InquiryId, item.TenantCode, ex);
            }
        }
    }

    [LoggerMessage(EventId = 3010, Level = LogLevel.Error,
        Message = "Inquiry execution failed for {InquiryId} of tenant {TenantCode}.")]
    private static partial void LogExecutionFailure(ILogger logger, Guid inquiryId, string tenantCode, Exception exception);
}
