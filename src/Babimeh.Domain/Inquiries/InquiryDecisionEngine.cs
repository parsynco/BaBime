using System.Globalization;

namespace Babimeh.Domain.Inquiries;

/// <summary>
///.:
/// Golden Test.
///..
/// </summary>
public static class InquiryDecisionEngine
{
    public const string IdentityFailedCode = "IDENTITY_FAILED";
    public const string IdentityUnavailableCode = "IDENTITY_UNAVAILABLE";
    public const string IdentityMismatchCode = "IDENTITY_OWNER_MISMATCH";
    public const string PostalInvalidCode = "POSTAL_CODE_INVALID";
    public const string PostalUnavailableCode = "POSTAL_CODE_UNAVAILABLE";
    public const string HistoryUnavailableCode = "INSURANCE_HISTORY_UNAVAILABLE";
    public const string HistoryDegradedCode = "INSURANCE_HISTORY_DEGRADED";
    public const string HistoryClaimsCode = "INSURANCE_HISTORY_HAS_CLAIMS";
    public const string ReadyCode = "READY_FOR_QUOTES";

    public static InquiryDecision Decide(IEnumerable<VerificationServiceResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var byKind = results.ToDictionary(r => r.Kind);
        var reasons = new List<InquiryDecisionReason>();
        var outcome = InquiryDecisionOutcome.Approved;
        var discount = 0;

        void Escalate(InquiryDecisionOutcome candidate, string code, string message)
        {
            reasons.Add(new InquiryDecisionReason(code, message));
            if (candidate > outcome) outcome = candidate;
        }

        // VER-01 —: → →.
        //.:.
        if (!byKind.TryGetValue(VerificationServiceKind.Identity, out var identity)
            || identity.State == VerificationServiceState.Unavailable)
        {
            Escalate(
                InquiryDecisionOutcome.PendingProvider,
                IdentityUnavailableCode,
                "سرویس ثبت احوال موقتاً در دسترس نیست. چند دقیقه بعد دوباره تلاش کنید؛ اطلاعات فرم شما حفظ می‌شود.");
        }
        else if (identity.State != VerificationServiceState.Success)
        {
            Escalate(
                InquiryDecisionOutcome.Rejected,
                IdentityFailedCode,
                "احراز هویت مالک خودرو انجام نشد. اطلاعات مالکیت را بررسی و دوباره تلاش کنید.");
        }
        else if (string.Equals(identity.Read("ownerMatch"), "false", StringComparison.OrdinalIgnoreCase))
        {
            Escalate(
                InquiryDecisionOutcome.Referred,
                IdentityMismatchCode,
                "اطلاعات مالک با کد ملی واردشده تطابق کامل ندارد؛ پرونده برای بررسی کارشناس ارجاع شد.");
        }

        // VER-02 —: → →.
        if (!byKind.TryGetValue(VerificationServiceKind.PostalCode, out var postal))
        {
            Escalate(
                InquiryDecisionOutcome.NeedsCorrection,
                PostalInvalidCode,
                "کدپستی معتبر نیست یا با نشانی ثبت‌شده تطابق ندارد. کدپستی ۱۰ رقمی صحیح را وارد کنید.");
        }
        else if (postal.State == VerificationServiceState.Unavailable)
        {
            Escalate(
                InquiryDecisionOutcome.Referred,
                PostalUnavailableCode,
                "سامانه املاک و اسکان در دسترس نیست؛ کدپستی برای بررسی کارشناس ثبت شد.");
        }
        else if (postal.State != VerificationServiceState.Success)
        {
            Escalate(
                InquiryDecisionOutcome.NeedsCorrection,
                PostalInvalidCode,
                "کدپستی معتبر نیست یا با نشانی ثبت‌شده تطابق ندارد. کدپستی ۱۰ رقمی صحیح را وارد کنید.");
        }

        // VER-03 —: → « » (.).
        if (!byKind.TryGetValue(VerificationServiceKind.InsuranceHistory, out var history))
        {
            Escalate(
                InquiryDecisionOutcome.Referred,
                HistoryUnavailableCode,
                "سابقه بیمه در دسترس نیست؛ پرونده برای بررسی کارشناس ارجاع شد.");
        }
        else if (history.State == VerificationServiceState.Unavailable)
        {
            reasons.Add(new InquiryDecisionReason(
                HistoryDegradedCode,
                "سابقه بیمه دریافت نشد؛ در صورت تأیید، تخفیف عدم خسارت بعداً اعمال می‌شود."));
        }
        else if (history.State != VerificationServiceState.Success)
        {
            Escalate(
                InquiryDecisionOutcome.Referred,
                HistoryUnavailableCode,
                "سابقه بیمه در دسترس نیست؛ پرونده برای بررسی کارشناس ارجاع شد.");
        }
        else
        {
            discount = ParsePercent(history.Read("noClaimDiscountPercent"));
            if (string.Equals(history.Read("hasClaims"), "true", StringComparison.OrdinalIgnoreCase))
            {
                reasons.Add(new InquiryDecisionReason(
                    HistoryClaimsCode,
                    "سابقه خسارت در سال گذشته ثبت شده است؛ تخفیف عدم خسارت اعمال نمی‌شود."));
            }
        }

        if (outcome == InquiryDecisionOutcome.Approved)
        {
            reasons.Add(new InquiryDecisionReason(ReadyCode, "استعلام تکمیل شد؛ آماده دریافت نرخ شرکت‌ها."));
        }

        return new InquiryDecision(outcome, reasons, discount, DateTimeOffset.UtcNow);
    }

    private static int ParsePercent(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Clamp(parsed, 0, 70)
            : 0;
}
