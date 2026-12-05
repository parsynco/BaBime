using System.Security.Claims;
using InsuHub.Application.Billing;
using InsuHub.Application.Pricing;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// wizard tenant (FR-ADM-001 T1..T8).
/// T8 tenant.
/// </summary>
[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class OnboardingModel(
    ITenantOnboardingService onboarding,
    IInsuranceCompanyStore companies,
    IRuleSetStore ruleSets,
    IPlanService plans) : PageModel
{
    public TenantOnboardingView View { get; private set; } = null!;

    public IReadOnlyList<InsuranceCompany> ActiveCompanies { get; private set; } = [];

    public IReadOnlyList<RuleSetVersion> RuleSets { get; private set; } = [];

    public IReadOnlyList<SubscriptionPlan> ActivePlans { get; private set; } = [];

    public TenantSubscription? Subscription { get; private set; }

    public OnboardingStepInfo? CurrentStep => View.Steps.FirstOrDefault(step => !step.IsCompleted);

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(string code, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(code, cancellationToken).ConfigureAwait(false);
        return loaded ?? NotFound();
    }

    public async Task<IActionResult> OnPostAsync(
        string code,
        int step,
        string? legalName,
        string? nationalId,
        bool brandingConfirmed,
        string[]? companyCodes,
        string? ruleSetCode,
        string? planCode,
        string? billingPeriod,
        string? invitedAdminEmail,
        string? sandboxNote,
        CancellationToken cancellationToken)
    {
        var actor = new OnboardingActor(
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
            User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "admin");

        var view = await onboarding.GetAsync(code, cancellationToken).ConfigureAwait(false);
        if (view is null)
        {
            return NotFound();
        }

        var result = step switch
        {
            1 => await onboarding.CompleteT1Async(actor, code, legalName, nationalId, cancellationToken).ConfigureAwait(false),
            2 => brandingConfirmed
                ? await onboarding.CompleteT2Async(actor, code, cancellationToken).ConfigureAwait(false)
                : OnboardingCommandResult.Fail("ONBOARDING_BRANDING_CONFIRM", "تنظیم برندینگ را تأیید کنید."),
            3 => await onboarding.CompleteT3Async(actor, code, companyCodes ?? [], ruleSetCode, cancellationToken).ConfigureAwait(false),
            4 => await onboarding.CompleteT4Async(actor, code, planCode ?? string.Empty, billingPeriod ?? string.Empty, cancellationToken).ConfigureAwait(false),
            5 => await onboarding.CompleteT5Async(actor, code, invitedAdminEmail ?? string.Empty, cancellationToken).ConfigureAwait(false),
            6 => await onboarding.CompleteT6Async(actor, code, cancellationToken).ConfigureAwait(false),
            7 => await onboarding.CompleteT7Async(actor, code, sandboxNote, cancellationToken).ConfigureAwait(false),
            8 => await onboarding.CompleteT8Async(actor, code, cancellationToken).ConfigureAwait(false),
            _ => OnboardingCommandResult.Fail("ONBOARDING_STEP_INVALID", "گام انتخاب‌شده معتبر نیست."),
        };

        if (result.Succeeded)
        {
            StatusMessage = step == 8
                ? "کارگزاری فعال شد؛ onboarding کامل است."
                : $"گام T{step} تکمیل شد.";
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "تکمیل گام ممکن نشد.";
        }

        return RedirectToPage(new { code = view.Tenant.Code });
    }

    private async Task<IActionResult?> LoadAsync(string code, CancellationToken cancellationToken)
    {
        var view = await onboarding.GetAsync(code, cancellationToken).ConfigureAwait(false);
        if (view is null)
        {
            return null;
        }

        View = view;
        ViewData["Title"] = $"Onboarding {view.Tenant.Branding.DisplayName} | مدیریت InsuHub";
        ViewData["Heading"] = "Onboarding کارگزاری";
        ActiveCompanies = (await companies.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(company => company.IsActive)
            .ToArray();
        RuleSets = await ruleSets.ListAsync(cancellationToken).ConfigureAwait(false);
        ActivePlans = (await plans.ListPlansAsync(cancellationToken).ConfigureAwait(false))
            .Where(plan => plan.IsActive)
            .ToArray();
        Subscription = await plans
            .GetSubscriptionAsync(view.Tenant.Code, cancellationToken)
            .ConfigureAwait(false);

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }
}
