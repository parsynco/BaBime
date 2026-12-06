using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InsuHub.Application.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Security;

/// <summary>
/// Unified encryption facade: encrypts with ML-KEM-768 PQC hybrid (pqc:v1) and can
/// decrypt both PQC payloads and legacy AES-GCM payloads (enc:v1) for rotation.
/// </summary>
public sealed class UnifiedCryptoService(
    PqcEncryptionService pqc,
    AesGcmEncryptionService legacy) : IEncryptionService
{
    public string Encrypt(string plaintext) => pqc.Encrypt(plaintext);

    public string Decrypt(string ciphertext)
    {
        if (string.IsNullOrWhiteSpace(ciphertext))
        {
            throw new ArgumentException("Ciphertext is required.", nameof(ciphertext));
        }

        if (ciphertext.StartsWith(PqcEncryptionService.PayloadPrefix, StringComparison.Ordinal))
        {
            return pqc.Decrypt(ciphertext);
        }

        if (ciphertext.StartsWith(AesGcmEncryptionService.PayloadPrefix, StringComparison.Ordinal))
        {
            return legacy.Decrypt(ciphertext);
        }

        throw new CryptographicException("The value is not a supported encrypted payload.");
    }

    public byte[] Encrypt(ReadOnlySpan<byte> plaintext) => pqc.Encrypt(plaintext);

    public byte[] Decrypt(ReadOnlySpan<byte> ciphertext)
    {
        // Try PQC first (binary payloads produced by this service are PQC).
        try
        {
            return pqc.Decrypt(ciphertext);
        }
        catch (CryptographicException)
        {
            return legacy.Decrypt(ciphertext);
        }
    }

    public string EncryptObject<T>(T value) => pqc.EncryptObject(value);

    public T DecryptObject<T>(string ciphertext)
    {
        var json = Decrypt(ciphertext);
        return JsonSerializer.Deserialize<T>(json)
            ?? throw new CryptographicException("Decryption produced an empty object.");
    }

    public bool IsEncrypted(string value) =>
        !string.IsNullOrEmpty(value)
        && (value.StartsWith(PqcEncryptionService.PayloadPrefix, StringComparison.Ordinal)
            || value.StartsWith(AesGcmEncryptionService.PayloadPrefix, StringComparison.Ordinal));
}