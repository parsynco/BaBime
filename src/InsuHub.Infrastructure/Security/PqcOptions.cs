namespace InsuHub.Infrastructure.Security;

public sealed class PqcOptions
{
    public const string SectionName = "Pqc";

    /// <summary>Directory used to persist the ML-KEM-768 keypair. Empty = use a default directory under the application base path.</summary>
    public string? KeyPath { get; set; }

    /// <summary>Passphrase used to encrypt the persisted private key (PBKDF2 + AES-256-GCM).</summary>
    public string? MasterPassword { get; set; }

    /// <summary>PBKDF2 iteration count for the master password.</summary>
    public int MasterPasswordIterations { get; set; } = 600_000;
}