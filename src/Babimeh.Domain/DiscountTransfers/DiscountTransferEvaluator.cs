namespace Babimeh.Domain.DiscountTransfers;

/// <summary>
/// Rule Engine (.): S1..S4 I/O.
/// checks (FR-DT-006).
/// </summary>
public static class DiscountTransferEvaluator
{
    public const string TransferorDiscountRule = "transferor_discount";
    public const string RelationshipRule = "relationship";
    public const string RelationshipVerifiedRule = "relationship_verified";
    public const string VehicleCategoryRule = "same_vehicle_category";
    public const string PreviousTransferRule = "no_previous_transfer";
    public const string MinVehicleYearRule = "min_vehicle_year";
    public const string MaxVehicleValueRule = "max_vehicle_value";
    public const string MaxVehicleAgeRule = "max_vehicle_age";
    public const string TargetClaimsRule = "no_claims_on_target";
    public const string ActiveRequestRule = "no_active_request";

    public static DiscountTransferEvaluation Evaluate(
        DiscountTransferEvaluationInput input,
        DiscountTransferRuleSet rules)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(rules);

        var checks = new List<DiscountValidationCheck>();

        var transferor = input.Transferor;
        Add(
            checks,
            TransferorDiscountRule,
            transferor is { DiscountPercent: > 0 },
            "برای انتقال‌دهنده تخفیف فعالی در سنهاب ثبت نشده است.");

        var relationshipAllowed = transferor is not null
            && rules.AllowedRelationships.Contains(input.Relationship);
        Add(
            checks,
            RelationshipRule,
            relationshipAllowed,
            "انتقال تخفیف فقط به همسر، والد، فرزند یا خودروی دیگر خودِ مالک مجاز است.");

        var needsVerification = input.Relationship != TransferRelationship.Self;
        var relationshipVerified = !needsVerification || input.RelationshipVerified;
        Add(
            checks,
            RelationshipVerifiedRule,
            relationshipVerified,
            "رابطه انتقال‌دهنده و گیرنده تأیید نشد؛ مدارک نسبت را بارگذاری کنید.",
            input.Relationship == TransferRelationship.Self
                ? "self"
                : input.VerificationMethod.ToString().ToLowerInvariant());

        var sameCategory = transferor is not null
            && string.Equals(
                Normalize(transferor.VehicleCategory),
                Normalize(input.TargetVehicleCategory),
                StringComparison.Ordinal);
        Add(
            checks,
            VehicleCategoryRule,
            sameCategory,
            "گروه خودروی مبدأ و مقصد باید یکسان باشد.");

        Add(
            checks,
            PreviousTransferRule,
            transferor is null || !transferor.HasPreviousTransfer,
            "تخفیف این انتقال‌دهنده قبلاً منتقل شده است (ماده ۷).");

        Add(
            checks,
            MinVehicleYearRule,
            input.TargetVehicleYear >= rules.MinVehicleYear,
            $"طبق رویه شرکت بیمه، خودروی با سال ساخت {input.TargetVehicleYear} مشمول انتقال تخفیف نمی‌شود؛ حداقل سال ساخت {rules.MinVehicleYear} است.");

        Add(
            checks,
            MaxVehicleValueRule,
            input.TargetVehicleValue <= rules.MaxVehicleValue,
            $"ارزش خودروی مقصد از سقف مجاز انتقال تخفیف ({rules.MaxVehicleValue:N0} ریال) بیشتر است.");

        var age = Math.Max(0, input.CurrentVehicleYear - input.TargetVehicleYear);
        Add(
            checks,
            MaxVehicleAgeRule,
            age <= rules.MaxVehicleAgeYears,
            $"عمر خودروی مقصد ({age} سال) از حد مجاز انتقال تخفیف ({rules.MaxVehicleAgeYears} سال) بیشتر است.");

        if (rules.RequireNoClaimOnTarget)
        {
            Add(
                checks,
                TargetClaimsRule,
                input.TargetClaimCount == 0,
                "خودروی مقصد سابقه خسارت دارد و انتقال تخفیف برای آن مجاز نیست.");
        }

        Add(
            checks,
            ActiveRequestRule,
            !input.HasActiveRequest,
            "درخواست انتقال فعالی برای این انتقال‌دهنده وجود دارد.");

        var failed = checks.FirstOrDefault(check => !check.Passed);
        var discount = transferor is null
            ? 0
            : Math.Min(
                transferor.DiscountPercent,
                Math.Min(rules.DiscountMaxPercent, DiscountTransferRuleSet.LegalDiscountCap));

        return new DiscountTransferEvaluation(
            failed is null,
            discount,
            failed?.Rule.ToUpperInvariant(),
            checks);
    }

    private static void Add(
        List<DiscountValidationCheck> checks,
        string rule,
        bool passed,
        string message,
        string? method = null) =>
        checks.Add(new DiscountValidationCheck(rule, passed, passed ? null : message, method));

    private static string Normalize(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant();
}
