using System.Globalization;

namespace Babimeh.Domain.Inquiries;

/// <summary>
/// normalize
///.
/// </summary>
public sealed record InquiryInput(
    string Plate,
    string OwnerNationalId,
    DateOnly BirthDate,
    string Mobile,
    string PostalCode)
{
    public static InquiryInput Create(
        string? plate,
        string? ownerNationalId,
        string? birthDate,
        string? mobile,
        string? postalCode) =>
        new(
            NormalizePlate(plate),
            Digits(ownerNationalId),
            ParseBirthDate(birthDate),
            Digits(mobile),
            Digits(postalCode));

    /// <summary> /.</summary>
    public static string NormalizePlate(string? plate) =>
        new string((plate ?? string.Empty)
            .Where(ch => !char.IsWhiteSpace(ch) && ch is not '-' and not '_')
            .Select(ToLatin)
            .ToArray())
        .ToLowerInvariant();

    /// <summary>
    /// « - »
    /// (+) RTL.
    /// </summary>
    public static string FormatPlate(string? plate)
    {
        var normalized = NormalizePlate(plate);
        if (normalized.Length < 7)
        {
            return normalized;
        }

        var prefix = normalized[..2];
        var letter = normalized[2..3];
        var middle = normalized[3..^2];
        var region = normalized[^2..];
        return ToPersianDigits($"{prefix}{letter}{middle}-{region}");
    }

    private static string ToPersianDigits(string value) =>
        new(value.Select(ch => ch is >= '0' and <= '9' ? (char)('\u06F0' + (ch - '0')) : ch).ToArray());

    /// <summary> /.</summary>
    public static string Digits(string? value) =>
        new string((value ?? string.Empty).Where(char.IsDigit).Select(ToLatinDigit).ToArray());

    /// <summary>
    /// ISO (`yyyy-MM-dd`)
    /// <see cref="DateOnly.MinValue"/>.
    /// (VER-01).
    /// </summary>
    public static DateOnly ParseBirthDate(string? value)
    {
        //.
        var normalized = new string((value ?? string.Empty)
            .Trim()
            .Replace('/', '-')
            .Select(ToLatinDigit)
            .ToArray());

        return DateOnly.TryParseExact(
            normalized,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : DateOnly.MinValue;
    }

    private static char ToLatin(char ch) => ch switch
    {
        'ي' or 'ی' => 'ی',
        'ك' or 'ک' => 'ک',
        _ => ToLatinDigit(ch),
    };

    private static char ToLatinDigit(char ch) => ch switch
    {
        >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - '\u06F0')),
        >= '\u0660' and <= '\u0669' => (char)('0' + (ch - '\u0660')),
        _ => ch,
    };
}
