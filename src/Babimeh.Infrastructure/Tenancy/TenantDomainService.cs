using System.Security.Cryptography;
using Babimeh.Application.Tenancy;
using Babimeh.Infrastructure.Persistence;
using Babimeh.Infrastructure.Persistence.Aggregates;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.Tenancy;

/// <summary>Durable custom domain ownership verification (FR-TNT-004).</summary>
public sealed partial class TenantDomainService(
    IAggregateRepository repository,
    ITenantDirectory tenants,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger<TenantDomainService> logger) : ITenantDomainService
{
    public async Task<TenantDomainStatus?> GetAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.TenantDomain, cancellationToken)
            .ConfigureAwait(false);
        var state = records
            .Select(AggregateMappings.ToTenantDomain)
            .OrderByDescending(item => item.VerifiedAt ?? item.CreatedAt)
            .FirstOrDefault();
        return state is null
            ? null
            : new TenantDomainStatus(state.Host, state.TenantCode, state.VerificationToken, state.CreatedAt, state.VerifiedAt);
    }

    public async Task<TenantDomainStatus> StartAsync(
        string tenantCode,
        string host,
        CancellationToken cancellationToken = default)
    {
        var normalized = TenantDomainRules.NormalizeHost(host)
            ?? throw new ArgumentException("Custom domain host is not valid.", nameof(host));

        var claimed = await repository
            .FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.TenantDomain, normalized, cancellationToken)
            .ConfigureAwait(false);
        if (claimed is not null && !string.Equals(claimed.TenantCode, tenantCode, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("This domain is already registered by another tenant.");
        }

        var existing = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.TenantDomain, cancellationToken)
            .ConfigureAwait(false);
        foreach (var record in existing)
        {
            await repository
                .DeleteAsync(record.TenantCode, record.RecordType, record.RecordId, cancellationToken)
                .ConfigureAwait(false);
        }

        var now = timeProvider.GetUtcNow();
        var state = new TenantDomainState
        {
            Host = normalized,
            TenantCode = tenantCode,
            VerificationToken = $"babimeh-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}",
            CreatedAt = now,
        };
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);

        return new TenantDomainStatus(state.Host, tenantCode, state.VerificationToken, now, null);
    }

    public async Task<TenantDomainResult> VerifyAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var status = await GetAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (status is null)
        {
            return TenantDomainResult.Fail("DOMAIN_NOT_FOUND", "ابتدا دامنه را ثبت کنید.");
        }

        string body;
        try
        {
            using var client = httpClientFactory.CreateClient("tenant-domain");
            client.Timeout = TimeSpan.FromSeconds(10);
            using var response = await client
                .GetAsync($"https://{status.Host}{TenantDomainRules.VerificationPath}", cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return TenantDomainResult.Fail(
                    "DOMAIN_VERIFICATION_FAILED",
                    "فایل تأیید در دامنه پیدا نشد. مقدار توکن را در مسیر مشخص‌شده قرار دهید.");
            }

            body = (await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)).Trim();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            LogVerifyFailure(logger, status.Host, ex);
            return TenantDomainResult.Fail(
                "DOMAIN_UNREACHABLE",
                "دامنه در دسترس نیست یا گواهی TLS معتبر ندارد.");
        }

        if (!string.Equals(body, status.VerificationToken, StringComparison.Ordinal))
        {
            return TenantDomainResult.Fail(
                "DOMAIN_TOKEN_MISMATCH",
                "محتوای فایل تأیید با توکن این دامنه یکسان نیست.");
        }

        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.TenantDomain, cancellationToken)
            .ConfigureAwait(false);
        var record = records.FirstOrDefault(item =>
            string.Equals(AggregateMappings.ToTenantDomain(item).Host, status.Host, StringComparison.Ordinal));
        if (record is null)
        {
            return TenantDomainResult.Fail("DOMAIN_NOT_FOUND", "ابتدا دامنه را ثبت کنید.");
        }

        var state = AggregateMappings.ToTenantDomain(record);
        state.VerifiedAt ??= timeProvider.GetUtcNow();
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);

        var tenant = await tenants.FindByCodeAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (tenant is not null)
        {
            tenant.CustomDomain = state.Host;
            await tenants.UpdateAsync(tenant, cancellationToken).ConfigureAwait(false);
        }

        return TenantDomainResult.Ok();
    }

    public async Task RemoveAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var records = await repository
            .ListAsync(tenantCode, AggregateRecordTypes.TenantDomain, cancellationToken)
            .ConfigureAwait(false);
        foreach (var record in records)
        {
            await repository
                .DeleteAsync(record.TenantCode, record.RecordType, record.RecordId, cancellationToken)
                .ConfigureAwait(false);
        }

        var tenant = await tenants.FindByCodeAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (tenant is not null && tenant.CustomDomain is not null)
        {
            tenant.CustomDomain = null;
            await tenants.UpdateAsync(tenant, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<string?> ResolveTenantAsync(string host, CancellationToken cancellationToken = default)
    {
        var normalized = TenantDomainRules.NormalizeHost(host);
        if (normalized is null)
        {
            return null;
        }

        var record = await repository
            .FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.TenantDomain, normalized, cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return null;
        }

        var state = AggregateMappings.ToTenantDomain(record);
        return state.VerifiedAt is null ? null : state.TenantCode;
    }

    [LoggerMessage(EventId = 5080, Level = LogLevel.Warning,
        Message = "Could not verify custom domain {Host}.")]
    private static partial void LogVerifyFailure(ILogger logger, string host, Exception exception);
}

/// <summary>Custom domains need durable storage; demo hosts do not resolve them.</summary>
public sealed class NullTenantDomainService : ITenantDomainService
{
    public Task<TenantDomainStatus?> GetAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<TenantDomainStatus?>(null);

    public Task<TenantDomainStatus> StartAsync(
        string tenantCode,
        string host,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Custom domains require the durable database store.");

    public Task<TenantDomainResult> VerifyAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult(TenantDomainResult.Fail("DOMAIN_NOT_SUPPORTED", "دامنه اختصاصی در حالت نمایشی فعال نیست."));

    public Task RemoveAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<string?> ResolveTenantAsync(string host, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
