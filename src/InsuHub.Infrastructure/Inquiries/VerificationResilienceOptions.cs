namespace InsuHub.Infrastructure.Inquiries;

/// <summary>
/// (..):
/// timeout Circuit Breaker.
/// </summary>
public sealed class VerificationResilienceOptions
{
    public const string SectionName = "Verification:Resilience";

    /// <summary>timeout ().</summary>
    public int TimeoutSeconds { get; set; } = 5;

    /// <summary> ().</summary>
    public int MaxAttempts { get; set; } = 2;

    /// <summary>.</summary>
    public int CircuitMinimumSamples { get; set; } = 4;

    /// <summary> ().</summary>
    public int CircuitFailureRatePercent { get; set; } = 50;

    /// <summary>.</summary>
    public int CircuitWindowSeconds { get; set; } = 30;

    /// <summary>.</summary>
    public int CircuitOpenSeconds { get; set; } = 60;

    /// <summary> backoff.</summary>
    public int RetryBaseDelayMilliseconds { get; set; } = 200;

    public TimeSpan Timeout => TimeSpan.FromSeconds(Math.Clamp(TimeoutSeconds, 1, 120));
    public TimeSpan Window => TimeSpan.FromSeconds(Math.Clamp(CircuitWindowSeconds, 1, 600));
    public TimeSpan OpenDuration => TimeSpan.FromSeconds(Math.Clamp(CircuitOpenSeconds, 1, 600));
    public int Attempts => Math.Clamp(MaxAttempts, 1, 5);
    public int MinimumSamples => Math.Clamp(CircuitMinimumSamples, 1, 1000);
    public int FailureRatePercent => Math.Clamp(CircuitFailureRatePercent, 1, 100);
    public TimeSpan RetryBaseDelay => TimeSpan.FromMilliseconds(Math.Clamp(RetryBaseDelayMilliseconds, 10, 5000));
}
