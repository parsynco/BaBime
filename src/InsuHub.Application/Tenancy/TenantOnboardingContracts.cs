using InsuHub.Domain.Tenancy;

namespace InsuHub.Application.Tenancy;

public sealed record OnboardingActor(Guid UserId, string Email);

public sealed record TenantOnboardingView(
    Tenant Tenant,
    TenantOnboarding Onboarding,
    IReadOnlyList<OnboardingStepInfo> Steps);

public sealed record OnboardingStepInfo(
    int Step,
    string Code,
    string Title,
    string Owner,
    string Output,
    string Condition,
    bool IsCompleted,
    bool CanComplete,
    DateTimeOffset? CompletedAt);

public sealed record OnboardingCommandResult(bool Succeeded, string? ErrorCode = null, string? ErrorMessage = null)
{
    public static OnboardingCommandResult Ok() => new(true);
    public static OnboardingCommandResult Fail(string code, string message) => new(false, code, message);
}

public interface ITenantOnboardingService
{
    Task<TenantOnboardingView?> GetAsync(string tenantCode, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT1Async(OnboardingActor actor, string tenantCode, string? legalName, string? nationalId, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT2Async(OnboardingActor actor, string tenantCode, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT3Async(OnboardingActor actor, string tenantCode, IReadOnlyList<string> companyCodes, string? ruleSetCode, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT4Async(OnboardingActor actor, string tenantCode, string planCode, string billingPeriod, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT5Async(OnboardingActor actor, string tenantCode, string invitedAdminEmail, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT6Async(OnboardingActor actor, string tenantCode, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT7Async(OnboardingActor actor, string tenantCode, string? note, CancellationToken cancellationToken = default);
    Task<OnboardingCommandResult> CompleteT8Async(OnboardingActor actor, string tenantCode, CancellationToken cancellationToken = default);
    Task EnsureInitializedAsync(string tenantCode, DateTimeOffset createdAt, CancellationToken cancellationToken = default);
}

public interface ITenantOnboardingStore
{
    Task<TenantOnboarding?> FindAsync(string tenantCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, TenantOnboarding>> ListByTenantCodesAsync(IReadOnlyList<string> tenantCodes, CancellationToken cancellationToken = default);
    Task UpsertAsync(TenantOnboarding onboarding, CancellationToken cancellationToken = default);
}
