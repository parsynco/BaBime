using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InsuHub.Application.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Kems;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;

namespace InsuHub.Infrastructure.Security;

public sealed class PqcEncryptionService : IPqcEncryptionService, IPostQuantumEncryptionService
{
    public const string PayloadPrefix = "pqc:v1:";

    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int EncapsulatedKeySize = 1088;

    private readonly MLKemParameters _params = MLKemParameters.ml_kem_768;
    private readonly MLKemPublicKeyParameters _publicKey;
    private readonly MLKemPrivateKeyParameters _privateKey;

    public PqcEncryptionService(IOptions<PqcOptions> options, ILogger<PqcEncryptionService> logger)
    {
        var kp = LoadOrCreate(options.Value);
        _publicKey = kp.Public;
        _privateKey = kp.Private;
    }

    public string PublicKey => Convert.ToBase64String(_publicKey.GetEncoded());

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
            throw new CryptographicException("The value is not a PQC-encrypted payload.");
        }

        var bytes = Convert.FromBase64String(ciphertext[PayloadPrefix.Length..]);
        var plain = Decrypt(bytes);
        return Encoding.UTF8.GetString(plain);
    }

    public byte[] Encrypt(ReadOnlySpan<byte> plaintext)
    {
        var encapsulator = new MLKemEncapsulator(_params);
        encapsulator.Init(_publicKey);
        var encapsulated = new byte[encapsulator.EncapsulationLength];
        var shared = new byte[encapsulator.SecretLength];
        encapsulator.Encapsulate(encapsulated, shared);

        var aesKey = SHA256.HashData(shared);

        var nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);
        var cipherBytes = new byte[plaintext.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(aesKey, TagSize))
        {
            aes.Encrypt(nonce, plaintext, cipherBytes, tag);
        }

        var output = new byte[EncapsulatedKeySize + NonceSize + cipherBytes.Length + TagSize];
        encapsulated.CopyTo(output, 0);
        nonce.CopyTo(output, EncapsulatedKeySize);
        cipherBytes.CopyTo(output, EncapsulatedKeySize + NonceSize);
        tag.CopyTo(output, EncapsulatedKeySize + NonceSize + cipherBytes.Length);
        return output;
    }

    public byte[] Decrypt(ReadOnlySpan<byte> ciphertext)
    {
        if (ciphertext.Length < EncapsulatedKeySize + NonceSize + TagSize)
        {
            throw new CryptographicException("The ciphertext is too short.");
        }

        var encapsulated = ciphertext[..EncapsulatedKeySize];
        var nonce = ciphertext[EncapsulatedKeySize..(EncapsulatedKeySize + NonceSize)];
        var tag = ciphertext[^TagSize..];
        var cipher = ciphertext[(EncapsulatedKeySize + NonceSize)..^TagSize];

        var decapsulator = new MLKemDecapsulator(_params);
        decapsulator.Init(_privateKey);
        var shared = new byte[decapsulator.SecretLength];
        decapsulator.Decapsulate(encapsulated, shared);

        var aesKey = SHA256.HashData(shared);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(aesKey, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);
        return plain;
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

    private sealed class KeyPair(MLKemPublicKeyParameters pub, MLKemPrivateKeyParameters priv)
    {
        public MLKemPublicKeyParameters Public { get; } = pub;
        public MLKemPrivateKeyParameters Private { get; } = priv;
    }

    private static KeyPair LoadOrCreate(PqcOptions o)
    {
        var random = new SecureRandom();
        // Persist the ML-KEM keypair on disk by default so encrypted at-rest data
        // remains decryptable across process restarts. An explicit KeyPath overrides
        // this; an empty value previously meant "ephemeral in-memory keys", which
        // silently invalidated all PQC-encrypted data after every restart.
        var keyPath = string.IsNullOrWhiteSpace(o.KeyPath)
            ? Path.Combine(AppContext.BaseDirectory, "pqc-keys")
            : o.KeyPath!;

        var dir = keyPath;
        Directory.CreateDirectory(dir);
        var pubPath = Path.Combine(dir, "pqc-public.key");
        var privPath = Path.Combine(dir, "pqc-private.key.enc");

        if (File.Exists(pubPath) && File.Exists(privPath))
        {
            var pubBytes = Convert.FromBase64String(File.ReadAllText(pubPath));
            var privEnc = Convert.FromBase64String(File.ReadAllText(privPath));
            var privBytes = DecryptPrivateKey(privEnc, o);
            var pub = MLKemPublicKeyParameters.FromEncoding(MLKemParameters.ml_kem_768, pubBytes);
            var priv = MLKemPrivateKeyParameters.FromEncoding(MLKemParameters.ml_kem_768, privBytes);
            return new KeyPair(pub, priv);
        }

        var gen = new MLKemKeyPairGenerator();
        gen.Init(new MLKemKeyGenerationParameters(random, MLKemParameters.ml_kem_768));
        var generated = gen.GenerateKeyPair();
        var gpub = (MLKemPublicKeyParameters)generated.Public;
        var gpriv = (MLKemPrivateKeyParameters)generated.Private;
        File.WriteAllText(pubPath, Convert.ToBase64String(gpub.GetEncoded()));
        File.WriteAllText(privPath, Convert.ToBase64String(EncryptPrivateKey(gpriv.GetEncoded(), o)));
        return new KeyPair(gpub, gpriv);
    }

    private static byte[] EncryptPrivateKey(byte[] privBytes, PqcOptions o)
    {
        var key = DeriveMasterKey(o);
        var nonce = new byte[12];
        RandomNumberGenerator.Fill(nonce);
        var cipher = new byte[privBytes.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, privBytes, cipher, tag);
        var output = new byte[nonce.Length + cipher.Length + tag.Length];
        nonce.CopyTo(output, 0);
        cipher.CopyTo(output, nonce.Length);
        tag.CopyTo(output, nonce.Length + cipher.Length);
        return output;
    }

    private static byte[] DecryptPrivateKey(byte[] enc, PqcOptions o)
    {
        var key = DeriveMasterKey(o);
        var nonce = enc[..12];
        var tag = enc[^16..];
        var cipher = enc[12..^16];
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return plain;
    }

    private static byte[] DeriveMasterKey(PqcOptions o)
    {
        if (!string.IsNullOrWhiteSpace(o.MasterPassword))
        {
            using var derive = new Rfc2898DeriveBytes(
                o.MasterPassword!,
                salt: Encoding.UTF8.GetBytes("InsuHub.Pqc.v1"),
                iterations: Math.Max(100_000, o.MasterPasswordIterations),
                HashAlgorithmName.SHA256);
            return derive.GetBytes(32);
        }

        using var dev = new Rfc2898DeriveBytes(
            "InsuHub-Pqc-Dev-Only-Change-Me",
            salt: Encoding.UTF8.GetBytes("InsuHub.Pqc.v1"),
            iterations: 100_000,
            HashAlgorithmName.SHA256);
        return dev.GetBytes(32);
    }
}