using System.Security.Cryptography;
using Babimeh.Application.DiscountTransfers;

namespace Babimeh.Infrastructure.DiscountTransfers;

public sealed class PreservationCertificateService(
    IPreservationCertificateStore store,
    TimeProvider timeProvider) : IPreservationCertificateService
{
    public async Task<PreservationCertificate> IssueAsync(
        string tenantCode,
        string vehiclePlate,
        string ownerNationalId,
        int discountPercent,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(vehiclePlate);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerNationalId);
        if (discountPercent is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(discountPercent));
        }

        var now = timeProvider.GetUtcNow();
        var code = $"PC-{now:yyyyMMdd}-{RandomNumberGenerator.GetInt32(100000, 999999)}";
        var verification = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var cert = new PreservationCertificate(
            Guid.NewGuid(),
            tenantCode.Trim().ToLowerInvariant(),
            code,
            verification,
            vehiclePlate.Trim(),
            ownerNationalId.Trim(),
            discountPercent,
            now);

        await store.IssueAsync(cert, cancellationToken).ConfigureAwait(false);
        return cert;
    }

    public Task<PreservationCertificate?> FindByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        store.FindByCodeAsync(code, cancellationToken);

    public Task<PreservationCertificate?> FindByVerificationCodeAsync(string verificationCode, CancellationToken cancellationToken = default) =>
        store.FindByVerificationCodeAsync(verificationCode, cancellationToken);
}
