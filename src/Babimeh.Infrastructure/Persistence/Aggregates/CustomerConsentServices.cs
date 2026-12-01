using System.Collections.Concurrent;
using Babimeh.Application.Consent;

namespace Babimeh.Infrastructure.Persistence.Aggregates;

/// <summary>Durable append-only consent records (NFR-COMP-002).</summary>
public sealed class AggregateCustomerConsentService(IAggregateRepository repository, TimeProvider timeProvider)
    : ICustomerConsentService
{
    public async Task<IReadOnlyList<CustomerConsent>> ListAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByOwnerAsync(tenantCode, AggregateRecordTypes.CustomerConsent, customerId, cancellationToken)
            .ConfigureAwait(false);
        return records
            .Select(AggregateMappings.ToConsent)
            .OrderByDescending(item => item.AcceptedAt)
            .Select(state => Map(state, state.Id))
            .ToArray();
    }

    public async Task<CustomerConsent> RecordAsync(
        string tenantCode,
        Guid customerId,
        string kind,
        string version,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var id = Guid.NewGuid();
        var state = new CustomerConsentState
        {
            Id = id,
            TenantCode = tenantCode,
            CustomerId = customerId,
            Kind = kind,
            Version = version,
            AcceptedAt = now,
            IpAddress = ipAddress,
            UserAgent = userAgent,
        };
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(state, id), cancellationToken)
            .ConfigureAwait(false);
        return Map(state, id);
    }

    private static CustomerConsent Map(CustomerConsentState state, Guid id) =>
        new(id, state.Kind, state.Version, state.AcceptedAt, state.IpAddress, state.UserAgent);
}

/// <summary>In-memory consent trail for demo/test hosts.</summary>
public sealed class InMemoryCustomerConsentService(TimeProvider timeProvider) : ICustomerConsentService
{
    private readonly ConcurrentDictionary<Guid, (string TenantCode, Guid CustomerId, CustomerConsent Consent)> _items = new();

    public Task<IReadOnlyList<CustomerConsent>> ListAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CustomerConsent>>(
            _items.Values
                .Where(item => item.TenantCode == tenantCode && item.CustomerId == customerId)
                .Select(item => item.Consent)
                .OrderByDescending(item => item.AcceptedAt)
                .ToArray());

    public Task<CustomerConsent> RecordAsync(
        string tenantCode,
        Guid customerId,
        string kind,
        string version,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var consent = new CustomerConsent(
            Guid.NewGuid(), kind, version, timeProvider.GetUtcNow(), ipAddress, userAgent);
        _items[consent.Id] = (tenantCode, customerId, consent);
        return Task.FromResult(consent);
    }
}
