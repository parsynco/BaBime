using Babimeh.Application.Inquiries;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.Inquiries;

/// <summary>
/// timeout retry + jitter
/// Circuit Breaker.
/// <see cref="VerificationFailure.Transient"/>
/// degrade (NFR-AVL-005).
/// </summary>
public sealed partial class VerificationInvoker(
    CircuitBreakerRegistry breakers,
    VerificationResilienceOptions options,
    TimeProvider timeProvider,
    ILogger<VerificationInvoker> logger)
{
    public async Task<VerificationOutcome> InvokeAsync(
        IVerificationAdapter adapter,
        VerificationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(request);

        var breaker = breakers.For(adapter.Kind);
        var attempts = options.Attempts;
        VerificationOutcome? last = null;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            if (!breaker.TryAcquire())
            {
                LogCircuitOpen(logger, adapter.Kind);
                return CircuitOpen(adapter.Kind, last);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.Timeout);

            try
            {
                var outcome = await adapter.VerifyAsync(request, timeout.Token).ConfigureAwait(false);

                if (outcome.Succeeded || outcome.Failure != VerificationFailure.Transient)
                {
                    // () provider.
                    breaker.Record(true);
                    return outcome;
                }

                breaker.Record(false);
                last = outcome;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                breaker.Record(false);
                last = Unavailable(adapter.Kind, "VERIFICATION_TIMEOUT", "سرویس استعلام در زمان مجاز پاسخ نداد.");
                LogTimeout(logger, adapter.Kind, attempt);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                breaker.Record(false);
                last = Unavailable(adapter.Kind, "VERIFICATION_ERROR", "خطای ارتباط با سرویس استعلام رخ داد.");
                LogTransportFailure(logger, adapter.Kind, attempt, ex);
            }

            if (attempt < attempts)
            {
                await DelayAsync(attempt, cancellationToken).ConfigureAwait(false);
            }
        }

        return last ?? Unavailable(adapter.Kind, "VERIFICATION_UNAVAILABLE", "سرویس استعلام در دسترس نیست.");
    }

    private async Task DelayAsync(int attempt, CancellationToken cancellationToken)
    {
        var exponential = options.RetryBaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1);
        var jitter = Random.Shared.Next(0, 100);
        var delay = TimeSpan.FromMilliseconds(Math.Min(exponential + jitter, 5000));

        try
        {
            await Task.Delay(delay, timeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            //.
        }
    }

    private static VerificationOutcome CircuitOpen(Domain.Inquiries.VerificationServiceKind kind, VerificationOutcome? last) =>
        new(
            false,
            last?.Provider ?? kind.ToString(),
            last?.Data ?? new Dictionary<string, string>(),
            "INTEGRATION_CIRCUIT_OPEN",
            "سرویس استعلام موقتاً از دسترس خارج شده است؛ چند دقیقه بعد دوباره تلاش کنید.",
            VerificationFailure.Transient);

    private static VerificationOutcome Unavailable(Domain.Inquiries.VerificationServiceKind kind, string code, string message) =>
        new(false, kind.ToString(), new Dictionary<string, string>(), code, message, VerificationFailure.Transient);

    [LoggerMessage(EventId = 3020, Level = LogLevel.Warning,
        Message = "Circuit breaker open for {Kind}; request rejected without calling provider.")]
    private static partial void LogCircuitOpen(ILogger logger, Domain.Inquiries.VerificationServiceKind kind);

    [LoggerMessage(EventId = 3021, Level = LogLevel.Warning,
        Message = "Timeout calling {Kind} provider (attempt {Attempt}).")]
    private static partial void LogTimeout(ILogger logger, Domain.Inquiries.VerificationServiceKind kind, int attempt);

    [LoggerMessage(EventId = 3022, Level = LogLevel.Error,
        Message = "Transport failure calling {Kind} provider (attempt {Attempt}).")]
    private static partial void LogTransportFailure(ILogger logger, Domain.Inquiries.VerificationServiceKind kind, int attempt, Exception exception);
}
