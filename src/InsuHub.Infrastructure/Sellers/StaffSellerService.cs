using InsuHub.Application.Identity;
using InsuHub.Application.Sellers;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;

namespace InsuHub.Infrastructure.Sellers;

public sealed class StaffSellerService(
    IStaffDirectory staff,
    IStaffPasswordHasher hasher,
    IAggregateRepository repository,
    TimeProvider timeProvider) : ISellerService
{
    public async Task<IReadOnlyList<SellerView>> ListAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var users = await staff.ListForTenantAsync(normalized, cancellationToken).ConfigureAwait(false);
        return users
            .Where(u => u.Role == StaffRoles.Seller)
            .Select(u => new SellerView(u.Id, u.TenantCode ?? normalized, u.Email, u.DisplayName, u.Status.ToString(), u.CreatedAt))
            .OrderByDescending(u => u.CreatedAt)
            .ToList();
    }

    public async Task<SellerView> CreateAsync(CreateSellerCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantCode = (command.TenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var email = StaffUser.NormalizeEmail(command.Email);
        if (email.Length is 0 or > 254 || !email.Contains('@', StringComparison.Ordinal))
            throw new ArgumentException("Email is invalid.", nameof(command));
        var displayName = (command.DisplayName ?? string.Empty).Trim();
        if (displayName.Length is < 2 or > 200)
            throw new ArgumentException("Display name is invalid.", nameof(command));
        if (string.IsNullOrWhiteSpace(command.Password) || command.Password.Length < 10)
            throw new ArgumentException("Password is too short.", nameof(command));

        if (await staff.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false) is not null)
            throw new InvalidOperationException("A user with this email already exists.");

        var user = StaffUser.Create(
            email,
            displayName,
            hasher.Hash(command.Password),
            StaffRoles.Seller,
            tenantCode,
            StaffUserStatus.Active,
            createdAt: timeProvider.GetUtcNow());

        await staff.AddAsync(user, cancellationToken).ConfigureAwait(false);
        return new SellerView(user.Id, tenantCode, user.Email, user.DisplayName, user.Status.ToString(), user.CreatedAt);
    }

    public async Task SuspendAsync(string tenantCode, Guid sellerId, CancellationToken cancellationToken = default)
    {
        var user = await staff.FindByIdAsync(sellerId, cancellationToken).ConfigureAwait(false);
        if (user is null || !string.Equals(user.TenantCode, (tenantCode ?? string.Empty).Trim().ToLowerInvariant(), StringComparison.Ordinal) || user.Role != StaffRoles.Seller)
            throw new InvalidOperationException("Seller not found.");
        user.Suspend();
        await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async Task ActivateAsync(string tenantCode, Guid sellerId, CancellationToken cancellationToken = default)
    {
        var user = await staff.FindByIdAsync(sellerId, cancellationToken).ConfigureAwait(false);
        if (user is null || !string.Equals(user.TenantCode, (tenantCode ?? string.Empty).Trim().ToLowerInvariant(), StringComparison.Ordinal) || user.Role != StaffRoles.Seller)
            throw new InvalidOperationException("Seller not found.");
        if (user.Status == StaffUserStatus.Suspended) user.Activate();
        await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InsuHub.Domain.Identity.CustomerUser>> ListCustomersAsync(string tenantCode, Guid? sellerId, CancellationToken cancellationToken = default)
    {
        var normalized = (tenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var records = await repository.ListAsync(normalized, AggregateRecordTypes.CustomerUser, cancellationToken).ConfigureAwait(false);
        var customers = records.Select(AggregateMappings.ToCustomerUser).ToList();
        if (sellerId is { } sid)
        {
            customers = customers.Where(c => c.SellerId == sid).ToList();
        }
        return customers;
    }

    public async Task<InsuHub.Domain.Identity.CustomerUser> RegisterCustomerAsync(RegisterSellerCustomerCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var tenantCode = (command.TenantCode ?? string.Empty).Trim().ToLowerInvariant();
        var phone = CustomerUser.NormalizePhone(command.PhoneNumber);
        if (!CustomerUser.IsValidIranMobile(phone))
            throw new ArgumentException("Phone number is invalid.", nameof(command));

        var nationalCode = string.IsNullOrWhiteSpace(command.NationalCode) ? null : command.NationalCode.Trim();

        // Dedup by national code first (doc 8), then phone.
        var allRecords = await repository.ListAsync(tenantCode, AggregateRecordTypes.CustomerUser, cancellationToken).ConfigureAwait(false);
        var allCustomers = allRecords.Select(AggregateMappings.ToCustomerUser).ToList();

        CustomerUser? existingCustomer = null;
        if (!string.IsNullOrWhiteSpace(nationalCode))
        {
            existingCustomer = allCustomers.FirstOrDefault(c =>
                !string.IsNullOrWhiteSpace(c.NationalCode) &&
                string.Equals(c.NationalCode, nationalCode, StringComparison.Ordinal));
        }
        if (existingCustomer is null)
        {
            existingCustomer = allCustomers.FirstOrDefault(c =>
                string.Equals(c.PhoneNumber, phone, StringComparison.Ordinal));
        }

        if (existingCustomer is not null)
        {
            if (command.SellerId is { } sid && existingCustomer.SellerId is null)
            {
                existingCustomer.SellerId = sid;
            }
            if (!string.IsNullOrWhiteSpace(nationalCode) && string.IsNullOrWhiteSpace(existingCustomer.NationalCode))
            {
                existingCustomer.NationalCode = nationalCode;
            }
            await repository.UpsertAsync(AggregateMappings.ToRecord(existingCustomer), cancellationToken).ConfigureAwait(false);
            return existingCustomer;
        }

        var customer = new CustomerUser
        {
            TenantCode = tenantCode,
            PhoneNumber = phone,
            DisplayName = string.IsNullOrWhiteSpace(command.DisplayName) ? null : command.DisplayName.Trim(),
            Email = string.IsNullOrWhiteSpace(command.Email) ? null : command.Email.Trim(),
            SellerId = command.SellerId,
            NationalCode = nationalCode,
            CreatedAt = timeProvider.GetUtcNow(),
        };

        await repository.InsertAsync(AggregateMappings.ToRecord(customer), cancellationToken).ConfigureAwait(false);
        return customer;
    }
}