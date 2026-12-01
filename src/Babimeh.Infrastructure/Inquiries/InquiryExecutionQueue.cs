using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using Babimeh.Application.Inquiries;
using Babimeh.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Infrastructure.Inquiries;

/// <summary>
/// S2 dispatcher. In durable mode the item is first written to <see cref="IBackgroundJobStore"/>
/// and the worker leases it, so a restart between enqueue and execution loses nothing.
/// </summary>
public sealed class InquiryExecutionDispatcher(
    IServiceScopeFactory scopeFactory,
    BackgroundJobsOptions options) : IInquiryExecutionDispatcher
{
    private readonly Channel<InquiryExecutionItem> _channel =
        Channel.CreateUnbounded<InquiryExecutionItem>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

    public async ValueTask EnqueueAsync(
        InquiryExecutionItem item,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (options.Durable)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var jobs = scope.ServiceProvider.GetRequiredService<IBackgroundJobStore>();
            await jobs.EnqueueAsync(
                new BackgroundJob(
                    StableJobId(item),
                    item.TenantCode,
                    DurableInquiryExecutionWorker.JobType,
                    EfBackgroundJobStore.Serialize(item)),
                TimeSpan.Zero,
                cancellationToken).ConfigureAwait(false);

            return;
        }

        await _channel.Writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
    }

    internal IAsyncEnumerable<InquiryExecutionItem> DequeueAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    private static Guid StableJobId(InquiryExecutionItem item)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"inquiry.execute|{item.TenantCode}|{item.InquiryId:N}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}
