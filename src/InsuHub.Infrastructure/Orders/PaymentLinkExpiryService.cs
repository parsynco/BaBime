using InsuHub.Application.Orders;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Orders;

public sealed partial class PaymentLinkExpiryService(IServiceProvider services, ILogger<PaymentLinkExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<InsuHubDbContext>();
                var now = DateTimeOffset.UtcNow;
                var expired = await db.PaymentLinks
                    .Where(l => l.Status == "active" && l.ExpiresAt < now)
                    .ToListAsync(stoppingToken)
                    .ConfigureAwait(false);
                foreach (var link in expired)
                {
                    link.Status = "expired";
                }
                if (expired.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken).ConfigureAwait(false);
                    LogMarked(logger, expired.Count);
                }
            }
            catch (Exception ex)
            {
                LogFailed(logger, ex);
            }
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    [LoggerMessage(EventId = 7102, Level = LogLevel.Information, Message = "Marked {Count} payment links as expired.")]
    private static partial void LogMarked(ILogger logger, int count);

    [LoggerMessage(EventId = 7103, Level = LogLevel.Error, Message = "Payment link expiry sweep failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
