namespace InsuHub.Application.Files;

/// <summary>FR-FILE-005 and section 6.5: uploaded identity documents are deleted on schedule.</summary>
public sealed class FileRetentionOptions
{
    public const string SectionName = "Files:Retention";

    public bool Enabled { get; set; } = true;

    public int ScanIntervalSeconds { get; set; } = 86_400;

    /// <summary>Identity documents are kept for two years after upload.</summary>
    public int IdentityDocumentDays { get; set; } = 730;

    public TimeSpan ScanInterval => TimeSpan.FromSeconds(Math.Clamp(ScanIntervalSeconds, 300, 604_800));
}

public sealed record FileRetentionReport(int DocumentsDeleted, int FilesDeleted);

public interface IFileRetentionService
{
    Task<FileRetentionReport> RunAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default);
}
