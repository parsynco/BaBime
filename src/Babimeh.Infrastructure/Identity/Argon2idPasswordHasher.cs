using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Babimeh.Application.Identity;
using Konscious.Security.Cryptography;

namespace Babimeh.Infrastructure.Identity;

/// <summary>
/// Argon2id password hasher (NFR-SEC-002). Hashes are stored with the "v2" prefix.
/// Verification still accepts legacy "v1" PBKDF2 hashes for backward compatibility.
/// </summary>
public sealed class Argon2idPasswordHasher : IStaffPasswordHasher
{
    private const string Version = "v2";
    private const string LegacyVersion = "v1";
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const char Separator = '$';
    // OWASP recommended minimum (m=19MiB, t=2, p=1).
    private const int MemorySize = 19456;
    private const int Iterations = 2;
    private const int DegreeOfParallelism = 1;

    private readonly Pbkdf2PasswordHasher _legacy = new Pbkdf2PasswordHasher();

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = MemorySize,
            Iterations = Iterations,
            DegreeOfParallelism = DegreeOfParallelism,
        };
        var hash = argon2.GetBytes(HashSize);

        return string.Join(
            Separator,
            Version,
            MemorySize.ToString(CultureInfo.InvariantCulture),
            Iterations.ToString(CultureInfo.InvariantCulture),
            DegreeOfParallelism.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(hash));
    }

    public bool Verify(string passwordHash, string password)
    {
        if (string.IsNullOrEmpty(passwordHash) || password is null)
        {
            return false;
        }

        var parts = passwordHash.Split(Separator);
        if (parts.Length == 0)
        {
            return false;
        }

        if (parts[0] == LegacyVersion)
        {
            return _legacy.Verify(passwordHash, password);
        }

        if (parts[0] != Version || parts.Length != 6)
        {
            return false;
        }

        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var memory)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
            || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var parallelism)
            || memory <= 0 || iterations <= 0 || parallelism <= 0)
        {
            return false;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(parts[4]);
            expected = Convert.FromBase64String(parts[5]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length == 0 || expected.Length == 0)
        {
            return false;
        }

        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memory,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        var actual = argon2.GetBytes(expected.Length);

        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
