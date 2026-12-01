using System.Collections.Concurrent;
using Babimeh.Application.Pricing;
using Babimeh.Domain.Pricing;

namespace Babimeh.Infrastructure.Pricing;

/// <summary>
/// S4 EF Core.
///: tenant +.
/// </summary>
public sealed class InMemoryQuoteStore : IQuoteStore
{
    private readonly ConcurrentDictionary<(string TenantCode, Guid InquiryId), QuoteSet> _sets = new();
    private readonly ConcurrentDictionary<(string TenantCode, Guid QuoteId), Quote> _quotes = new();

    public Task SaveAsync(QuoteSet quoteSet, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quoteSet);

        _sets[(quoteSet.TenantCode, quoteSet.InquiryId)] = quoteSet;
        foreach (var quote in quoteSet.Quotes)
        {
            _quotes[(quoteSet.TenantCode, quote.Id)] = quote;
        }

        return Task.CompletedTask;
    }

    public Task SaveAsync(Quote quote, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quote);
        _quotes[(quote.TenantCode, quote.Id)] = quote;
        return Task.CompletedTask;
    }

    public Task<QuoteSet?> FindLatestAsync(string tenantCode, Guid inquiryId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_sets.TryGetValue((tenantCode, inquiryId), out var set) ? set : null);

    public Task<Quote?> FindAsync(string tenantCode, Guid quoteId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_quotes.TryGetValue((tenantCode, quoteId), out var quote) ? quote : null);

    public Task<IReadOnlyList<QuoteSet>> ListForTenantAsync(
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<QuoteSet>>(
            _sets.Values
                .Where(set => set.TenantCode == tenantCode)
                .OrderByDescending(set => set.GeneratedAt)
                .ToList());
}
