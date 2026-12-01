namespace Babimeh.Domain.Inquiries;

/// <summary>
///. (Data)
/// API.
/// </summary>
public sealed record VerificationServiceResult(
    VerificationServiceKind Kind,
    VerificationServiceState State,
    string? Provider = null,
    int DurationMs = 0,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string>? Data = null,
    DateTimeOffset? CompletedAt = null)
{
    public static VerificationServiceResult Pending(VerificationServiceKind kind) =>
        new(kind, VerificationServiceState.Pending);

    public static VerificationServiceResult Running(VerificationServiceKind kind) =>
        new(kind, VerificationServiceState.Running);

    public static VerificationServiceResult Success(
        VerificationServiceKind kind,
        string provider,
        int durationMs,
        IReadOnlyDictionary<string, string> data) =>
        new(kind, VerificationServiceState.Success, provider, durationMs, Data: data, CompletedAt: DateTimeOffset.UtcNow);

    public static VerificationServiceResult Failed(
        VerificationServiceKind kind,
        string provider,
        int durationMs,
        string errorCode,
        string errorMessage) =>
        new(kind, VerificationServiceState.Failed, provider, durationMs, errorCode, errorMessage, CompletedAt: DateTimeOffset.UtcNow);

    public static VerificationServiceResult Unavailable(
        VerificationServiceKind kind,
        string provider,
        int durationMs,
        string errorCode,
        string errorMessage) =>
        new(kind, VerificationServiceState.Unavailable, provider, durationMs, errorCode, errorMessage, CompletedAt: DateTimeOffset.UtcNow);

    public string? Read(string key) =>
        Data is not null && Data.TryGetValue(key, out var value) ? value : null;
}
