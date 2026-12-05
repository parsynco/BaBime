using System.Diagnostics;

namespace InsuHub.Web.Diagnostics;

/// <summary>
/// Adds a stable trace id to every response and includes it in error payloads (NFR-OPS-001).
/// </summary>
public sealed class TraceIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Trace-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var traceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;
        context.TraceIdentifier = traceId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = traceId;
            return Task.CompletedTask;
        });

        await next(context).ConfigureAwait(false);
    }
}
