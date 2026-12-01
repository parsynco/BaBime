using System.Text;
using Babimeh.Application.DiscountTransfers;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
///. GUID
/// tenant
///.
/// </summary>
public sealed class LocalDiscountDocumentStorage : IDiscountDocumentStorage
{
    private readonly string _root;

    public LocalDiscountDocumentStorage(DiscountTransferOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _root = string.IsNullOrWhiteSpace(options.DocumentStorageRoot)
            ? Path.Combine(AppContext.BaseDirectory, "App_Data", "discount-documents")
            : options.DocumentStorageRoot;
    }

    public async Task<string> SaveAsync(
        string tenantCode,
        Guid requestId,
        Guid documentId,
        string extension,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var tenantSegment = SafeSegment(tenantCode);
        var relative = Path.Combine(
            tenantSegment,
            requestId.ToString("N"),
            $"{documentId:N}.{SafeSegment(extension)}");
        var fullPath = Path.Combine(_root, relative);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var file = new FileStream(
            fullPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);
        await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);

        return relative.Replace('\\', '/');
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var fullPath = Resolve(storageKey);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var fullPath = Resolve(storageKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    private string Resolve(string storageKey)
    {
        var relative = storageKey.Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_root, relative));
        var root = Path.GetFullPath(_root) + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Document storage key is outside the configured root.");
        }

        return fullPath;
    }

    private static string SafeSegment(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if ((char.IsLetterOrDigit(character) && character < 128) || character is '-' or '_')
            {
                builder.Append(character);
            }
        }

        return builder.Length == 0 ? "tenant" : builder.ToString();
    }
}
