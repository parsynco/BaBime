using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Babimeh.Application.DiscountTransfers;
using Babimeh.Application.Policies;

namespace Babimeh.Infrastructure.DiscountTransfers;

/// <summary>
/// FR-FILE-001: stateless HMAC-signed upload ticket. The ticket carries tenant, customer, request,
/// document type, size and expiry, so the PUT endpoint never trusts client-supplied metadata.
/// </summary>
public sealed class SignedDiscountUploadTicketService(
    PolicyOptions options,
    TimeProvider timeProvider) : IDiscountDocumentUploadTicketService
{
    public string Issue(DiscountDocumentUploadTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var payload = JsonSerializer.SerializeToUtf8Bytes(ticket);
        var encoded = Base64UrlEncode(payload);
        return $"{encoded}.{Sign(encoded)}";
    }

    public DiscountDocumentUploadTicket? Validate(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var separator = token.IndexOf('.', StringComparison.Ordinal);
        if (separator <= 0 || separator == token.Length - 1)
        {
            return null;
        }

        var encoded = token[..separator];
        var expected = Encoding.ASCII.GetBytes(Sign(encoded));
        var provided = Encoding.ASCII.GetBytes(token[(separator + 1)..]);
        if (expected.Length != provided.Length
            || !CryptographicOperations.FixedTimeEquals(expected, provided))
        {
            return null;
        }

        DiscountDocumentUploadTicket? ticket;
        try
        {
            ticket = JsonSerializer.Deserialize<DiscountDocumentUploadTicket>(Base64UrlDecode(encoded));
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            return null;
        }

        return ticket is not null && ticket.ExpiresAt > timeProvider.GetUtcNow() ? ticket : null;
    }

    private string Sign(string encoded)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(options.DocumentTokenKey));
        return Base64UrlEncode(hmac.ComputeHash(Encoding.ASCII.GetBytes($"upload|{encoded}")));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - (padded.Length % 4)) % 4);
        return Convert.FromBase64String(padded);
    }
}
