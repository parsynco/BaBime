namespace Babimeh.Application.Billing;

/// <summary>Plan quota consumption kinds (FR-BIZ-002/003).</summary>
public static class ConsumptionKinds
{
    public const string Ocr = "ocr";
    public const string Sms = "sms";
}

/// <summary>
/// Monthly plan quota consumption counter per tenant. Period key is the UTC calendar month
/// and the counter is increment-only; in DB mode stored in `tenant_consumption`
/// in-memory mode is only for tests/demo without a database.
/// </summary>
public interface IConsumptionCounter
{
    Task RecordAsync(
        string tenantCode,
        string kind,
        int amount = 1,
        CancellationToken cancellationToken = default);

    Task<int> GetMonthlyAsync(
        string tenantCode,
        string kind,
        CancellationToken cancellationToken = default);
}
