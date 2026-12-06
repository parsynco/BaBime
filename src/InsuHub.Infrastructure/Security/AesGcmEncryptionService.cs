using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InsuHub.Application.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Security;

/// <summary>
/// AES-256-GCM authenticated encryption. Payload format: <c>enc:v1:</c> + base64(nonce[12] || ciphertext || tag[16]).
/// Supports key rotation via <see cref="EncryptionOptions.PreviousKeys"/>.
/// </summary>
public sealed partial class AesGcmEncryptionService(
    IOptions<EncryptionOptions> options,
    ILogger<AesGcmEncryptionService> logger) : IEncryptionService
{
    public const string PayloadPrefix = "enc:v1:";

    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key = ResolveKey(options.Value, logger);
    private readonly byte[][] _previousKeys = (options.Value.PreviousKeys ?? [])
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .Select(value => Convert.FromBase64String(value.Trim()))
        .ToArray();

    public string Encrypt(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        var cipher = Encrypt(Encoding.UTF8.GetBytes(plaintext));
        return PayloadPrefix + Convert.ToBase64String(cipher);
    }

    public string Decrypt(string ciphertext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ciphertext);
        if (!ciphertext.StartsWith(PayloadPrefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("The value is not an encrypted payload.");
        }

        var bytes = Convert.FromBase64String(ciphertext[PayloadPrefix.Length..]);
        var plain = Decrypt(bytes);
        return Encoding.UTF8.GetString(plain);
    }

    public byte[] Encrypt(ReadOnlySpan<byte> plaintext)
    {
        var nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);

        var cipher = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plaintext, cipher, tag);

        var output = new byte[NonceSize + cipher.Length + TagSize];
        nonce.CopyTo(output, 0);
        cipher.CopyTo(output, NonceSize);
        tag.CopyTo(output, NonceSize + cipher.Length);
        return output;
    }

    public byte[] Decrypt(ReadOnlySpan<byte> ciphertext)
    {
        if (ciphertext.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("The ciphertext is too short.");
        }

        var nonce = ciphertext[..NonceSize];
        var tag = ciphertext[^TagSize..];
        var cipher = ciphertext[NonceSize..^TagSize];

        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(nonce, cipher, tag, plain);
            return plain;
        }
        catch (CryptographicException) when (_previousKeys.Length > 0)
        {
            foreach (var previousKey in _previousKeys)
            {
                try
                {
                    using var aes = new AesGcm(previousKey, TagSize);
                    aes.Decrypt(nonce, cipher, tag, plain);
                    LogRotatedKeyUsed(logger);
                    return plain;
                }
                catch (CryptographicException)
                {
                    // try next key
                }
            }

            throw;
        }
    }

    public string EncryptObject<T>(T value)
    {
        var json = JsonSerializer.Serialize(value);
        return Encrypt(json);
    }

    public T DecryptObject<T>(string ciphertext)
    {
        var json = Decrypt(ciphertext);
        return JsonSerializer.Deserialize<T>(json)
            ?? throw new CryptographicException("Decryption produced an empty object.");
    }

    public bool IsEncrypted(string value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(PayloadPrefix, StringComparison.Ordinal);

    private static byte[] ResolveKey(EncryptionOptions options, ILogger logger)
    {
        if (!string.IsNullOrWhiteSpace(options.Key))
        {
            var key = Convert.FromBase64String(options.Key.Trim());
            if (key.Length != 32)
            {
                throw new InvalidOperationException("Encryption:Key must be a base64-encoded 32-byte (256-bit) key.");
            }

            return key;
        }

        if (!string.IsNullOrWhiteSpace(options.Passphrase))
        {
            using var derive = new Rfc2898DeriveBytes(
                options.Passphrase,
                salt: Encoding.UTF8.GetBytes("InsuHub.Encryption.v1"),
                iterations: Math.Max(100_000, options.PassphraseIterations),
                HashAlgorithmName.SHA256);
            return derive.GetBytes(32);
        }

        // Ephemeral fallback for dev/test environments without configured keys.
        // Production deployments MUST configure Encryption:Key or Encryption:Passphrase;
        // data encrypted with an ephemeral key is not portable across process restarts.
        LogEphemeralKeyUsed(logger);
        var ephemeral = new byte[32];
        RandomNumberGenerator.Fill(ephemeral);
        return ephemeral;
    }

    [LoggerMessage(EventId = 5080, Level = LogLevel.Warning,
        Message = "Encrypted payload was decrypted using a rotated (previous) key.")]
    private static partial void LogRotatedKeyUsed(ILogger logger);

    [LoggerMessage(EventId = 5081, Level = LogLevel.Warning,
        Message = "Encryption:Key/Passphrase not configured; using an ephemeral in-memory key. Configure Encryption:Key (or Passphrase) for durable at-rest encryption.")]
    private static partial void LogEphemeralKeyUsed(ILogger logger);
}
