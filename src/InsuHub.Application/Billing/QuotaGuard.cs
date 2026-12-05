namespace InsuHub.Application.Billing;

/// <summary>
/// Enforces monthly plan quotas before paid side effects happen (FR-BIZ-002).
/// A tenant without a subscription or a plan without the relevant quota is unlimited.
/// </summary>
public interface IQuotaGuard
{
    Task<bool> CanConsumeAsync(
        string tenantCode,
        string kind,
        CancellationToken cancellationToken = default);
}
