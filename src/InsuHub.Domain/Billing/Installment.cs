namespace InsuHub.Domain.Billing;

public enum InstallmentStatus
{
    Pending = 0,
    Paid = 1,
    Overdue = 2,
    Cancelled = 3,
}

/// <summary>
/// A single scheduled payment that is part of an installment plan attached to an order.
/// </summary>
public sealed class Installment
{
    private Installment(
        Guid id,
        string tenantCode,
        Guid planId,
        string orderId,
        int number,
        DateTimeOffset dueDate,
        long amount,
        InstallmentStatus status,
        DateTimeOffset? paidAt,
        string? referenceId,
        DateTimeOffset createdAt)
    {
        Id = id;
        TenantCode = tenantCode;
        PlanId = planId;
        OrderId = orderId;
        Number = number;
        DueDate = dueDate;
        Amount = amount;
        Status = status;
        PaidAt = paidAt;
        ReferenceId = referenceId;
        CreatedAt = createdAt;
    }

    public Installment(
        Guid id,
        string tenantCode,
        Guid planId,
        string orderId,
        int number,
        DateTimeOffset dueDate,
        long amount,
        DateTimeOffset createdAt)
        : this(id, tenantCode, planId, orderId, number, dueDate, amount, InstallmentStatus.Pending, null, null, createdAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1, nameof(number));
    }

    public Guid Id { get; }
    public string TenantCode { get; }
    public Guid PlanId { get; }
    public string OrderId { get; }
    public int Number { get; }
    public DateTimeOffset DueDate { get; }
    public long Amount { get; }
    public InstallmentStatus Status { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public string? ReferenceId { get; private set; }
    public DateTimeOffset CreatedAt { get; }

    public void MarkPaid(string referenceId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceId);
        if (Status == InstallmentStatus.Paid) return;
        if (Status is InstallmentStatus.Cancelled) throw new InvalidOperationException("Cancelled installment cannot be paid.");
        Status = InstallmentStatus.Paid;
        PaidAt = now;
        ReferenceId = referenceId;
    }

    public void MarkOverdue() { if (Status == InstallmentStatus.Pending) Status = InstallmentStatus.Overdue; }
    public void Cancel() { if (Status != InstallmentStatus.Paid) Status = InstallmentStatus.Cancelled; }

    public static Installment Restore(
        Guid id,
        string tenantCode,
        Guid planId,
        string orderId,
        int number,
        DateTimeOffset dueDate,
        long amount,
        InstallmentStatus status,
        DateTimeOffset? paidAt,
        string? referenceId,
        DateTimeOffset createdAt) =>
        new(id, tenantCode, planId, orderId, number, dueDate, amount, status, paidAt, referenceId, createdAt);
}