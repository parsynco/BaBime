namespace InsuHub.Application.Sellers;

public sealed record SellerView(
    Guid Id,
    string TenantCode,
    string Email,
    string DisplayName,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record CreateSellerCommand(
    string TenantCode,
    string Email,
    string DisplayName,
    string Password,
    string? Actor);

public sealed record RegisterSellerCustomerCommand(
    string TenantCode,
    Guid SellerId,
    string PhoneNumber,
    string? DisplayName,
    string? Email,
    string? NationalCode = null);

public interface ISellerService
{
    Task<IReadOnlyList<SellerView>> ListAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<SellerView> CreateAsync(CreateSellerCommand command, CancellationToken cancellationToken = default);

    Task SuspendAsync(string tenantCode, Guid sellerId, CancellationToken cancellationToken = default);

    Task ActivateAsync(string tenantCode, Guid sellerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InsuHub.Domain.Identity.CustomerUser>> ListCustomersAsync(
        string tenantCode,
        Guid? sellerId,
        CancellationToken cancellationToken = default);

    Task<InsuHub.Domain.Identity.CustomerUser> RegisterCustomerAsync(
        RegisterSellerCustomerCommand command,
        CancellationToken cancellationToken = default);
}