using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Identity;
using InsuHub.Domain.Identity;

namespace InsuHub.Infrastructure.Identity;

/// <summary>RFC 6238 TOTP (SHA-256, 6 digits, 30-second step) and recovery codes.</summary>
public sealed class StaffTotpService : IStaffTotpService
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private const string RecoveryAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int StepSeconds = 30;

    public string GenerateSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        return Base32Encode(bytes);
    }

    public string BuildOtpAuthUri(StaffUser user, string secret)
    {
        ArgumentNullException.ThrowIfNull(user);
        var label = Uri.EscapeDataString($"InsuHub:{user.Email}");
        return $"otpauth://totp/{label}?secret={secret}&issuer=InsuHub&algorithm=SHA256&digits=6&period=30";
    }

    public bool VerifyCode(string secret, string? code, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var normalized = new string(code.Where(char.IsAsciiDigit).ToArray());
        if (normalized.Length != 6)
        {
            return false;
        }

        byte[] key;
        try
        {
            key = Base32Decode(secret);
        }
        catch (FormatException)
        {
            return false;
        }

        var counter = now.ToUnixTimeSeconds() / StepSeconds;
        for (var offset = -1L; offset <= 1L; offset++)
        {
            // Accept both SHA-256 (declared in otpauth URI) and SHA-1 (default of
            // many authenticator apps such as Google Authenticator/Authy) so that
            // enrollment and login work regardless of the app's algorithm support.
            foreach (var candidate in new[]
            {
                ComputeSha256(key, counter + offset),
                ComputeSha1(key, counter + offset),
            })
            {
                if (CryptographicOperations.FixedTimeEquals(
                        Encoding.ASCII.GetBytes(candidate),
                        Encoding.ASCII.GetBytes(normalized)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public IReadOnlyList<string> GenerateRecoveryCodes(int count = 8)
    {
        var codes = new List<string>(Math.Max(1, count));
        for (var index = 0; index < Math.Max(1, count); index++)
        {
            var raw = new char[8];
            for (var position = 0; position < raw.Length; position++)
            {
                raw[position] = RecoveryAlphabet[RandomNumberGenerator.GetInt32(RecoveryAlphabet.Length)];
            }

            codes.Add($"{new string(raw, 0, 4)}-{new string(raw, 4, 4)}");
        }

        return codes;
    }

    public string HashRecoveryCode(Guid userId, string code)
    {
        var normalized = new string((code ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        var payload = Encoding.UTF8.GetBytes($"{userId:N}:{normalized}");
        return Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
    }

    private static string ComputeSha256(byte[] key, long counter)
    {
        Span<byte> message = stackalloc byte[8];
        for (var index = 7; index >= 0; index--)
        {
            message[index] = (byte)(counter & 0xff);
            counter >>= 8;
        }

        var hash = HMACSHA256.HashData(key, message);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    private static string ComputeSha1(byte[] key, long counter)
    {
#pragma warning disable CA5350 // SHA-1 is required for TOTP compatibility with authenticator apps that default to SHA-1.
        Span<byte> message = stackalloc byte[8];
        for (var index = 7; index >= 0; index--)
        {
            message[index] = (byte)(counter & 0xff);
            counter >>= 8;
        }

        var hash = HMACSHA1.HashData(key, message);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
#pragma warning restore CA5350
    }

    private static string Base32Encode(ReadOnlySpan<byte> data)
    {
        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            output.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return output.ToString();
    }

    private static byte[] Base32Decode(string value)
    {
        var cleaned = new string(value.Where(character => !char.IsWhiteSpace(character)).ToArray()).ToUpperInvariant();
        var bytes = new List<byte>(cleaned.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;
        foreach (var character in cleaned)
        {
            var index = Alphabet.IndexOf(character, StringComparison.Ordinal);
            if (index < 0)
            {
                throw new FormatException("Invalid Base32 secret.");
            }

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xff));
                bits -= 8;
            }
        }

        return [.. bytes];
    }
}
