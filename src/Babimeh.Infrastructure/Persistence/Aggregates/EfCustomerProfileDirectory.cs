using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;

namespace Babimeh.Infrastructure.Persistence.Aggregates;

public sealed class EfCustomerProfileDirectory(IAggregateRepository repository) : ICustomerProfileDirectory
{
    public async Task<CustomerUser?> FindAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var record = await repository
            .FindAsync(tenantCode, AggregateRecordTypes.CustomerUser, customerId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToCustomerUser(record);
    }

    public async Task<CustomerUser?> FindByPhoneAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default)
    {
        var normalized = CustomerUser.NormalizePhone(phoneNumber);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        var record = await repository
            .FindByNaturalKeyAsync(tenantCode, AggregateRecordTypes.CustomerUser, null, normalized, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AggregateMappings.ToCustomerUser(record);
    }

    public async Task SaveAsync(CustomerUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(user), cancellationToken)
            .ConfigureAwait(false);
    }
}
