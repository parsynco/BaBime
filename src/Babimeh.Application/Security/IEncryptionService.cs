namespace Babimeh.Application.Security;

/// <summary>
/// High-security, high-performance authenticated encryption (AES-256-GCM) shared service.
/// Used to protect sensitive data at rest (database columns) and in transit between modules.
/// </summary>
public interface IEncryptionService
{
    /// <summary>Encrypts a UTF-8 string and returns a base64 payload (nonce || ciphertext || tag).</summary>
    string Encrypt(string plaintext);

    /// <summary>Decrypts a base64 payload produced by <see cref="Encrypt(string)"/>.</summary>
    string Decrypt(string ciphertext);

    /// <summary>Encrypts raw bytes.</summary>
    byte[] Encrypt(ReadOnlySpan<byte> plaintext);

    /// <summary>Decrypts raw bytes.</summary>
    byte[] Decrypt(ReadOnlySpan<byte> ciphertext);

    /// <summary>Serializes and encrypts an object (JSON).</summary>
    string EncryptObject<T>(T value);

    /// <summary>Decrypts and deserializes an object.</summary>
    T DecryptObject<T>(string ciphertext);

    /// <summary>Returns true if the value looks like an encrypted payload.</summary>
    bool IsEncrypted(string value);
}
