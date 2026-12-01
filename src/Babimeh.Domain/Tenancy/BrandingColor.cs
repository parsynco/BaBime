using System.Globalization;

namespace Babimeh.Domain.Tenancy;

/// <summary>
///: hex
///. (WCAG AA).
/// </summary>
public static class BrandingColor
{
    public const double MinimumPrimaryContrast = 4.5;

    public static bool TryNormalizeHex(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (value is not { Length: 7 } || value[0] != '#')
        {
            return false;
        }

        for (var index = 1; index < value.Length; index++)
        {
            if (!Uri.IsHexDigit(value[index]))
            {
                return false;
            }
        }

        normalized = value.ToUpperInvariant();
        return true;
    }

    public static double ContrastRatio(string first, string second)
    {
        if (!TryParseRgb(first, out var firstRgb) || !TryParseRgb(second, out var secondRgb))
        {
            return 0;
        }

        var firstLuminance = RelativeLuminance(firstRgb);
        var secondLuminance = RelativeLuminance(secondRgb);
        var lighter = Math.Max(firstLuminance, secondLuminance);
        var darker = Math.Min(firstLuminance, secondLuminance);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static bool TryParseRgb(string value, out (int Red, int Green, int Blue) rgb)
    {
        rgb = default;
        if (!TryNormalizeHex(value, out var normalized))
        {
            return false;
        }

        rgb = (
            int.Parse(normalized.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(normalized.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(normalized.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        return true;
    }

    private static double RelativeLuminance((int Red, int Green, int Blue) rgb)
    {
        static double Channel(int value)
        {
            var channel = value / 255d;
            return channel <= 0.04045
                ? channel / 12.92
                : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(rgb.Red))
            + (0.7152 * Channel(rgb.Green))
            + (0.0722 * Channel(rgb.Blue));
    }
}
