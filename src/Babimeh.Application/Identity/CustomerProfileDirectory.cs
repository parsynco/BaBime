using Babimeh.Domain.Identity;

namespace Babimeh.Application.Identity;

/// <summary>
/// Read access to customer profiles for document delivery and receipts (FR-POL-004, FR-PAY-005).
/// </summary>
public interface ICustomerProfileDirectory
{
    Task<CustomerUser?> FindAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default);

    Task<CustomerUser?> FindByPhoneAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default);

    Task SaveAsync(CustomerUser user, CancellationToken cancellationToken = default);
}

/// <summary>Used when no database is configured; customer profiles then live only in memory.</summary>
public sealed class NullCustomerProfileDirectory : ICustomerProfileDirectory
{
    public Task<CustomerUser?> FindAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<CustomerUser?>(null);

    public Task<CustomerUser?> FindByPhoneAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<CustomerUser?>(null);

    public Task SaveAsync(CustomerUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.CompletedTask;
    }
}
