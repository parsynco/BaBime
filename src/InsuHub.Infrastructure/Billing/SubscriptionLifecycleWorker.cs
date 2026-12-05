using InsuHub.Application.Billing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Billing;

/// <summary>FR-BIZ-013/014/017: hourly subscription renewal and dunning worker.</summary>
public sealed partial class SubscriptionLifecycleWorker(
    IServiceScopeFactory scopeFactory,
    SubscriptionLifecycleOptions options,
    TimeProvider timeProvider,
    ILogger<SubscriptionLifecycleWorker> logger) : BackgroundService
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
                await using var scope = scopeFactory.CreateAsyncScope();
                var lifecycle = scope.ServiceProvider.GetRequiredService<ISubscriptionLifecycleService>();
                await lifecycle.RunAsync(timeProvider.GetUtcNow(), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogFailure(logger, exception);
            }
        }
        while (await WaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    [LoggerMessage(EventId = 6210, Level = LogLevel.Information, Message = "Subscription lifecycle worker disabled.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(EventId = 6211, Level = LogLevel.Error, Message = "Subscription lifecycle scan failed.")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
