using InsuHub.Application.DiscountTransfers;
using InsuHub.Infrastructure.Persistence.Aggregates;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

public sealed class EfPreservationCertificateStore(IAggregateRepository repository) : IPreservationCertificateStore
{
    public async Task<PreservationCertificate?> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var record = await repository.FindByNaturalKeyAsync("platform", AggregateRecordTypes.PreservationCertificate, null, code, cancellationToken).ConfigureAwait(false);
        // tenant-scoped fallback: search all? Use platform natural key first; if not found, scan tenant records is not available here.
        if (record is null)
        {
            // try platform tenant already; nothing else
        }
        return record is null ? null : ToModel(record);
    }

    public async Task<PreservationCertificate?> FindByVerificationCodeAsync(string verificationCode, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verificationCode);
        var record = await repository.FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.PreservationCertificate, verificationCode, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ToModel(record);
    }

    public async Task<IReadOnlyList<PreservationCertificate>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(tenantCode, AggregateRecordTypes.PreservationCertificate, cancellationToken).ConfigureAwait(false);
        return records.Select(ToModel).OrderByDescending(c => c.IssuedAt).ToArray();
    }

    public Task IssueAsync(PreservationCertificate certificate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        var state = new PreservationCertificateState
        {
            Id = certificate.Id,
            TenantCode = certificate.TenantCode,
            Code = certificate.Code,
            VehiclePlate = certificate.VehiclePlate,
            OwnerNationalId = certificate.OwnerNationalId,
            DiscountPercent = certificate.DiscountPercent,
            IssuedAt = certificate.IssuedAt,
            VerificationCode = certificate.VerificationCode,
        };
        return repository.UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken);
    }

    private static PreservationCertificate ToModel(AggregateRecord record)
    {
        var s = AggregateMappings.ToPreservationCertificate(record);
        return new PreservationCertificate(s.Id, s.TenantCode, s.Code, s.VerificationCode, s.VehiclePlate, s.OwnerNationalId, s.DiscountPercent, s.IssuedAt);
    }
}

public sealed class InMemoryPreservationCertificateStore : IPreservationCertificateStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, PreservationCertificate> _byCode = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, PreservationCertificate> _byVerification = new(StringComparer.Ordinal);

    public Task<PreservationCertificate?> FindByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult(_byCode.TryGetValue(code, out var c) ? c : null);

    public Task<PreservationCertificate?> FindByVerificationCodeAsync(string verificationCode, CancellationToken cancellationToken = default) =>
        Task.FromResult(_byVerification.TryGetValue(verificationCode, out var c) ? c : null);

    public Task<IReadOnlyList<PreservationCertificate>> ListForTenantAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PreservationCertificate>>(_byCode.Values.Where(c => c.TenantCode == tenantCode).OrderByDescending(c => c.IssuedAt).ToArray());

    public Task IssueAsync(PreservationCertificate certificate, CancellationToken cancellationToken = default)
    {
        _byCode[certificate.Code] = certificate;
        _byVerification[certificate.VerificationCode] = certificate;
        return Task.CompletedTask;
    }
}
