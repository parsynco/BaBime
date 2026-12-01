namespace Babimeh.Application.Identity;

/// <summary>
/// Failed-login throttling for staff accounts (AUTH-005). Five failures in fifteen minutes lock
/// the email for fifteen minutes even when multiple app instances are running.
/// </summary>
public interface IStaffLoginThrottle
{
    Task<bool> IsLockedAsync(string email, CancellationToken cancellationToken = default);

    Task RecordFailureAsync(
        string email,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task ResetAsync(string email, CancellationToken cancellationToken = default);
}

public sealed class StaffLoginThrottleOptions
{
    public const string SectionName = "StaffLogin";

    public int MaxFailures { get; set; } = 5;

    public int WindowMinutes { get; set; } = 15;

    public int LockMinutes { get; set; } = 15;

    public TimeSpan Window => TimeSpan.FromMinutes(Math.Clamp(WindowMinutes, 1, 1440));

    public TimeSpan Lock => TimeSpan.FromMinutes(Math.Clamp(LockMinutes, 1, 1440));
}
