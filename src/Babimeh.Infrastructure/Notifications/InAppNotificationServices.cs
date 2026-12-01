using System.Collections.Concurrent;
using Babimeh.Application.Notifications;
using Babimeh.Infrastructure.Persistence;
using Babimeh.Infrastructure.Persistence.Aggregates;

namespace Babimeh.Infrastructure.Notifications;

/// <summary>Durable customer/staff in-app inbox (FR-NOTIF-003).</summary>
public sealed class AggregateInAppNotificationService(IAggregateRepository repository)
    : IInAppNotificationService
{
    public async Task PublishAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        string title,
        string body,
        string? url = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);

        var now = DateTimeOffset.UtcNow;
        var state = new InAppNotificationState
        {
            Id = Guid.NewGuid(),
            TenantCode = tenantCode,
            OwnerId = ownerId,
            OwnerType = ownerType,
            Title = title,
            Body = body,
            Url = url,
            CreatedAt = now,
        };

        await repository
            .InsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InAppNotification>> ListAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        bool unreadOnly = false,
        int take = 50,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListByOwnerAsync(tenantCode, AggregateRecordTypes.InAppNotification, ownerId, cancellationToken)
            .ConfigureAwait(false);

        return records
            .Select(AggregateMappings.ToInAppNotification)
            .Where(state => string.Equals(state.OwnerType, ownerType, StringComparison.Ordinal))
            .Where(state => !unreadOnly || state.ReadAt is null)
            .OrderByDescending(state => state.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .Select(state => new InAppNotification(
                state.Id,
                state.TenantCode,
                state.OwnerId,
                state.OwnerType,
                state.Title,
                state.Body,
                state.Url,
                state.CreatedAt,
                state.ReadAt))
            .ToArray();
    }

    public async Task<bool> MarkReadAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.InAppNotification, notificationId, cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return false;
        }

        var state = AggregateMappings.ToInAppNotification(record);
        if (state.OwnerId != ownerId
            || !string.Equals(state.OwnerType, ownerType, StringComparison.Ordinal)
            || state.ReadAt is not null)
        {
            return state.OwnerId == ownerId;
        }

        state.ReadAt = DateTimeOffset.UtcNow;
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);
        return true;
    }
}

/// <summary>In-memory inbox for demo/test hosts.</summary>
public sealed class InMemoryInAppNotificationService : IInAppNotificationService
{
    private readonly ConcurrentDictionary<(string TenantCode, Guid Id), InAppNotification> _items = new();

    public Task PublishAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        string title,
        string body,
        string? url = null,
        CancellationToken cancellationToken = default)
    {
        var notification = new InAppNotification(
            Guid.NewGuid(),
            tenantCode,
            ownerId,
            ownerType,
            title,
            body,
            url,
            DateTimeOffset.UtcNow,
            null);
        _items[(tenantCode, notification.Id)] = notification;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<InAppNotification>> ListAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        bool unreadOnly = false,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InAppNotification>>(
            _items.Values
                .Where(item => item.TenantCode == tenantCode
                    && item.OwnerId == ownerId
                    && item.OwnerType == ownerType
                    && (!unreadOnly || !item.IsRead))
                .OrderByDescending(item => item.CreatedAt)
                .Take(Math.Clamp(take, 1, 200))
                .ToArray());

    public Task<bool> MarkReadAsync(
        string tenantCode,
        Guid ownerId,
        string ownerType,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        if (!_items.TryGetValue((tenantCode, notificationId), out var item)
            || item.OwnerId != ownerId
            || item.OwnerType != ownerType)
        {
            return Task.FromResult(false);
        }

        _items[(tenantCode, notificationId)] = item with { ReadAt = item.ReadAt ?? DateTimeOffset.UtcNow };
        return Task.FromResult(true);
    }
}
