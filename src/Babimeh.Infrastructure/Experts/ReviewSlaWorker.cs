using Babimeh.Application.Auditing;
using Babimeh.Application.Experts;
using Babimeh.Application.Orders;
using Babimeh.Application.Tenancy;
using Babimeh.Domain.Orders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.Experts;

/// <summary>
/// worker SLA (FR-EXP-012):
/// pending_review/pending_documents
/// () audit. tenant tenant
///.
/// </summary>
public sealed partial class ReviewSlaWorker(
    IServiceScopeFactory scopeFactory,
    ExpertQueueOptions options,
    TimeProvider timeProvider,
    ILogger<ReviewSlaWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.WorkerEnabled)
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
            catch (Exception ex)
            {
                LogScanFailure(logger, ex);
            }
        }
        while (await WaitForNextTickAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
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

    /// <summary>.</summary>
    public async Task<int> ScanAsync(CancellationToken cancellationToken = default)
    {
        // IAuditLog scope scope.
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var orders = services.GetRequiredService<IOrderStore>();
        var tenants = services.GetRequiredService<ITenantDirectory>();
        var audit = services.GetRequiredService<IAuditLog>();

        var now = timeProvider.GetUtcNow();
        var tenantList = await tenants.ListAsync(cancellationToken).ConfigureAwait(false);
        var marked = 0;

        foreach (var tenant in tenantList)
        {
            var tenantOrders = await orders.ListForTenantAsync(tenant.Code, cancellationToken)
                .ConfigureAwait(false);

            foreach (var order in tenantOrders)
            {
                if (order.Status is not (OrderStatus.PendingReview or OrderStatus.PendingDocuments))
                {
                    continue;
                }

                if (order.SlaBreachedAt is not null)
                {
                    continue;
                }

                var waitingSince = order.PaidAt ?? order.CreatedAt;
                if (now - waitingSince <= options.Sla)
                {
                    continue;
                }

                order.MarkSlaBreached(now);
                await orders.SaveAsync(order, cancellationToken).ConfigureAwait(false);
                await audit.RecordAsync(
                    new AuditEntry(
                        "expert.sla_breached",
                        $"پرونده {order.OrderNo} بیش از {options.Sla.TotalMinutes:0} دقیقه در صف کارشناس مانده است.",
                        TenantCode: order.TenantCode,
                        EntityType: "order",
                        EntityId: order.Id.ToString()),
                    cancellationToken).ConfigureAwait(false);

                marked++;
                LogBreached(logger, order.OrderNo, order.TenantCode, (now - waitingSince).TotalMinutes);
            }
        }

        if (marked > 0)
        {
            LogScanSummary(logger, marked);
        }

        return marked;
    }

    [LoggerMessage(EventId = 5040, Level = LogLevel.Debug,
        Message = "SLA worker is disabled by configuration.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(EventId = 5041, Level = LogLevel.Warning,
        Message = "Order {OrderNo} of tenant {TenantCode} breached review SLA after {WaitingMinutes:0} minutes.")]
    private static partial void LogBreached(ILogger logger, long orderNo, string tenantCode, double waitingMinutes);

    [LoggerMessage(EventId = 5042, Level = LogLevel.Information,
        Message = "Review SLA scan marked {Count} orders.")]
    private static partial void LogScanSummary(ILogger logger, int count);

    [LoggerMessage(EventId = 5043, Level = LogLevel.Error,
        Message = "Review SLA scan failed.")]
    private static partial void LogScanFailure(ILogger logger, Exception exception);
}
