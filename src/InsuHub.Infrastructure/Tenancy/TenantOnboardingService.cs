using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Identity;
using InsuHub.Application.Pricing;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Tenancy;

namespace InsuHub.Infrastructure.Tenancy;

public sealed class TenantOnboardingService(
    ITenantDirectory tenants,
    ITenantOnboardingStore store,
    IInsuranceCompanyStore companies,
    IRuleSetStore ruleSets,
    ISubscriptionPlanStore plans,
    ITenantSubscriptionStore subscriptions,
    IStaffDirectory staff,
    IAuditLog audit,
    TimeProvider timeProvider) : ITenantOnboardingService
{
    private static readonly (int Step, string Code, string Title, string Owner, string Output, string Condition)[] StepDefs =
    [
        (1, "T1", "ثبت tenant", "مدیر کل", "رکورد trial", "کد و دامنه یکتا"),
        (2, "T2", "تنظیم برندینگ", "مدیر کل یا مدیر tenant", "لوگو/رنگ/نام", "فایل معتبر و کنتراست کافی"),
        (3, "T3", "اتصال شرکت‌های بیمه و RuleSet", "مدیر کل", "فهرست شرکت‌های فعال", "حداقل یک شرکت"),
        (4, "T4", "تعیین پلن و دوره", "مدیر کل", "اشتراک active", "پلن موجود"),
        (5, "T5", "دعوت مدیر tenant", "مدیر کل", "ایمیل/پیامک دعوت", "پذیرش لینک"),
        (6, "T6", "تعریف کارشناسان", "مدیر tenant", "کاربران active", "حداقل یک کارشناس"),
        (7, "T7", "آزمون در sandbox", "مدیر کل + tenant", "گزارش تست", "استعلام و quote موفق"),
        (8, "T8", "فعال‌سازی", "مدیر کل", "status=active", "همه گام‌ها تکمیل"),
    ];

    public async Task<TenantOnboardingView?> GetAsync(string tenantCode, CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var tenant = await tenants.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return null;
        }

        var onboarding = await GetOrCreateAsync(code, tenant, cancellationToken).ConfigureAwait(false);
        return new TenantOnboardingView(tenant, onboarding, BuildSteps(onboarding));
    }

    public async Task EnsureInitializedAsync(
        string tenantCode,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var existing = await store.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return;
        }

        await store.UpsertAsync(
            new TenantOnboarding { TenantCode = code, T1CompletedAt = createdAt },
            cancellationToken).ConfigureAwait(false);
    }

    public Task<OnboardingCommandResult> CompleteT1Async(
        OnboardingActor actor,
        string tenantCode,
        string? legalName,
        string? nationalId,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            1,
            (tenant, onboarding, now) =>
            {
                onboarding.LegalName = Normalize(legalName);
                onboarding.NationalId = Normalize(nationalId);
                onboarding.T1CompletedAt ??= now;
                return Task.FromResult(OnboardingCommandResult.Ok());
            },
            "tenant.onboarding.t1_completed",
            "اطلاعات اولیه tenant تأیید شد.",
            cancellationToken);

    public Task<OnboardingCommandResult> CompleteT2Async(
        OnboardingActor actor,
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            2,
            (tenant, onboarding, now) =>
            {
                if (string.IsNullOrWhiteSpace(tenant.Branding.DisplayName)
                    || string.IsNullOrWhiteSpace(tenant.Branding.PrimaryColor))
                {
                    return Task.FromResult(OnboardingCommandResult.Fail(
                        "ONBOARDING_BRANDING_REQUIRED",
                        "برندینگ tenant ناقص است."));
                }

                onboarding.T2CompletedAt ??= now;
                return Task.FromResult(OnboardingCommandResult.Ok());
            },
            "tenant.onboarding.t2_completed",
            "برندینگ tenant تأیید شد.",
            cancellationToken);

    public Task<OnboardingCommandResult> CompleteT3Async(
        OnboardingActor actor,
        string tenantCode,
        IReadOnlyList<string> companyCodes,
        string? ruleSetCode,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            3,
            async (tenant, onboarding, now) =>
            {
                var codes = (companyCodes ?? [])
                    .Select(code => (code ?? string.Empty).Trim().ToLowerInvariant())
                    .Where(code => code.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (codes.Length == 0)
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_COMPANY_REQUIRED",
                        "حداقل یک شرکت بیمه باید انتخاب شود.");
                }

                var allCompanies = await companies.ListAsync(cancellationToken).ConfigureAwait(false);
                var activeCodes = allCompanies
                    .Where(company => company.IsActive)
                    .Select(company => company.Code)
                    .ToHashSet(StringComparer.Ordinal);
                if (codes.Any(code => !activeCodes.Contains(code)))
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_COMPANY_INVALID",
                        "شرکت انتخاب‌شده فعال نیست یا وجود ندارد.");
                }

                string? normalizedRuleSet = null;
                var candidate = Normalize(ruleSetCode);
                if (candidate is not null)
                {
                    normalizedRuleSet = candidate.ToLowerInvariant();
                    var allRuleSets = await ruleSets.ListAsync(cancellationToken).ConfigureAwait(false);
                    if (!allRuleSets.Any(ruleSet =>
                        string.Equals(ruleSet.Code, normalizedRuleSet, StringComparison.Ordinal)))
                    {
                        return OnboardingCommandResult.Fail(
                            "ONBOARDING_RULESET_INVALID",
                            "RuleSet انتخاب‌شده وجود ندارد.");
                    }
                }

                onboarding.SelectedCompanyCodes = string.Join(',', codes);
                onboarding.SelectedRuleSetCode = normalizedRuleSet;
                onboarding.T3CompletedAt ??= now;
                return OnboardingCommandResult.Ok();
            },
            "tenant.onboarding.t3_completed",
            "شرکت‌های بیمه و RuleSet tenant تأیید شد.",
            cancellationToken);

    public Task<OnboardingCommandResult> CompleteT4Async(
        OnboardingActor actor,
        string tenantCode,
        string planCode,
        string billingPeriod,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            4,
            async (tenant, onboarding, now) =>
            {
                var planCodeInput = Normalize(planCode);
                var period = (billingPeriod ?? string.Empty).Trim().ToLowerInvariant();
                if (planCodeInput is null)
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_PLAN_REQUIRED",
                        "پلن را انتخاب کنید.");
                }

                if (!TenantSubscription.IsValidPeriod(period))
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_PERIOD_INVALID",
                        "دوره صورتحساب نامعتبر است.");
                }

                var plan = await plans.FindAsync(planCodeInput, cancellationToken).ConfigureAwait(false);
                if (plan is null || !plan.IsActive)
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_PLAN_INVALID",
                        "پلن انتخاب‌شده وجود ندارد یا غیرفعال است.");
                }

                onboarding.PlanCode = plan.Code;
                onboarding.BillingPeriod = period;
                onboarding.T4CompletedAt ??= now;

                // tenant / (FR-BIZ-001).
                var existing = await subscriptions
                    .FindAsync(tenant.Code, cancellationToken)
                    .ConfigureAwait(false);
                if (existing is null)
                {
                    await subscriptions.UpsertAsync(
                        TenantSubscription.Create(tenant.Code, plan.Code, period, now),
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    existing.ChangePlan(plan.Code, period, now);
                    await subscriptions.UpsertAsync(existing, cancellationToken).ConfigureAwait(false);
                }

                return OnboardingCommandResult.Ok();
            },
            "tenant.onboarding.t4_completed",
            "پلن و دوره tenant ثبت شد.",
            cancellationToken);

    public Task<OnboardingCommandResult> CompleteT5Async(
        OnboardingActor actor,
        string tenantCode,
        string invitedAdminEmail,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            5,
            async (tenant, onboarding, now) =>
            {
                var email = (invitedAdminEmail ?? string.Empty).Trim().ToLowerInvariant();
                if (!email.Contains('@', StringComparison.Ordinal))
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_EMAIL_INVALID",
                        "ایمیل مدیر tenant معتبر نیست.");
                }

                var existing = await staff.FindByEmailAsync(email, cancellationToken).ConfigureAwait(false);
                if (existing is not null
                    && !string.Equals(existing.TenantCode, tenant.Code, StringComparison.OrdinalIgnoreCase))
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_EMAIL_TENANT_MISMATCH",
                        "این ایمیل به tenant دیگری تعلق دارد.");
                }

                onboarding.InvitedAdminEmail = email;
                onboarding.T5CompletedAt ??= now;
                return OnboardingCommandResult.Ok();
            },
            "tenant.onboarding.t5_completed",
            "دعوت مدیر tenant ثبت شد.",
            cancellationToken);

    public Task<OnboardingCommandResult> CompleteT6Async(
        OnboardingActor actor,
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            6,
            async (tenant, onboarding, now) =>
            {
                var users = await staff.ListForTenantAsync(tenant.Code, cancellationToken).ConfigureAwait(false);
                if (!users.Any(user => user.Status == StaffUserStatus.Active))
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_STAFF_REQUIRED",
                        "حداقل یک کاربر فعال برای این tenant لازم است.");
                }

                onboarding.T6CompletedAt ??= now;
                return OnboardingCommandResult.Ok();
            },
            "tenant.onboarding.t6_completed",
            "کاربران tenant تأیید شد.",
            cancellationToken);

    public Task<OnboardingCommandResult> CompleteT7Async(
        OnboardingActor actor,
        string tenantCode,
        string? note,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            7,
            (tenant, onboarding, now) =>
            {
                onboarding.SandboxTestNote = Normalize(note) ?? "تأیید دستی sandbox";
                onboarding.T7CompletedAt ??= now;
                return Task.FromResult(OnboardingCommandResult.Ok());
            },
            "tenant.onboarding.t7_completed",
            "آزمون sandbox tenant تأیید شد.",
            cancellationToken);

    public Task<OnboardingCommandResult> CompleteT8Async(
        OnboardingActor actor,
        string tenantCode,
        CancellationToken cancellationToken = default) =>
        CompleteAsync(
            actor,
            tenantCode,
            8,
            async (tenant, onboarding, now) =>
            {
                if (onboarding.T7CompletedAt is null || onboarding.CompletedStepCount < 7)
                {
                    return OnboardingCommandResult.Fail(
                        "ONBOARDING_INCOMPLETE",
                        "همه گام‌های قبل از فعال‌سازی باید تکمیل شوند.");
                }

                onboarding.T8CompletedAt ??= now;
                tenant.Status = TenantStatus.Active;
                await tenants.UpdateAsync(tenant, cancellationToken).ConfigureAwait(false);
                return OnboardingCommandResult.Ok();
            },
            "tenant.onboarding.t8_completed",
            "tenant فعال شد.",
            cancellationToken);

    private async Task<OnboardingCommandResult> CompleteAsync(
        OnboardingActor actor,
        string tenantCode,
        int step,
        Func<Tenant, TenantOnboarding, DateTimeOffset, Task<OnboardingCommandResult>> action,
        string auditAction,
        string auditSummary,
        CancellationToken cancellationToken)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        var tenant = await tenants.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (tenant is null)
        {
            return OnboardingCommandResult.Fail("TENANT_NOT_FOUND", "کارگزاری پیدا نشد.");
        }

        var onboarding = await GetOrCreateAsync(code, tenant, cancellationToken).ConfigureAwait(false);
        if (onboarding.IsStepCompleted(step))
        {
            return OnboardingCommandResult.Ok();
        }

        if (!onboarding.CanComplete(step))
        {
            return OnboardingCommandResult.Fail(
                "ONBOARDING_STEP_LOCKED",
                "ابتدا مرحله قبل را تکمیل کنید.");
        }

        var result = await action(tenant, onboarding, timeProvider.GetUtcNow()).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            return result;
        }

        await store.UpsertAsync(onboarding, cancellationToken).ConfigureAwait(false);
        await audit.RecordAsync(
            new AuditEntry(
                auditAction,
                auditSummary,
                TenantCode: tenant.Code,
                ActorId: actor.UserId,
                ActorEmail: actor.Email,
                EntityType: "tenant",
                EntityId: tenant.Code),
            cancellationToken).ConfigureAwait(false);
        return OnboardingCommandResult.Ok();
    }

    private async Task<TenantOnboarding> GetOrCreateAsync(
        string code,
        Tenant tenant,
        CancellationToken cancellationToken)
    {
        var existing = await store.FindAsync(code, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return existing;
        }

        // tenant seed/: tenant onboarding wizard.
        var now = timeProvider.GetUtcNow();
        var completed = tenant.Status == TenantStatus.Active ? now : (DateTimeOffset?)null;
        var onboarding = new TenantOnboarding
        {
            TenantCode = code,
            T1CompletedAt = now,
            T2CompletedAt = completed,
            T3CompletedAt = completed,
            T4CompletedAt = completed,
            T5CompletedAt = completed,
            T6CompletedAt = completed,
            T7CompletedAt = completed,
            T8CompletedAt = completed,
        };
        await store.UpsertAsync(onboarding, cancellationToken).ConfigureAwait(false);
        return onboarding;
    }

    private static OnboardingStepInfo[] BuildSteps(TenantOnboarding onboarding) =>
        StepDefs.Select(step => new OnboardingStepInfo(
                step.Step,
                step.Code,
                step.Title,
                step.Owner,
                step.Output,
                step.Condition,
                onboarding.IsStepCompleted(step.Step),
                onboarding.CanComplete(step.Step),
                step.Step switch
                {
                    1 => onboarding.T1CompletedAt,
                    2 => onboarding.T2CompletedAt,
                    3 => onboarding.T3CompletedAt,
                    4 => onboarding.T4CompletedAt,
                    5 => onboarding.T5CompletedAt,
                    6 => onboarding.T6CompletedAt,
                    7 => onboarding.T7CompletedAt,
                    8 => onboarding.T8CompletedAt,
                    _ => null,
                }))
            .ToArray();

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
