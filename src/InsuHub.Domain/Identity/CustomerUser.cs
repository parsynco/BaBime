namespace InsuHub.Domain.Identity;

public sealed class CustomerUser
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string TenantCode { get; init; }

    public required string PhoneNumber { get; init; }

    public string? DisplayName { get; set; }

    /// <summary>Optional email used for policy documents and receipts (FR-POL-004).</summary>
    public string? Email { get; set; }

    /// <summary>Seller (subset of tenant) that registered this customer, when applicable.</summary>
    public Guid? SellerId { get; set; }

    /// <summary>National code; unique per tenant (doc 8).</summary>
    public string? NationalCode { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? LastLoginAt { get; set; }

    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("98", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = "0" + digits[2..];
        }

        return digits;
    }

    public static bool IsValidIranMobile(string phone) =>
        phone.Length == 11 && phone.StartsWith("09", StringComparison.Ordinal) && phone.All(char.IsDigit);
}
