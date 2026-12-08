using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;

namespace InsuHub.Infrastructure.Billing;

public sealed class AggregateInstallmentService(IAggregateRepository repository, TimeProvider timeProvider) : IInstallmentService
{
    public async Task<IReadOnlyList<InstallmentPlan>> ListPlansAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListAsync(tenantCode, AggregateRecordTypes.InstallmentPlan, cancellationToken).ConfigureAwait(false);
        return records.Select(AggregateMappings.ToInstallmentPlan).OrderByDescending(p => p.CreatedAt).ToList();
    }

    public async Task<InstallmentPlan> CreatePlanAsync(string tenantCode, InstallmentPlanCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Name);
        var plan = new InstallmentPlan(
            Guid.NewGuid(),
            tenantCode,
            command.Name.Trim(),
            command.NumberOfInstallments,
            command.IntervalDays,
            command.DownPaymentPercent,
            command.InterestRatePercent,
            command.MinAmount,
            command.MaxAmount,
            timeProvider.GetUtcNow());
        await repository.UpsertAsync(AggregateMappings.ToRecord(plan), cancellationToken).ConfigureAwait(false);
        return plan;
    }

    public async Task UpdatePlanAsync(string tenantCode, Guid planId, InstallmentPlanCommand command, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAsync(tenantCode, AggregateRecordTypes.InstallmentPlan, planId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Installment plan not found.");
        var plan = AggregateMappings.ToInstallmentPlan(record);
        plan.Rename(command.Name);
        plan.UpdateTerms(command.NumberOfInstallments, command.IntervalDays, command.DownPaymentPercent, command.InterestRatePercent, command.MinAmount, command.MaxAmount);
        await repository.UpsertAsync(AggregateMappings.ToRecord(plan), cancellationToken).ConfigureAwait(false);
    }

    public async Task DeactivatePlanAsync(string tenantCode, Guid planId, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAsync(tenantCode, AggregateRecordTypes.InstallmentPlan, planId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Installment plan not found.");
        var plan = AggregateMappings.ToInstallmentPlan(record);
        plan.Deactivate();
        await repository.UpsertAsync(AggregateMappings.ToRecord(plan), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InstallmentPlan>> GetApplicablePlansAsync(string tenantCode, long amount, CancellationToken cancellationToken = default)
    {
        var plans = await ListPlansAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        return plans.Where(p => p.AppliesTo(amount)).ToList();
    }

    public async Task<IReadOnlyList<Installment>> CreateScheduleAsync(
        string tenantCode,
        Guid planId,
        string orderId,
        long totalAmount,
        DateTimeOffset startDate,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(totalAmount);
        var record = await repository.FindAsync(tenantCode, AggregateRecordTypes.InstallmentPlan, planId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Installment plan not found.");
        var plan = AggregateMappings.ToInstallmentPlan(record);
        if (!plan.AppliesTo(totalAmount))
            throw new InvalidOperationException("Installment plan is not applicable to this amount.");

        var existing = await repository.ListByParentAsync(tenantCode, AggregateRecordTypes.Installment, AggregateMappings.StableId(orderId), cancellationToken).ConfigureAwait(false);
        if (existing.Count > 0)
            return existing.Select(AggregateMappings.ToInstallment).OrderBy(i => i.Number).ToList();

        var totalWithInterest = totalAmount + (long)Math.Round(totalAmount * (plan.InterestRatePercent / 100m));
        var downPayment = (long)Math.Round(totalWithInterest * (plan.DownPaymentPercent / 100m));
        var remaining = totalWithInterest - downPayment;
        var perInstallment = plan.NumberOfInstallments == 0 ? remaining : remaining / plan.NumberOfInstallments;
        var remainder = remaining - (perInstallment * plan.NumberOfInstallments);

        var now = timeProvider.GetUtcNow();
        var items = new List<Installment>();
        var number = 1;
        if (downPayment > 0)
        {
            items.Add(new Installment(Guid.NewGuid(), tenantCode, plan.Id, orderId, number++, startDate, downPayment, now));
        }
        for (var i = 0; i < plan.NumberOfInstallments; i++)
        {
            var due = startDate.AddDays(plan.IntervalDays * (i + 1));
            var amount = perInstallment + (i == plan.NumberOfInstallments - 1 ? remainder : 0);
            if (amount <= 0) continue;
            items.Add(new Installment(Guid.NewGuid(), tenantCode, plan.Id, orderId, number++, due, amount, now));
        }

        foreach (var item in items)
        {
            await repository.UpsertAsync(AggregateMappings.ToRecord(item), cancellationToken).ConfigureAwait(false);
        }

        return items;
    }

    public async Task<IReadOnlyList<Installment>> ListByOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default)
    {
        var records = await repository.ListByParentAsync(tenantCode, AggregateRecordTypes.Installment, AggregateMappings.StableId(orderId), cancellationToken).ConfigureAwait(false);
        return records.Select(AggregateMappings.ToInstallment).OrderBy(i => i.Number).ToList();
    }

    public async Task MarkPaidAsync(string tenantCode, Guid installmentId, string referenceId, DateTimeOffset paidAt, CancellationToken cancellationToken = default)
    {
        var record = await repository.FindAsync(tenantCode, AggregateRecordTypes.Installment, installmentId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Installment not found.");
        var item = AggregateMappings.ToInstallment(record);
        item.MarkPaid(referenceId, paidAt);
        await repository.UpsertAsync(AggregateMappings.ToRecord(item), cancellationToken).ConfigureAwait(false);
    }
}