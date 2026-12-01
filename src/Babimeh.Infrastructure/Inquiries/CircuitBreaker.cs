using System.Collections.Concurrent;

namespace Babimeh.Infrastructure.Inquiries;

public enum CircuitState
{
    Closed = 0,
    Open = 1,
    HalfOpen = 2,
}

/// <summary>
/// Circuit Breaker thread-safe.
///: <c>CircuitMinimumSamples</c>
/// <c>CircuitOpenSeconds</c> opens.
/// (Half-Open).
/// </summary>
public sealed class CircuitBreaker(
    VerificationResilienceOptions options,
    TimeProvider timeProvider,
    Action<CircuitState, CircuitState, DateTimeOffset>? onStateChanged = null)
{
    private readonly Queue<(DateTimeOffset At, bool Success)> _samples = new();
    private readonly object _gate = new();
    private CircuitState _state = CircuitState.Closed;
    private DateTimeOffset _openedUntil;
    private bool _trialInFlight;

    public CircuitState State
    {
        get
        {
            lock (_gate)
            {
                return CurrentState(timeProvider.GetUtcNow());
            }
        }
    }

    /// <summary> Half-Open.</summary>
    public bool TryAcquire()
    {
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            switch (CurrentState(now))
            {
                case CircuitState.Closed:
                    return true;

                case CircuitState.Open:
                    return false;

                default:
                    if (_trialInFlight) return false;
                    _trialInFlight = true;
                    return true;
            }
        }
    }

    /// <summary> (<see cref="TryAcquire"/>).</summary>
    public void Record(bool success)
    {
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();

            if (_state == CircuitState.HalfOpen)
            {
                _trialInFlight = false;
                _samples.Clear();
                if (success)
                {
                    SetState(CircuitState.Closed, now);
                }
                else
                {
                    SetState(CircuitState.Open, now);
                    _openedUntil = now + options.OpenDuration;
                }

                return;
            }

            _samples.Enqueue((now, success));
            Prune(now);

            if (_state != CircuitState.Closed || _samples.Count < options.MinimumSamples)
            {
                return;
            }

            var failures = _samples.Count(s => !s.Success);
            var failureRate = failures * 100 / _samples.Count;
            if (failureRate >= options.FailureRatePercent)
            {
                SetState(CircuitState.Open, now);
                _openedUntil = now + options.OpenDuration;
            }
        }
    }

    private CircuitState CurrentState(DateTimeOffset now)
    {
        if (_state != CircuitState.Open) return _state;

        if (now < _openedUntil) return CircuitState.Open;

        SetState(CircuitState.HalfOpen, now);
        _trialInFlight = false;
        return CircuitState.HalfOpen;
    }

    private void SetState(CircuitState state, DateTimeOffset now)
    {
        if (_state == state)
        {
            return;
        }

        var previous = _state;
        _state = state;
        onStateChanged?.Invoke(previous, state, now);
    }

    private void Prune(DateTimeOffset now)
    {
        var threshold = now - options.Window;
        while (_samples.Count > 0 && _samples.Peek().At < threshold)
        {
            _samples.Dequeue();
        }
    }
}

/// <summary>FR-ADM-013: circuit states plus a 24-hour transition history.</summary>
public sealed record CircuitStateChange(
    Domain.Inquiries.VerificationServiceKind Kind,
    CircuitState From,
    CircuitState To,
    DateTimeOffset At);

/// <summary> Circuit Breaker.</summary>
public sealed class CircuitBreakerRegistry(VerificationResilienceOptions options, TimeProvider timeProvider)
{
    private const int MaxHistory = 1_000;
    private readonly ConcurrentDictionary<Domain.Inquiries.VerificationServiceKind, CircuitBreaker> _breakers = new();
    private readonly ConcurrentQueue<CircuitStateChange> _history = new();

    public CircuitBreaker For(Domain.Inquiries.VerificationServiceKind kind) =>
        _breakers.GetOrAdd(kind, _ => new CircuitBreaker(
            options,
            timeProvider,
            (from, to, at) =>
            {
                _history.Enqueue(new CircuitStateChange(kind, from, to, at));
                while (_history.Count > MaxHistory)
                {
                    _history.TryDequeue(out CircuitStateChange? _);
                }
            }));

    public IReadOnlyDictionary<Domain.Inquiries.VerificationServiceKind, CircuitState> Snapshot() =>
        _breakers.ToDictionary(pair => pair.Key, pair => pair.Value.State);

    public IReadOnlyList<CircuitStateChange> History(DateTimeOffset since) =>
        _history.Where(change => change.At >= since).OrderByDescending(change => change.At).ToArray();
}
