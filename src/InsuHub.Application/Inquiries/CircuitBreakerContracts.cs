using InsuHub.Domain.Inquiries;

namespace InsuHub.Application.Inquiries;

public enum CircuitState
{
    Closed,
    Open,
    HalfOpen,
}

/// <summary>FR-ADM-013: circuit states plus a 24-hour transition history.</summary>
public sealed record CircuitStateChange(
    VerificationServiceKind Kind,
    CircuitState From,
    CircuitState To,
    DateTimeOffset At);

public interface ICircuitBreakerSnapshot
{
    IReadOnlyDictionary<VerificationServiceKind, CircuitState> Snapshot();
    IReadOnlyList<CircuitStateChange> History(DateTimeOffset since);
}
