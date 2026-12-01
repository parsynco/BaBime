namespace Babimeh.Application.Experts;

/// <summary>
/// Expert queue settings (S7): case review SLA and worker scan interval.
/// Values are clamped to safe ranges to avoid bad config causing noisy alerts or endless scans.
/// </summary>
public sealed class ExpertQueueOptions
{
    public const string SectionName = "Experts:Queue";

    /// <summary>Case review deadline after payment; default 30 minutes.</summary>
    public int SlaMinutes { get; set; } = 30;

    /// <summary>SLA breach scan interval; default 60 seconds.</summary>
    public int ScanIntervalSeconds { get; set; } = 60;

    /// <summary>Run SLA breach worker (can be disabled in unit tests).</summary>
    public bool WorkerEnabled { get; set; } = true;

    public TimeSpan Sla => TimeSpan.FromMinutes(Math.Clamp(SlaMinutes, 5, 1440));

    public TimeSpan ScanInterval => TimeSpan.FromSeconds(Math.Clamp(ScanIntervalSeconds, 10, 3600));
}
