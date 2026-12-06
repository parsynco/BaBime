namespace InsuHub.Application.Security;

/// <summary>
/// Post-quantum (ML-KEM-768) hybrid encryption service.
/// Every sensitive payload is protected with a NIST ML-KEM-768 key encapsulation
/// combined with AES-256-GCM authenticated encryption, so stored/transmitted
/// data remains confidential against both classical and quantum adversaries.
/// </summary>
public interface IPqcEncryptionService
{
    /// <summary>Encrypts a UTF-8 string and returns a <c>pqc:v1:</c> payload.</summary>
    string Encrypt(string plaintext);

    /// <summary>Decrypts a <c>pqc:v1:</c> payload produced by <see cref="Encrypt(string)"/>.</summary>
    string Decrypt(string ciphertext);

    /// <summary>Encrypts raw bytes.</summary>
    byte[] Encrypt(ReadOnlySpan<byte> plaintext);

    /// <summary>Decrypts raw bytes.</summary>
    byte[] Decrypt(ReadOnlySpan<byte> ciphertext);

    /// <summary>Serializes and encrypts an object (JSON).</summary>
    string EncryptObject<T>(T value);

    /// <summary>Decrypts and deserializes an object.</summary>
    T DecryptObject<T>(string ciphertext);

    /// <summary>Returns true if the value looks like a PQC-encrypted payload.</summary>
    bool IsEncrypted(string value);

    /// <summary>ML-KEM-768 public key (base64) for client-side encapsulation.</summary>
    string PublicKey { get; }
}

/// <summary>Alias for <see cref="IPqcEncryptionService"/> kept for discoverability.</summary>
public interface IPostQuantumEncryptionService : IPqcEncryptionService { }