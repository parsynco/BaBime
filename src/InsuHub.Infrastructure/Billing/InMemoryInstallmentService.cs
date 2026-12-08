using System.Collections.Concurrent;
using InsuHub.Application.Billing;
using InsuHub.Domain.Billing;

namespace InsuHub.Infrastructure.Billing;

public sealed class InMemoryInstallmentService(TimeProvider timeProvider) : IInstallmentService
{
    private readonly ConcurrentDictionary<Guid, InstallmentPlan> _plans = new();
    private readonly ConcurrentDictionary<Guid, Installment> _installments = new();

    public Task<IReadOnlyList<InstallmentPlan>> ListPlansAsync(string tenantCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InstallmentPlan>>(_plans.Values.Where(p => p.TenantCode == tenantCode).OrderByDescending(p => p.CreatedAt).ToList());

    public Task<InstallmentPlan> CreatePlanAsync(string tenantCode, InstallmentPlanCommand command, CancellationToken cancellationToken = default)
    {
        var plan = new InstallmentPlan(Guid.NewGuid(), tenantCode, command.Name.Trim(), command.NumberOfInstallments, command.IntervalDays, command.DownPaymentPercent, command.InterestRatePercent, command.MinAmount, command.MaxAmount, timeProvider.GetUtcNow());
        _plans[plan.Id] = plan;
        return Task.FromResult(plan);
    }

    public Task UpdatePlanAsync(string tenantCode, Guid planId, InstallmentPlanCommand command, CancellationToken cancellationToken = default)
    {
        if (!_plans.TryGetValue(planId, out var plan) || plan.TenantCode != tenantCode) throw new InvalidOperationException("Installment plan not found.");
        plan.Rename(command.Name);
        plan.UpdateTerms(command.NumberOfInstallments, command.IntervalDays, command.DownPaymentPercent, command.InterestRatePercent, command.MinAmount, command.MaxAmount);
        return Task.CompletedTask;
    }

    public Task DeactivatePlanAsync(string tenantCode, Guid planId, CancellationToken cancellationToken = default)
    {
        if (!_plans.TryGetValue(planId, out var plan) || plan.TenantCode != tenantCode) throw new InvalidOperationException("Installment plan not found.");
        plan.Deactivate();
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<InstallmentPlan>> GetApplicablePlansAsync(string tenantCode, long amount, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InstallmentPlan>>(_plans.Values.Where(p => p.TenantCode == tenantCode && p.AppliesTo(amount)).ToList());

    public Task<IReadOnlyList<Installment>> CreateScheduleAsync(string tenantCode, Guid planId, string orderId, long totalAmount, DateTimeOffset startDate, CancellationToken cancellationToken = default)
    {
        if (!_plans.TryGetValue(planId, out var plan) || plan.TenantCode != tenantCode) throw new InvalidOperationException("Installment plan not found.");
        if (!plan.AppliesTo(totalAmount)) throw new InvalidOperationException("Installment plan is not applicable to this amount.");
        var existing = _installments.Values.Where(i => i.TenantCode == tenantCode && i.OrderId == orderId).OrderBy(i => i.Number).ToList();
        if (existing.Count > 0) return Task.FromResult<IReadOnlyList<Installment>>(existing);

        var totalWithInterest = totalAmount + (long)Math.Round(totalAmount * (plan.InterestRatePercent / 100m));
        var downPayment = (long)Math.Round(totalWithInterest * (plan.DownPaymentPercent / 100m));
        var remaining = totalWithInterest - downPayment;
        var perInstallment = plan.NumberOfInstallments == 0 ? remaining : remaining / plan.NumberOfInstallments;
        var remainder = remaining - (perInstallment * plan.NumberOfInstallments);

        var now = timeProvider.GetUtcNow();
        var items = new List<Installment>();
        var number = 1;
        if (downPayment > 0) items.Add(new Installment(Guid.NewGuid(), tenantCode, plan.Id, orderId, number++, startDate, downPayment, now));
        for (var i = 0; i < plan.NumberOfInstallments; i++)
        {
            var due = startDate.AddDays(plan.IntervalDays * (i + 1));
            var amount = perInstallment + (i == plan.NumberOfInstallments - 1 ? remainder : 0);
            if (amount <= 0) continue;
            items.Add(new Installment(Guid.NewGuid(), tenantCode, plan.Id, orderId, number++, due, amount, now));
        }
        foreach (var item in items) _installments[item.Id] = item;
        return Task.FromResult<IReadOnlyList<Installment>>(items);
    }

    public Task<IReadOnlyList<Installment>> ListByOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Installment>>(_installments.Values.Where(i => i.TenantCode == tenantCode && i.OrderId == orderId).OrderBy(i => i.Number).ToList());

    public Task MarkPaidAsync(string tenantCode, Guid installmentId, string referenceId, DateTimeOffset paidAt, CancellationToken cancellationToken = default)
    {
        if (!_installments.TryGetValue(installmentId, out var item) || item.TenantCode != tenantCode) throw new InvalidOperationException("Installment not found.");
        item.MarkPaid(referenceId, paidAt);
        return Task.CompletedTask;
    }
}