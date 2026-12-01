namespace Babimeh.Application.Notifications;

/// <summary>Per-tenant SMS opt-out list (FR-NOTIF-005).</summary>
public interface ISmsBlocklist
{
    Task<bool> IsBlockedAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SmsBlocklistEntry>> ListAsync(
        string tenantCode,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        string tenantCode,
        string phoneNumber,
        string? reason,
        CancellationToken cancellationToken = default);

    Task RemoveAsync(
        string tenantCode,
        string phoneNumber,
        CancellationToken cancellationToken = default);
}

public sealed record SmsBlocklistEntry(string PhoneNumber, string? Reason, DateTimeOffset CreatedAt);

public static class PhoneNumbers
{
    public static string? Normalize(string? value)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("0098", StringComparison.Ordinal))
        {
            digits = $"0{digits[4..]}";
        }
        else if (digits.StartsWith("98", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = $"0{digits[2..]}";
        }

        return digits.Length == 11 && digits.StartsWith('0') ? digits : null;
    }
}
