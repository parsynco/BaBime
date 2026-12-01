namespace Babimeh.Application.Files;

/// <summary>
/// Result of a file security validation.
/// </summary>
public sealed record FileSecurityResult(
    bool Succeeded,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FileSecurityResult Ok() => new(true, null, null);
    public static FileSecurityResult Fail(string code, string message) => new(false, code, message);
}

/// <summary>
/// Generic malware/AV scanner abstraction used by the file guard.
/// </summary>
public interface IFileMalwareScanner
{
    Task<bool> IsCleanAsync(Stream content, string fileName, CancellationToken cancellationToken = default);
}

/// <summary>
/// High-security guard validating uploaded files against path traversal, dangerous extensions,
/// content-type spoofing, polyglot/embedded-script payloads and size limits.
/// </summary>
public interface IFileSecurityGuard
{
    Task<FileSecurityResult> ValidateAsync(
        string fileName,
        string? declaredContentType,
        long sizeBytes,
        Stream content,
        bool scanForMalware = true,
        CancellationToken cancellationToken = default);
}
