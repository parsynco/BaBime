using InsuHub.Application.Policies;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Policies;

/// <summary>
/// Stores generated policy PDFs on the local filesystem under the configured root.
/// Keys are relative and tenant-prefixed so a later S3/object-storage adapter can use the same key space.
/// </summary>
public sealed class LocalPolicyDocumentStorage : IPolicyDocumentStorage
{
    private readonly string _root;

    public LocalPolicyDocumentStorage(IOptions<PolicyOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        var configured = options.Value.DocumentStorageRoot;
        _root = Path.GetFullPath(
            Path.IsPathRooted(configured)
                ? configured
                : Path.Combine(environment.ContentRootPath, configured));
    }

    public async Task<string> WriteAsync(
        string tenantCode,
        Guid policyId,
        PolicyDocument document,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var tenantSegment = Sanitize(tenantCode);
        var key = $"{tenantSegment}/policies/{policyId:N}.pdf";
        var path = ResolvePath(key);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var temporary = path + ".tmp";
        await File.WriteAllBytesAsync(temporary, document.Content, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);

        return key;
    }

    public async Task<byte[]?> ReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            return null;
        }

        var path = ResolvePath(storageKey);
        return File.Exists(path)
            ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false)
            : null;
    }

    private string ResolvePath(string key)
    {
        var path = Path.GetFullPath(Path.Combine(_root, key));
        var rootWithSeparator = _root.EndsWith(Path.DirectorySeparatorChar)
            ? _root
            : _root + Path.DirectorySeparatorChar;

        if (!path.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Policy document storage key escapes the configured root.");
        }

        return path;
    }

    private static string Sanitize(string value)
    {
        var characters = value
            .Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_')
            .ToArray();
        return new string(characters);
    }
}
