using Babimeh.Application.Billing;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Infrastructure.Billing;

/// <summary>
/// Resolves the tenant plan and current monthly consumption from a fresh scope so the guard can be
/// used from singletons (OTP SMS) and scoped services (document OCR) alike.
/// </summary>
public sealed class PlanQuotaGuard(IServiceScopeFactory scopeFactory) : IQuotaGuard
{
    public async Task<bool> CanConsumeAsync(
        string tenantCode,
        string kind,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantCode);

        await using var scope = scopeFactory.CreateAsyncScope();
        var subscriptions = scope.ServiceProvider.GetRequiredService<ITenantSubscriptionStore>();
        var plans = scope.ServiceProvider.GetRequiredService<ISubscriptionPlanStore>();
        var consumption = scope.ServiceProvider.GetRequiredService<IConsumptionCounter>();

        var subscription = await subscriptions.FindAsync(tenantCode, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            return true;
        }

        var plan = await plans.FindAsync(subscription.PlanCode, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return true;
        }

        int? quota = kind switch
        {
            ConsumptionKinds.Sms => plan.SmsQuota,
            ConsumptionKinds.Ocr => plan.OcrQuota,
            _ => null,
        };

        if (quota is not { } limit)
        {
            return true;
        }

        var used = await consumption.GetMonthlyAsync(tenantCode, kind, cancellationToken).ConfigureAwait(false);
        return used < limit;
    }
}
