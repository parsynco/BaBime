namespace Babimeh.Infrastructure.Security;

public sealed class EncryptionOptions
{
    public const string SectionName = "Encryption";

    /// <summary>Base64-encoded 32-byte (256-bit) key. Preferred for production.</summary>
    public string? Key { get; set; }

    /// <summary>Optional passphrase used to derive the key (PBKDF2) when Key is empty.</summary>
    public string? Passphrase { get; set; }

    /// <summary>PBKDF2 iteration count when deriving from a passphrase.</summary>
    public int PassphraseIterations { get; set; } = 600_000;

    /// <summary>Optional previous keys (base64) accepted for decryption during rotation.</summary>
    public string[] PreviousKeys { get; set; } = [];
}
