using InsuHub.Application.Inquiries;
using InsuHub.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Inquiries;

/// <summary>Polls the durable job table and executes inquiry verification jobs.</summary>
public sealed partial class DurableInquiryExecutionWorker(
    IServiceScopeFactory scopeFactory,
    BackgroundJobsOptions options,
    ILogger<DurableInquiryExecutionWorker> logger) : BackgroundService
{
    public const string JobType = "inquiry.execute";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var jobs = scope.ServiceProvider.GetRequiredService<IBackgroundJobStore>();
                var leased = await jobs
                    .LeaseAsync(10, TimeSpan.FromMinutes(2), stoppingToken)
                    .ConfigureAwait(false);

                foreach (var job in leased)
                {
                    await ProcessAsync(job, scope.ServiceProvider, jobs, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogPollFailure(logger, ex);
            }

            try
            {
                await Task.Delay(options.PollInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ProcessAsync(
        BackgroundJob job,
        IServiceProvider services,
        IBackgroundJobStore jobs,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(job.JobType, JobType, StringComparison.Ordinal))
        {
            await jobs.CompleteAsync(job.Id, cancellationToken).ConfigureAwait(false);
            return;
        }

        var item = EfBackgroundJobStore.Deserialize<InquiryExecutionItem>(job.Payload);
        if (item is null)
        {
            await jobs.FailAsync(job.Id, "Job payload is not a valid inquiry execution item.", cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        try
        {
            var executor = services.GetRequiredService<InquiryExecutor>();
            await executor.ExecuteAsync(item, cancellationToken).ConfigureAwait(false);
            await jobs.CompleteAsync(job.Id, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogExecutionFailure(logger, item.InquiryId, item.TenantCode, ex);
            await jobs.FailAsync(job.Id, ex.Message, cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 3011, Level = LogLevel.Error,
        Message = "Durable inquiry execution failed for {InquiryId} of tenant {TenantCode}.")]
    private static partial void LogExecutionFailure(ILogger logger, Guid inquiryId, string tenantCode, Exception exception);

    [LoggerMessage(EventId = 3012, Level = LogLevel.Error, Message = "Could not poll durable background jobs.")]
    private static partial void LogPollFailure(ILogger logger, Exception exception);
}
