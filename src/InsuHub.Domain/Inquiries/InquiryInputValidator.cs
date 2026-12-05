namespace InsuHub.Domain.Inquiries;

/// <summary>
/// (FR-CUST-002)..
/// </summary>
public static class InquiryInputValidator
{
    public static IReadOnlyList<string> Validate(InquiryInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<string>();

        if (input.Plate.Length is < 6 or > 10)
        {
            errors.Add("پلاک خودرو معتبر نیست.");
        }

        if (input.OwnerNationalId.Length != 10)
        {
            errors.Add("کد ملی مالک باید ۱۰ رقم باشد.");
        }

        if (input.BirthDate == DateOnly.MinValue)
        {
            errors.Add("تاریخ تولد باید به شکل yyyy-MM-dd باشد.");
        }

        if (input.Mobile.Length != 11 || !input.Mobile.StartsWith("09", StringComparison.Ordinal))
        {
            errors.Add("شماره موبایل باید ۱۱ رقم و با ۰۹ شروع شود.");
        }

        if (input.PostalCode.Length != 10)
        {
            errors.Add("کدپستی باید ۱۰ رقم باشد.");
        }

        return errors;
    }
}
