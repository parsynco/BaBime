namespace InsuHub.Domain.Billing;

/// <summary>
/// Tenant-defined installment plan used for paying insurance premiums (and other
/// platform charges) in multiple scheduled payments.
/// </summary>
public sealed class InstallmentPlan
{
    private InstallmentPlan(
        Guid id,
        string tenantCode,
        string name,
        int numberOfInstallments,
        int intervalDays,
        int downPaymentPercent,
        int interestRatePercent,
        long minAmount,
        long maxAmount,
        bool isActive,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        TenantCode = tenantCode;
        Name = name;
        NumberOfInstallments = numberOfInstallments;
        IntervalDays = intervalDays;
        DownPaymentPercent = downPaymentPercent;
        InterestRatePercent = interestRatePercent;
        MinAmount = minAmount;
        MaxAmount = maxAmount;
        IsActive = isActive;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public InstallmentPlan(
        Guid id,
        string tenantCode,
        string name,
        int numberOfInstallments,
        int intervalDays,
        int downPaymentPercent,
        int interestRatePercent,
        long minAmount,
        long maxAmount,
        DateTimeOffset createdAt)
        : this(id, tenantCode, name, numberOfInstallments, intervalDays, downPaymentPercent, interestRatePercent, minAmount, maxAmount, true, createdAt, createdAt)
    {
        Validate(numberOfInstallments, intervalDays, downPaymentPercent, interestRatePercent, minAmount, maxAmount);
    }

    public Guid Id { get; }
    public string TenantCode { get; }
    public string Name { get; private set; }
    public int NumberOfInstallments { get; private set; }
    public int IntervalDays { get; private set; }
    public int DownPaymentPercent { get; private set; }
    public int InterestRatePercent { get; private set; }
    public long MinAmount { get; private set; }
    public long MaxAmount { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        Touch();
    }

    public void UpdateTerms(int numberOfInstallments, int intervalDays, int downPaymentPercent, int interestRatePercent, long minAmount, long maxAmount)
    {
        Validate(numberOfInstallments, intervalDays, downPaymentPercent, interestRatePercent, minAmount, maxAmount);
        NumberOfInstallments = numberOfInstallments;
        IntervalDays = intervalDays;
        DownPaymentPercent = downPaymentPercent;
        InterestRatePercent = interestRatePercent;
        MinAmount = minAmount;
        MaxAmount = maxAmount;
        Touch();
    }

    public void Activate() { IsActive = true; Touch(); }
    public void Deactivate() { IsActive = false; Touch(); }

    public bool AppliesTo(long amount) =>
        IsActive && amount >= MinAmount && (MaxAmount == 0 || amount <= MaxAmount);

    private void Touch() => UpdatedAt = DateTimeOffset.UtcNow;

    private static void Validate(int numberOfInstallments, int intervalDays, int downPaymentPercent, int interestRatePercent, long minAmount, long maxAmount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(numberOfInstallments);
        ArgumentOutOfRangeException.ThrowIfLessThan(intervalDays, 1, nameof(intervalDays));
        ArgumentOutOfRangeException.ThrowIfLessThan(downPaymentPercent, 0, nameof(downPaymentPercent));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(downPaymentPercent, 100, nameof(downPaymentPercent));
        ArgumentOutOfRangeException.ThrowIfNegative(interestRatePercent, nameof(interestRatePercent));
        ArgumentOutOfRangeException.ThrowIfNegative(minAmount, nameof(minAmount));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAmount, minAmount, nameof(maxAmount));
    }

    public static InstallmentPlan Restore(
        Guid id,
        string tenantCode,
        string name,
        int numberOfInstallments,
        int intervalDays,
        int downPaymentPercent,
        int interestRatePercent,
        long minAmount,
        long maxAmount,
        bool isActive,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt) =>
        new(id, tenantCode, name, numberOfInstallments, intervalDays, downPaymentPercent, interestRatePercent, minAmount, maxAmount, isActive, createdAt, updatedAt);
}