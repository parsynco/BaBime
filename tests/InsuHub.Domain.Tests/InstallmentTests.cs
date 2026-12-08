using InsuHub.Domain.Billing;

namespace InsuHub.Domain.Tests;

public sealed class InstallmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MarkPaidIsIdempotent()
    {
        var inst = new Installment(Guid.NewGuid(), "demo", Guid.NewGuid(), "order-1", 1, Now.AddDays(30), 1000, Now);
        inst.MarkPaid("REF-1", Now);
        Assert.Equal(InstallmentStatus.Paid, inst.Status);
        Assert.Equal("REF-1", inst.ReferenceId);
        inst.MarkPaid("REF-2", Now.AddDays(1));
        Assert.Equal("REF-1", inst.ReferenceId);
    }

    [Fact]
    public void CancelledCannotBePaid()
    {
        var inst = new Installment(Guid.NewGuid(), "demo", Guid.NewGuid(), "order-1", 1, Now.AddDays(30), 1000, Now);
        inst.Cancel();
        Assert.Equal(InstallmentStatus.Cancelled, inst.Status);
        Assert.Throws<InvalidOperationException>(() => inst.MarkPaid("REF", Now));
    }

    [Fact]
    public void PaidCannotBeCancelled()
    {
        var inst = new Installment(Guid.NewGuid(), "demo", Guid.NewGuid(), "order-1", 1, Now.AddDays(30), 1000, Now);
        inst.MarkPaid("REF", Now);
        inst.Cancel();
        Assert.Equal(InstallmentStatus.Paid, inst.Status);
    }

    [Fact]
    public void MarkOverdueOnlyPending()
    {
        var inst = new Installment(Guid.NewGuid(), "demo", Guid.NewGuid(), "order-1", 1, Now.AddDays(30), 1000, Now);
        inst.MarkOverdue();
        Assert.Equal(InstallmentStatus.Overdue, inst.Status);
        var paid = new Installment(Guid.NewGuid(), "demo", Guid.NewGuid(), "order-1", 2, Now.AddDays(30), 1000, Now);
        paid.MarkPaid("REF", Now);
        paid.MarkOverdue();
        Assert.Equal(InstallmentStatus.Paid, paid.Status);
    }

    [Fact]
    public void InvalidConstructorThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Installment(Guid.NewGuid(), "demo", Guid.NewGuid(), "order-1", 1, Now, 0, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Installment(Guid.NewGuid(), "demo", Guid.NewGuid(), "order-1", 0, Now, 1000, Now));
    }
}