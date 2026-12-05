using System.Collections.Concurrent;
using InsuHub.Application.Inquiries;

namespace InsuHub.Infrastructure.Inquiries;

/// <summary>
/// In-memory per-national-ID inquiry throttle (NFR-SEC-008): 20 inquiries per hour per national ID.
/// Multi-instance deployments need a shared store (Redis/DB) to enforce globally.
/// </summary>
public sealed class InMemoryInquiryRateLimiter(TimeProvider timeProvider, int limitPerHour = 20) : IInquiryRateLimiter
{
    private readonly ConcurrentDictionary<string, Window> _windows = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public bool TryAcquire(string nationalId)
    {
        var key = Normalize(nationalId);
        if (string.IsNullOrWhiteSpace(key)) return true;

        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            if (!_windows.TryGetValue(key, out var w) || now - w.WindowStart >= TimeSpan.FromHours(1))
            {
                w = new Window(now, 0);
            }

            if (w.Count >= limitPerHour)
            {
                _windows[key] = w;
                return false;
            }

            _windows[key] = w with { Count = w.Count + 1 };
            return true;
        }
    }

    private static string Normalize(string? nationalId) =>
        string.IsNullOrWhiteSpace(nationalId) ? string.Empty : new string(nationalId.Where(char.IsDigit).ToArray());

    private sealed record Window(DateTimeOffset WindowStart, int Count);
}
