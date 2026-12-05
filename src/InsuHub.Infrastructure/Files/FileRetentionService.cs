using InsuHub.Application.Auditing;
using InsuHub.Application.DiscountTransfers;
using InsuHub.Application.Files;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Files;

/// <summary>FR-FILE-005: scheduled, auditable deletion of expired identity documents.</summary>
public sealed partial class FileRetentionService(
    IAggregateRepository repository,
    IDiscountDocumentStore documents,
    IDiscountDocumentStorage storage,
    IAuditLog audit,
    FileRetentionOptions options,
    ILogger<FileRetentionService> logger) : IFileRetentionService
{
    public async Task<FileRetentionReport> RunAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var cutoff = now.AddDays(-Math.Max(1, options.IdentityDocumentDays));
        var expired = await repository
            .ListAllBeforeAsync(AggregateRecordTypes.DiscountDocument, cutoff, 500, cancellationToken)
            .ConfigureAwait(false);

        var deletedDocuments = 0;
        var deletedFiles = 0;
        foreach (var record in expired)
        {
            var document = AggregateMappings.ToDiscountDocument(record);
            try
            {
                if (!string.IsNullOrWhiteSpace(document.StorageKey))
                {
                    await storage.DeleteAsync(document.StorageKey, cancellationToken).ConfigureAwait(false);
                    deletedFiles++;
                }
            }
            catch (IOException exception)
            {
                LogFileFailure(logger, document.Id, exception);
                continue;
            }

            if (!await documents
                    .DeleteAsync(document.TenantCode, document.RequestId, document.Id, cancellationToken)
                    .ConfigureAwait(false))
            {
                continue;
            }

            deletedDocuments++;
            await audit.RecordAsync(
                new AuditEntry(
                    "file.retention_deleted",
                    $"مدرک «{document.DocumentType}» پس از پایان دوره نگهداشت حذف شد.",
                    TenantCode: document.TenantCode,
                    EntityType: "discount_document",
                    EntityId: document.Id.ToString()),
                cancellationToken).ConfigureAwait(false);
        }

        if (deletedDocuments > 0)
        {
            LogDeleted(logger, deletedDocuments, deletedFiles);
        }

        return new FileRetentionReport(deletedDocuments, deletedFiles);
    }

    [LoggerMessage(EventId = 6300, Level = LogLevel.Information, Message = "Retention deleted {Documents} documents and {Files} files.")]
    private static partial void LogDeleted(ILogger logger, int documents, int files);

    [LoggerMessage(EventId = 6301, Level = LogLevel.Warning, Message = "Could not delete stored file for document {DocumentId}.")]
    private static partial void LogFileFailure(ILogger logger, Guid documentId, Exception exception);
}
