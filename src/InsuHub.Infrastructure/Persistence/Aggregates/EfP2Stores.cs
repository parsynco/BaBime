using InsuHub.Application.Customers;
using InsuHub.Application.Experts;
using InsuHub.Application.Notifications;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

public sealed class EfCaseNoteStore(IAggregateRepository repository) : ICaseNoteStore
{
    public Task AddAsync(CaseNote note, string tenantCode, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);
        var state = new CaseNoteState
        {
            Id = note.Id == Guid.Empty ? Guid.NewGuid() : note.Id,
            TenantCode = tenantCode,
            OrderId = note.OrderId,
            AuthorId = note.AuthorId,
            AuthorName = note.AuthorName,
            Body = note.Body,
            CreatedAt = note.CreatedAt,
        };
        return repository.InsertAsync(AggregateMappings.ToRecord(state), cancellationToken);
    }

    public async Task<IReadOnlyList<CaseNote>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListByParentAsync(tenantCode, AggregateRecordTypes.CaseNote, AggregateMappings.StableId(orderId), cancellationToken).ConfigureAwait(false);
        return records
            .Select(AggregateMappings.ToCaseNote)
            .OrderBy(n => n.CreatedAt)
            .Select(n => new CaseNote(n.Id, n.OrderId, n.AuthorId, n.AuthorName, n.Body, n.CreatedAt))
            .ToArray();
    }
}

public sealed class EfSavedVehicleStore(IAggregateRepository repository) : ISavedVehicleStore
{
    public async Task<IReadOnlyList<SavedVehicle>> ListForCustomerAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListByOwnerAsync(tenantCode, AggregateRecordTypes.SavedVehicle, customerId, cancellationToken).ConfigureAwait(false);
        return records.Select(ToModel).OrderByDescending(v => v.UpdatedAt).ToArray();
    }

    public async Task<SavedVehicle?> FindAsync(string tenantCode, Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAsync(tenantCode, AggregateRecordTypes.SavedVehicle, vehicleId, cancellationToken).ConfigureAwait(false);
        if (record is null) return null;
        var model = ToModel(record);
        return model.CustomerId == customerId ? model : null;
    }

    public Task UpsertAsync(SavedVehicle vehicle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        var state = new SavedVehicleState
        {
            Id = vehicle.Id,
            TenantCode = vehicle.TenantCode,
            CustomerId = vehicle.CustomerId,
            Plate = vehicle.Plate,
            Nickname = vehicle.Nickname,
            OwnerNationalId = vehicle.OwnerNationalId,
            BirthYear = vehicle.BirthYear,
            Mobile = vehicle.Mobile,
            CreatedAt = vehicle.CreatedAt,
            UpdatedAt = vehicle.UpdatedAt,
        };
        return repository.UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken);
    }

    public async Task<bool> DeleteAsync(string tenantCode, Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default)
    {
        var existing = await FindAsync(tenantCode, customerId, vehicleId, cancellationToken).ConfigureAwait(false);
        if (existing is null) return false;
        await repository.DeleteAsync(tenantCode, AggregateRecordTypes.SavedVehicle, vehicleId, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static SavedVehicle ToModel(AggregateRecord record)
    {
        var s = AggregateMappings.ToSavedVehicle(record);
        return new SavedVehicle(s.Id, s.TenantCode, s.CustomerId, s.Plate, s.Nickname, s.OwnerNationalId, s.BirthYear, s.Mobile, s.CreatedAt, s.UpdatedAt);
    }
}

public sealed class EfRejectionReasonStore(IAggregateRepository repository) : IRejectionReasonStore
{
    private const string PlatformTenant = "platform";

    public async Task<IReadOnlyList<RejectionReason>> ListAsync(bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(PlatformTenant, AggregateRecordTypes.RejectionReason, cancellationToken).ConfigureAwait(false);
        var items = records.Select(ToModel);
        if (!includeInactive) items = items.Where(r => r.Active);
        return items.OrderBy(r => r.Code, StringComparer.Ordinal).ToArray();
    }

    public async Task<RejectionReason?> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var record = await repository.FindByNaturalKeyAsync(PlatformTenant, AggregateRecordTypes.RejectionReason, code, code, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ToModel(record);
    }

    public Task UpsertAsync(RejectionReason reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reason);
        var state = new RejectionReasonState
        {
            Id = reason.Id,
            TenantCode = PlatformTenant,
            Code = reason.Code,
            Title = reason.Title,
            Description = reason.Description,
            Active = reason.Active,
            CreatedAt = reason.CreatedAt,
            UpdatedAt = reason.UpdatedAt,
        };
        return repository.UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken);
    }

    private static RejectionReason ToModel(AggregateRecord record)
    {
        var s = AggregateMappings.ToRejectionReason(record);
        return new RejectionReason(s.Id, s.Code, s.Title, s.Description, s.Active, s.CreatedAt, s.UpdatedAt);
    }
}

public sealed class EfNotificationPreferenceStore(IAggregateRepository repository) : INotificationPreferenceStore
{
    public async Task<NotificationPreference?> FindAsync(string tenantCode, Guid ownerId, string ownerType, CancellationToken cancellationToken = default)
    {
        var key = $"{ownerType}:{ownerId:N}";
        var record = await repository.FindByNaturalKeyAsync(tenantCode, AggregateRecordTypes.NotificationPreference, ownerType, key, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ToModel(record);
    }

    public Task UpsertAsync(string tenantCode, NotificationPreference preference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preference);
        var id = Guid.NewGuid();
        var key = $"{preference.OwnerType}:{preference.OwnerId:N}";
        // deterministic id so upsert replaces the same record
        id = AggregateMappings.StableId($"{tenantCode}|{AggregateRecordTypes.NotificationPreference}|{key}");
        var state = new NotificationPreferenceState
        {
            Id = id,
            TenantCode = tenantCode,
            OwnerId = preference.OwnerId,
            OwnerType = preference.OwnerType,
            SmsEnabled = preference.SmsEnabled,
            EmailEnabled = preference.EmailEnabled,
            InAppEnabled = preference.InAppEnabled,
            UpdatedAt = preference.UpdatedAt,
        };
        return repository.UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken);
    }

    private static NotificationPreference ToModel(AggregateRecord record)
    {
        var s = AggregateMappings.ToNotificationPreference(record);
        return new NotificationPreference(s.OwnerId, s.OwnerType, s.SmsEnabled, s.EmailEnabled, s.InAppEnabled, s.UpdatedAt);
    }
}

public sealed class InMemoryCaseNoteStore : ICaseNoteStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (string TenantCode, CaseNote Note)> _notes = new();

    public Task AddAsync(CaseNote note, string tenantCode, CancellationToken cancellationToken = default)
    {
        _notes[note.Id] = (tenantCode, note);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CaseNote>> ListForOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CaseNote>>(_notes.Values
            .Where(entry => entry.TenantCode == tenantCode && entry.Note.OrderId == orderId)
            .Select(entry => entry.Note)
            .OrderBy(n => n.CreatedAt)
            .ToArray());
}

public sealed class InMemorySavedVehicleStore : ISavedVehicleStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, SavedVehicle> _items = new();

    public Task<IReadOnlyList<SavedVehicle>> ListForCustomerAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SavedVehicle>>(_items.Values.Where(v => v.TenantCode == tenantCode && v.CustomerId == customerId).OrderByDescending(v => v.UpdatedAt).ToArray());

    public Task<SavedVehicle?> FindAsync(string tenantCode, Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue(vehicleId, out var v) && v.TenantCode == tenantCode && v.CustomerId == customerId ? v : null);

    public Task UpsertAsync(SavedVehicle vehicle, CancellationToken cancellationToken = default)
    {
        _items[vehicle.Id] = vehicle;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string tenantCode, Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue(vehicleId, out var v) && v.TenantCode == tenantCode && v.CustomerId == customerId && _items.TryRemove(vehicleId, out _));
}

public sealed class InMemoryRejectionReasonStore : IRejectionReasonStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, RejectionReason> _items = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<RejectionReason>> ListAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RejectionReason>>(_items.Values.Where(r => includeInactive || r.Active).OrderBy(r => r.Code, StringComparer.Ordinal).ToArray());

    public Task<RejectionReason?> FindByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue(code, out var r) ? r : null);

    public Task UpsertAsync(RejectionReason reason, CancellationToken cancellationToken = default)
    {
        _items[reason.Code] = reason;
        return Task.CompletedTask;
    }
}

public sealed class InMemoryNotificationPreferenceStore : INotificationPreferenceStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, NotificationPreference> _items = new(StringComparer.Ordinal);

    public Task<NotificationPreference?> FindAsync(string tenantCode, Guid ownerId, string ownerType, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.TryGetValue(Key(tenantCode, ownerId, ownerType), out var p) ? p : null);

    public Task UpsertAsync(string tenantCode, NotificationPreference preference, CancellationToken cancellationToken = default)
    {
        _items[Key(tenantCode, preference.OwnerId, preference.OwnerType)] = preference;
        return Task.CompletedTask;
    }

    private static string Key(string tenantCode, Guid ownerId, string ownerType) => $"{tenantCode}|{ownerType}|{ownerId:N}";
}
