using InsuHub.Application.Auditing;
using InsuHub.Application.DiscountTransfers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.DiscountTransfers;

/// <summary>
/// (FR-DT-012):
/// pending_documents/pending_review expired
/// /audit. « ».
/// </summary>
public sealed partial class DiscountTransferExpiryWorker(
    IServiceScopeFactory scopeFactory,
    DiscountTransferWorkerOptions options,
    TimeProvider timeProvider,
    ILogger<DiscountTransferExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        using var timer = new PeriodicTimer(options.ScanInterval);
        do
        {
            try
            {
                await ScanAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogScanFailure(logger, exception);
            }
        }
        while (await WaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    /// <summary>.</summary>
    public async Task<int> ScanAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var store = services.GetRequiredService<IDiscountTransferStore>();
        var audit = services.GetRequiredService<IAuditLog>();
        var notifier = services.GetRequiredService<IDiscountTransferNotifier>();

        var now = timeProvider.GetUtcNow();
        var overdue = await store.ListOverdueAsync(now, cancellationToken).ConfigureAwait(false);
        var expired = 0;

        foreach (var request in overdue)
        {
            try
            {
                request.Expire(now);
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            await store.SaveAsync(request, cancellationToken).ConfigureAwait(false);
            await audit.RecordAsync(
                new AuditEntry(
                    "discount_transfer.expired",
                    $"درخواست انتقال تخفیف {request.RequestNo} بدون تکمیل مدارک/بررسی منقضی شد.",
                    TenantCode: request.TenantCode,
                    EntityType: "discount_transfer",
                    EntityId: request.Id.ToString()),
                cancellationToken).ConfigureAwait(false);

            await notifier.NotifyAsync(
                new DiscountTransferNotification(
                    "discount_transfer.expired",
                    request.TenantCode,
                    request.CustomerId,
                    request.RequestNo,
                    request.Status,
                    "مهلت درخواست انتقال تخفیف شما پایان یافت؛ می‌توانید درخواست تازه ثبت کنید."),
                cancellationToken).ConfigureAwait(false);

            expired++;
            LogExpired(logger, request.RequestNo, request.TenantCode);
        }

        if (expired > 0)
        {
            LogSummary(logger, expired);
        }

        return expired;
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }

    [LoggerMessage(EventId = 5051, Level = LogLevel.Debug,
        Message = "Discount transfer expiry worker is disabled by configuration.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(EventId = 5052, Level = LogLevel.Information,
        Message = "Discount transfer #{RequestNo} of tenant {TenantCode} expired.")]
    private static partial void LogExpired(ILogger logger, long requestNo, string tenantCode);

    [LoggerMessage(EventId = 5053, Level = LogLevel.Information,
        Message = "Discount transfer expiry scan expired {Count} requests.")]
    private static partial void LogSummary(ILogger logger, int count);

    [LoggerMessage(EventId = 5054, Level = LogLevel.Error,
        Message = "Discount transfer expiry scan failed.")]
    private static partial void LogScanFailure(ILogger logger, Exception exception);
}
