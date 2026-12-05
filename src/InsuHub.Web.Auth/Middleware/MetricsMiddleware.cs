using System.Diagnostics;
using InsuHub.Infrastructure.Observability;
using Microsoft.AspNetCore.Http;

namespace InsuHub.Web.Middleware;

public sealed class MetricsMiddleware(RequestDelegate next, MetricsRegistry registry)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var start = Stopwatch.GetTimestamp();
        var labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["method"] = context.Request.Method,
            ["path"] = context.Request.Path.Value ?? "/",
        };

        await next(context).ConfigureAwait(false);

        var elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        labels["status"] = context.Response.StatusCode.ToString(System.Globalization.CultureInfo.InvariantCulture);

        registry.IncrementCounter("http_requests_total", 1, labels);
        registry.ObserveHistogram("http_request_duration_seconds", elapsed, labels);

        if (context.Response.StatusCode >= 500)
        {
            registry.IncrementCounter("http_server_errors_total", 1, labels);
        }
    }
}
