namespace Babimeh.Domain.Inquiries;

/// <summary> MVP VER-01..03.</summary>
public enum VerificationServiceKind
{
    /// <summary>VER-01 — ().</summary>
    Identity = 1,

    /// <summary>VER-02 —.</summary>
    PostalCode = 2,

    /// <summary>VER-03 — ().</summary>
    InsuranceHistory = 3,
}

public enum VerificationServiceState
{
    Pending = 0,
    Running = 1,
    Success = 2,

    /// <summary> ().</summary>
    Failed = 3,

    /// <summary> (/5xx/timeout/Circuit Breaker).</summary>
    Unavailable = 4,
}
