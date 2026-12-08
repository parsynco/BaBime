using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using InsuHub.Application.Tenancy;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Tenancy;

/// <summary>Durable custom domain ownership verification (FR-TNT-004).</summary>
public sealed partial class TenantDomainService(
    IAggregateRepository repository,
    ITenantDirectory tenants,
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
            VerificationToken = $"insuhub-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}",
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

        var host = TenantDomainRules.NormalizeHost(status.Host);
        if (host is null)
        {
            return TenantDomainResult.Fail("DOMAIN_INVALID", "دامنه ثبت‌شده معتبر نیست.");
        }

        IReadOnlyList<IPAddress> addresses;
        try
        {
            addresses = await ResolvePublicAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidOperationException or SocketException or ArgumentException)
        {
            LogVerifyFailure(logger, host, ex);
            return TenantDomainResult.Fail(
                "DOMAIN_UNREACHABLE",
                "دامنه در دسترس نیست یا به نشانی مجاز عمومی resolve نمی‌شود.");
        }

        string body;
        try
        {
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ConnectCallback = async (context, token) =>
                {
                    Exception? last = null;
                    foreach (var address in addresses)
                    {
                        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                        try
                        {
                            await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), token).ConfigureAwait(false);
                            return new NetworkStream(socket, ownsSocket: true);
                        }
                        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
                        {
                            socket.Dispose();
                            last = ex;
                            if (ex is OperationCanceledException)
                            {
                                throw;
                            }
                        }
                    }

                    throw last ?? new SocketException((int)SocketError.HostNotFound);
                },
            };
            using var client = new HttpClient(handler, disposeHandler: true);
            client.Timeout = TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize = 16 * 1024;
            using var response = await client
                .GetAsync($"https://{host}{TenantDomainRules.VerificationPath}", HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return TenantDomainResult.Fail(
                    "DOMAIN_VERIFICATION_FAILED",
                    "فایل تأیید در دامنه پیدا نشد. مقدار توکن را در مسیر مشخص‌شده قرار دهید.");
            }

            body = await ReadVerificationBodyAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            LogVerifyFailure(logger, host, ex);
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

    private static async Task<IReadOnlyList<IPAddress>> ResolvePublicAddressesAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            if (!IsPublicAddress(literal))
            {
                throw new InvalidOperationException("Domain resolves to a non-public address.");
            }

            return [literal];
        }

        // Reject single-label or suspicious local names defensively (NormalizeHost already requires a dot).
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Domain is not allowed.");
        }

        var resolved = await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        if (resolved.Length == 0)
        {
            throw new InvalidOperationException("Domain did not resolve to any address.");
        }

        foreach (var address in resolved)
        {
            if (!IsPublicAddress(address))
            {
                throw new InvalidOperationException("Domain resolves to a non-public address.");
            }
        }

        // Deduplicate while preserving order.
        return resolved.Distinct().ToArray();
    }

    private static bool IsPublicAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            // 0.0.0.0/8 (current network / unspecified-like)
            if (bytes[0] == 0) return false;
            // 10.0.0.0/8
            if (bytes[0] == 10) return false;
            // 100.64.0.0/10 (CGNAT)
            if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) return false;
            // 127.0.0.0/8 loopback
            if (bytes[0] == 127) return false;
            // 169.254.0.0/16 link-local
            if (bytes[0] == 169 && bytes[1] == 254) return false;
            // 172.16.0.0/12 private
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return false;
            // 192.168.0.0/16 private
            if (bytes[0] == 192 && bytes[1] == 168) return false;
            // 198.18.0.0/15 benchmarking
            if (bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19)) return false;
            // 224.0.0.0/4 multicast, 240.0.0.0/4 reserved
            if (bytes[0] >= 224) return false;
            // 192.0.2.0/24, 198.51.100.0/24, 203.0.113.0/24 documentation
            if (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 2) return false;
            if (bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100) return false;
            if (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113) return false;
            // 192.0.0.0/24 IETF protocol assignments (includes DS-Lite etc.)
            if (bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 0) return false;
            // 255.255.255.255 broadcast
            if (bytes[0] == 255 && bytes[1] == 255 && bytes[2] == 255 && bytes[3] == 255) return false;
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast)
            {
                return false;
            }

            // :: unspecified
            if (address.Equals(IPAddress.IPv6None)) return false;
            // fc00::/7 unique local
            if ((bytes[0] & 0xFE) == 0xFC) return false;
            // 2001:db8::/32 documentation
            if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8) return false;
            // 2002::/16 6to4 - can embed private IPv4; block to be safe
            if (bytes[0] == 0x20 && bytes[1] == 0x02) return false;
            // 64:ff9b::/96 NAT64 well-known prefix can embed IPv4; validate embedded IPv4.
            if (bytes[0] == 0x00 && bytes[1] == 0x64 && bytes[2] == 0xff && bytes[3] == 0x9b
                && bytes[4] == 0 && bytes[5] == 0 && bytes[6] == 0 && bytes[7] == 0
                && bytes[8] == 0 && bytes[9] == 0 && bytes[10] == 0 && bytes[11] == 0)
            {
                return IsPublicAddress(new IPAddress(new[] { bytes[12], bytes[13], bytes[14], bytes[15] }));
            }

            // Only allow global unicast (2000::/3)
            if ((bytes[0] & 0xE0) != 0x20) return false;
            return true;
        }

        return false;
    }

    private static async Task<string> ReadVerificationBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        const int maxBytes = 4 * 1024;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[maxBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        if (total > maxBytes)
        {
            throw new InvalidOperationException("Verification response is too large.");
        }

        return System.Text.Encoding.UTF8.GetString(buffer, 0, total).Trim();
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
