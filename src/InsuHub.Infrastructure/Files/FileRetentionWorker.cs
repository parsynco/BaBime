using InsuHub.Application.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Files;

/// <summary>FR-FILE-005: daily retention sweep.</summary>
public sealed partial class FileRetentionWorker(
    IServiceScopeFactory scopeFactory,
    FileRetentionOptions options,
    TimeProvider timeProvider,
    ILogger<FileRetentionWorker> logger) : BackgroundService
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
                var retention = scope.ServiceProvider.GetRequiredService<IFileRetentionService>();
                await retention.RunAsync(timeProvider.GetUtcNow(), stoppingToken).ConfigureAwait(false);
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

    [LoggerMessage(EventId = 6310, Level = LogLevel.Information, Message = "File retention worker disabled.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(EventId = 6311, Level = LogLevel.Error, Message = "File retention sweep failed.")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
