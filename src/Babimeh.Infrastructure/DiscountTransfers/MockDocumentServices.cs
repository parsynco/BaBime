using System.Text;
using Babimeh.Application.DiscountTransfers;
using Babimeh.Application.Files;
using Babimeh.Domain.DiscountTransfers;
using Microsoft.Extensions.Logging;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
/// mock (FR-FILE-003): EICAR
/// S9.
/// </summary>
public sealed class MockDiscountDocumentScanner : IDiscountDocumentScanner, IFileMalwareScanner
{
    private static readonly byte[] Signature =
        Encoding.ASCII.GetBytes("EICAR-STANDARD-ANTIVIRUS-TEST-FILE");

    public async Task<bool> IsCleanAsync(
        Stream content,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var buffer = new byte[Math.Min(64 * 1024, content.CanSeek ? Math.Max(0, content.Length) : 64 * 1024)];
        var read = await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        return buffer.AsSpan(0, read).IndexOf(Signature) < 0;
    }
}

/// <summary>
/// OCR mock (FR-DT-013).
/// « __ »
///.
/// </summary>
public sealed class MockDiscountDocumentOcr : IDiscountDocumentOcr
{
    public Task<DiscountDocumentOcrResult?> ExtractAsync(
        string documentType,
        string fileName,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        if (documentType != DiscountDocumentTypes.BirthCertificate)
        {
            return Task.FromResult<DiscountDocumentOcrResult?>(null);
        }

        var stem = Path.GetFileNameWithoutExtension(fileName ?? string.Empty);
        var separator = stem.IndexOf("__", StringComparison.Ordinal);
        if (separator <= 0 || separator >= stem.Length - 2)
        {
            return Task.FromResult<DiscountDocumentOcrResult?>(null);
        }

        var fullName = stem[..separator].Replace('_', ' ').Trim();
        var certificate = new string(stem[(separator + 2)..].Where(char.IsAsciiDigit).ToArray());
        if (fullName.Length < 3 || certificate.Length is < 1 or > 10)
        {
            return Task.FromResult<DiscountDocumentOcrResult?>(null);
        }

        return Task.FromResult<DiscountDocumentOcrResult?>(
            new DiscountDocumentOcrResult(fullName, certificate, 0.97));
    }
}

/// <summary> N-12..14 S9: SMS/Outbox.</summary>
public sealed class LoggingDiscountTransferNotifier(
    ILogger<LoggingDiscountTransferNotifier> logger)
    : IDiscountTransferNotifier
{
    public Task NotifyAsync(
        DiscountTransferNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        LoggerMessage.Define<string, long, string>(
            LogLevel.Information,
            new EventId(5050, "DiscountTransferNotification"),
            "Discount transfer notification {Type} for #{RequestNo}: {Message}")(
            logger,
            notification.Type,
            notification.RequestNo,
            notification.Message,
            null);

        return Task.CompletedTask;
    }
}
