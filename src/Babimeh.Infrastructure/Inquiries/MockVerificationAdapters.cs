using System.Globalization;
using Babimeh.Application.Inquiries;
using Babimeh.Domain.Inquiries;

namespace Babimeh.Infrastructure.Inquiries;

/// <summary>
/// mock S2.:
/// VER-01 checksum VER-02 VER-03
///. adapter.
/// </summary>
public sealed class MockIdentityAdapter : IVerificationAdapter
{
    public VerificationServiceKind Kind => VerificationServiceKind.Identity;

    public async Task<VerificationOutcome> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default)
    {
        await MockLatency.DelayAsync(TimeSpan.FromMilliseconds(180), cancellationToken);
        var nationalId = request.Input.OwnerNationalId;

        if (!MockRules.IsValidNationalId(nationalId))
        {
            return new VerificationOutcome(
                false,
                "mock.registry",
                new Dictionary<string, string>(),
                "IDENTITY_NOT_FOUND",
                "کد ملی مالک در سرویس ثبت احوال یافت نشد.");
        }

        // mock /.
        var ownerMatch = MockRules.PlateOwnedBy(nationalId, request.Input.Plate);
        return new VerificationOutcome(
            true,
            "mock.registry",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ownerMatch"] = ownerMatch ? "true" : "false",
                ["birthDate"] = request.Input.BirthDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["alive"] = "true",
            });
    }
}

public sealed class MockPostalCodeAdapter : IVerificationAdapter
{
    public VerificationServiceKind Kind => VerificationServiceKind.PostalCode;

    public async Task<VerificationOutcome> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default)
    {
        await MockLatency.DelayAsync(TimeSpan.FromMilliseconds(260), cancellationToken);
        var postal = request.Input.PostalCode;

        if (!MockRules.IsPlausiblePostalCode(postal))
        {
            return new VerificationOutcome(
                false,
                "mock.post",
                new Dictionary<string, string>(),
                "POSTAL_CODE_INVALID",
                "کدپستی واردشده در سرویس پستی معتبر نیست.");
        }

        return new VerificationOutcome(
            true,
            "mock.post",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["province"] = MockRules.ProvinceOf(postal),
                ["deliverable"] = "true",
            });
    }
}

public sealed class MockInsuranceHistoryAdapter : IVerificationAdapter
{
    public VerificationServiceKind Kind => VerificationServiceKind.InsuranceHistory;

    public async Task<VerificationOutcome> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default)
    {
        await MockLatency.DelayAsync(TimeSpan.FromMilliseconds(340), cancellationToken);
        var nationalId = request.Input.OwnerNationalId;

        if (!MockRules.IsValidNationalId(nationalId))
        {
            return new VerificationOutcome(
                false,
                "mock.senhab",
                new Dictionary<string, string>(),
                "INSURANCE_HISTORY_UNAVAILABLE",
                "سابقه بیمه برای این کد ملی در دسترس نیست.");
        }

        var claims = MockRules.HasClaims(nationalId);
        var discount = claims ? 0 : MockRules.NoClaimDiscount(nationalId);
        return new VerificationOutcome(
            true,
            "mock.senhab",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["hasClaims"] = claims ? "true" : "false",
                ["noClaimDiscountPercent"] = discount.ToString(CultureInfo.InvariantCulture),
                ["policyYears"] = "5",
            });
    }
}

internal static class MockLatency
{
    public static Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        Task.Delay(delay, cancellationToken);
}

internal static class MockRules
{
    /// <summary> checksum.</summary>
    public static bool IsValidNationalId(string nationalId)
    {
        if (nationalId.Length != 10 || nationalId.Distinct().Count() == 1) return false;

        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            sum += (nationalId[i] - '0') * (10 - i);
        }

        var remainder = sum % 11;
        var check = nationalId[9] - '0';
        return remainder < 2 ? check == remainder : check == 11 - remainder;
    }

    public static bool IsPlausiblePostalCode(string postalCode) =>
        postalCode.Length == 10
        && postalCode[0] != '0'
        && postalCode.Distinct().Count() > 1;

    /// <summary> mock.</summary>
    public static bool PlateOwnedBy(string nationalId, string plate) =>
        StableHash($"{nationalId}|{plate}") % 11 != 0;

    public static bool HasClaims(string nationalId) =>
        StableHash(nationalId) % 3 == 0;

    public static int NoClaimDiscount(string nationalId) =>
        StableHash(nationalId) % 9 * 5;

    public static string ProvinceOf(string postalCode) =>
        (postalCode[0] - '0') switch
        {
            1 => "تهران",
            2 => "تهران",
            3 => "اصفهان",
            4 => "خراسان رضوی",
            5 => "فارس",
            6 => "آذربایجان شرقی",
            7 => "خوزستان",
            8 => "مازندران",
            9 => "گیلان",
            _ => "سایر",
        };

    private static int StableHash(string value)
    {
        unchecked
        {
            var hash = 17;
            foreach (var ch in value)
            {
                hash = (hash * 31) + ch;
            }

            return Math.Abs(hash);
        }
    }
}
