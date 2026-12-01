namespace Babimeh.Application.DiscountTransfers;

public sealed record PreservationCertificate(
    Guid Id,
    string TenantCode,
    string Code,
    string VerificationCode,
    string VehiclePlate,
    string OwnerNationalId,
    int DiscountPercent,
    DateTimeOffset IssuedAt);

public interface IPreservationCertificateStore
{
    Task<PreservationCertificate?> FindByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<PreservationCertificate?> FindByVerificationCodeAsync(string verificationCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PreservationCertificate>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default);
    Task IssueAsync(PreservationCertificate certificate, CancellationToken cancellationToken = default);
}

public interface IPreservationCertificateService
{
    Task<PreservationCertificate> IssueAsync(
        string tenantCode,
        string vehiclePlate,
        string ownerNationalId,
        int discountPercent,
        CancellationToken cancellationToken = default);

    Task<PreservationCertificate?> FindByCodeAsync(string code, CancellationToken cancellationToken = default);

    Task<PreservationCertificate?> FindByVerificationCodeAsync(string verificationCode, CancellationToken cancellationToken = default);
}
