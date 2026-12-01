using Babimeh.Domain.Tenancy;

namespace Babimeh.Domain.Billing;

/// <summary>
/// tenant (FR-BIZ-002/003).
/// (tenant yyyy-MM).
/// </summary>
public sealed class TenantConsumption
{
    public const int MaxKindLength = 32;
    public const int PeriodLength = 7;

    private TenantConsumption()
    {
        TenantCode = string.Empty;
        Kind = string.Empty;
        Period = string.Empty;
    }

    private TenantConsumption(string tenantCode, string kind, string period, int count, DateTimeOffset now)
    {
        TenantCode = tenantCode;
        Kind = kind;
        Period = period;
        Count = count;
        UpdatedAt = now;
    }

    public string TenantCode { get; private set; }

    public string Kind { get; private set; }

    public string Period { get; private set; }

    public int Count { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static TenantConsumption Create(
        string tenantCode,
        string kind,
        string period,
        int count,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (period.Length != PeriodLength)
        {
            throw new ArgumentException("Consumption period must use yyyy-MM.", nameof(period));
        }

        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Consumption count cannot be negative.");
        }

        return new TenantConsumption(
            Tenant.NormalizeCode(tenantCode),
            NormalizeKind(kind),
            period,
            count,
            now);
    }

    public static string NormalizeKind(string kind) =>
        kind.Trim().ToLowerInvariant() switch
        {
            "ocr" => "ocr",
            "sms" => "sms",
            _ => throw new ArgumentException($"Unsupported consumption kind '{kind}'.", nameof(kind)),
        };

    public void Increment(int amount, DateTimeOffset now)
    {
        if (amount <= 0)
        {
            return;
        }

        Count += amount;
        UpdatedAt = now;
    }
}
