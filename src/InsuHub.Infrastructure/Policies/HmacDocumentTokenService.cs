using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Policies;

namespace InsuHub.Infrastructure.Policies;

/// <summary>
/// FR-POL-003: <c>{keyId}.{expiresUnix}.{base64url(HMAC-SHA256(keyId|policyId|expires))}</c>.
/// Previous keys remain accepted during a rotation window; legacy two-part tokens stay valid
/// until they expire.
/// </summary>
public sealed class HmacDocumentTokenService(PolicyOptions options, TimeProvider timeProvider)
    : IDocumentTokenService
{
    public string Issue(Guid policyId)
    {
        var expires = timeProvider.GetUtcNow().Add(options.DocumentTokenLifetime).ToUnixTimeSeconds();
        return $"{options.DocumentTokenKeyId}.{expires.ToString(CultureInfo.InvariantCulture)}.{Sign(options.DocumentTokenKeyId, options.DocumentTokenKey, policyId, expires)}";
    }

    public bool Validate(Guid policyId, string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var parts = token.Split('.');
        string keyId;
        string key;
        long expires;
        string signature;

        if (parts.Length == 3)
        {
            keyId = parts[0];
            signature = parts[2];
            if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out expires))
            {
                return false;
            }

            if (string.Equals(keyId, options.DocumentTokenKeyId, StringComparison.Ordinal))
            {
                key = options.DocumentTokenKey;
            }
            else if (options.PreviousDocumentTokenKeys().TryGetValue(keyId, out var previousKey))
            {
                key = previousKey;
            }
            else
            {
                return false;
            }
        }
        else if (parts.Length == 2)
        {
            // Backward compatibility for links issued before key ids were introduced.
            keyId = options.DocumentTokenKeyId;
            key = options.DocumentTokenKey;
            signature = parts[1];
            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out expires))
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        if (expires < timeProvider.GetUtcNow().ToUnixTimeSeconds())
        {
            return false;
        }

        if (parts.Length == 2)
        {
            // Legacy tokens have no key id, so try the current key and the rotation ring.
            return options.PreviousDocumentTokenKeys().Values
                .Prepend(options.DocumentTokenKey)
                .Any(candidate => Matches(SignLegacy(candidate, policyId, expires), signature));
        }

        return Matches(Sign(keyId, key, policyId, expires), signature);
    }

    private static bool Matches(string expectedSignature, string providedSignature)
    {
        var expected = Encoding.ASCII.GetBytes(expectedSignature);
        var provided = Encoding.ASCII.GetBytes(providedSignature);
        return expected.Length == provided.Length && CryptographicOperations.FixedTimeEquals(expected, provided);
    }

    private static string Sign(string keyId, string key, Guid policyId, long expires)
    {
        var payload = Encoding.UTF8.GetBytes(
            $"{keyId}|{policyId:N}|{expires.ToString(CultureInfo.InvariantCulture)}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return Base64UrlEncode(hmac.ComputeHash(payload));
    }

    private static string SignLegacy(string key, Guid policyId, long expires)
    {
        var payload = Encoding.UTF8.GetBytes(
            $"{policyId:N}|{expires.ToString(CultureInfo.InvariantCulture)}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return Base64UrlEncode(hmac.ComputeHash(payload));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
