using System.Net;

namespace Babimeh.Web.Hosting;

/// <summary>
/// tenant Host.
/// </summary>
public static class TenantHost
{
    /// <summary>
    /// <c>demo-broker.babimeh.ir</c> <c>demo-broker</c> <c>null</c>.
    /// <c>demo-broker.localhost</c>.
    /// </summary>
    public static string? GetTenantCode(string host, string baseDomain)
    {
        var normalizedHost = (host ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
        if (normalizedHost.Length == 0
            || normalizedHost.Equals("localhost", StringComparison.Ordinal)
            || IPAddress.TryParse(normalizedHost, out _))
        {
            return null;
        }

        const string localhostSuffix = ".localhost";
        if (normalizedHost.EndsWith(localhostSuffix, StringComparison.Ordinal))
        {
            var label = normalizedHost[..^localhostSuffix.Length];
            return label.Length > 0 && !label.Contains('.', StringComparison.Ordinal) ? label : null;
        }

        var domain = (baseDomain ?? string.Empty).Trim().Trim('.').ToLowerInvariant();
        if (domain.Length == 0
            || normalizedHost.Equals(domain, StringComparison.Ordinal)
            || normalizedHost.Equals($"www.{domain}", StringComparison.Ordinal))
        {
            return null;
        }

        if (!normalizedHost.EndsWith($".{domain}", StringComparison.Ordinal))
        {
            return null;
        }

        var code = normalizedHost[..^(domain.Length + 1)];
        return code.Length > 0 && !code.Contains('.', StringComparison.Ordinal) ? code : null;
    }

    /// <summary>
    /// tenant.
    /// </summary>
    public static string BuildTenantUrl(
        HttpRequest request,
        string tenantCode,
        string baseDomain,
        string? notice = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var host = request.Host.Host.TrimEnd('.').ToLowerInvariant();
        var domain = (baseDomain ?? string.Empty).Trim().Trim('.').ToLowerInvariant();
        string baseHost;

        if (host.Equals("localhost", StringComparison.Ordinal)
            || host.EndsWith(".localhost", StringComparison.Ordinal)
            || IPAddress.TryParse(host, out _))
        {
            baseHost = host.Equals("localhost", StringComparison.Ordinal) ? host : "localhost";
        }
        else
        {
            baseHost = domain.Length > 0 ? domain : host;
        }

        var builder = new UriBuilder
        {
            Scheme = request.Scheme,
            Host = $"{tenantCode}.{baseHost}",
            Path = "/",
        };

        if (request.Host.Port is int port && port is not 80 and not 443)
        {
            builder.Port = port;
        }

        if (!string.IsNullOrWhiteSpace(notice))
        {
            builder.Query = $"notice={Uri.EscapeDataString(notice)}";
        }

        return builder.Uri.ToString();
    }
}
