namespace Babimeh.Application.Customers;

public sealed record SavedVehicle(
    Guid Id,
    string TenantCode,
    Guid CustomerId,
    string Plate,
    string? Nickname,
    string? OwnerNationalId,
    int? BirthYear,
    string? Mobile,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public interface ISavedVehicleStore
{
    Task<IReadOnlyList<SavedVehicle>> ListForCustomerAsync(string tenantCode, Guid customerId, CancellationToken cancellationToken = default);
    Task<SavedVehicle?> FindAsync(string tenantCode, Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default);
    Task UpsertAsync(SavedVehicle vehicle, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(string tenantCode, Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default);
}
