using InsuHub.Domain.Billing;

namespace InsuHub.Application.Billing;

public sealed record InstallmentPlanCommand(
    string Name,
    int NumberOfInstallments,
    int IntervalDays,
    int DownPaymentPercent,
    int InterestRatePercent,
    long MinAmount,
    long MaxAmount);

public sealed record InstallmentScheduleResult(
    Guid PlanId,
    IReadOnlyList<Installment> Installments);

public interface IInstallmentService
{
    Task<IReadOnlyList<InstallmentPlan>> ListPlansAsync(string tenantCode, CancellationToken cancellationToken = default);

    Task<InstallmentPlan> CreatePlanAsync(string tenantCode, InstallmentPlanCommand command, CancellationToken cancellationToken = default);

    Task UpdatePlanAsync(string tenantCode, Guid planId, InstallmentPlanCommand command, CancellationToken cancellationToken = default);

    Task DeactivatePlanAsync(string tenantCode, Guid planId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InstallmentPlan>> GetApplicablePlansAsync(string tenantCode, long amount, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Installment>> CreateScheduleAsync(
        string tenantCode,
        Guid planId,
        string orderId,
        long totalAmount,
        DateTimeOffset startDate,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Installment>> ListByOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default);

    Task MarkPaidAsync(string tenantCode, Guid installmentId, string referenceId, DateTimeOffset paidAt, CancellationToken cancellationToken = default);
}