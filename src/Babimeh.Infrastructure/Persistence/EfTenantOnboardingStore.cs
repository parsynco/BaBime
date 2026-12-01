using Babimeh.Application.Tenancy;
using Babimeh.Domain.Tenancy;
using Babimeh.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Persistence;

/// <summary>
/// onboarding tenant (FR-ADM-001) tenant
///.
/// </summary>
public sealed class TenantOnboardingRecord
{
    public required string TenantCode { get; set; }

    public string? LegalName { get; set; }

    public string? NationalId { get; set; }

    public DateTimeOffset? T1CompletedAt { get; set; }

    public DateTimeOffset? T2CompletedAt { get; set; }

    public DateTimeOffset? T3CompletedAt { get; set; }

    public string? SelectedCompanyCodes { get; set; }

    public string? SelectedRuleSetCode { get; set; }

    public DateTimeOffset? T4CompletedAt { get; set; }

    public string? PlanCode { get; set; }

    public string? BillingPeriod { get; set; }

    public DateTimeOffset? T5CompletedAt { get; set; }

    public string? InvitedAdminEmail { get; set; }

    public DateTimeOffset? T6CompletedAt { get; set; }

    public DateTimeOffset? T7CompletedAt { get; set; }

    public string? SandboxTestNote { get; set; }

    public DateTimeOffset? T8CompletedAt { get; set; }

    public static TenantOnboardingRecord FromDomain(TenantOnboarding onboarding)
    {
        ArgumentNullException.ThrowIfNull(onboarding);
        return new TenantOnboardingRecord
        {
            TenantCode = onboarding.TenantCode,
            LegalName = onboarding.LegalName,
            NationalId = onboarding.NationalId,
            T1CompletedAt = onboarding.T1CompletedAt,
            T2CompletedAt = onboarding.T2CompletedAt,
            T3CompletedAt = onboarding.T3CompletedAt,
            SelectedCompanyCodes = onboarding.SelectedCompanyCodes,
            SelectedRuleSetCode = onboarding.SelectedRuleSetCode,
            T4CompletedAt = onboarding.T4CompletedAt,
            PlanCode = onboarding.PlanCode,
            BillingPeriod = onboarding.BillingPeriod,
            T5CompletedAt = onboarding.T5CompletedAt,
            InvitedAdminEmail = onboarding.InvitedAdminEmail,
            T6CompletedAt = onboarding.T6CompletedAt,
            T7CompletedAt = onboarding.T7CompletedAt,
            SandboxTestNote = onboarding.SandboxTestNote,
            T8CompletedAt = onboarding.T8CompletedAt,
        };
    }

    public TenantOnboarding ToDomain() => new()
    {
        TenantCode = TenantCode,
        LegalName = LegalName,
        NationalId = NationalId,
        T1CompletedAt = T1CompletedAt,
        T2CompletedAt = T2CompletedAt,
        T3CompletedAt = T3CompletedAt,
        SelectedCompanyCodes = SelectedCompanyCodes,
        SelectedRuleSetCode = SelectedRuleSetCode,
        T4CompletedAt = T4CompletedAt,
        PlanCode = PlanCode,
        BillingPeriod = BillingPeriod,
        T5CompletedAt = T5CompletedAt,
        InvitedAdminEmail = InvitedAdminEmail,
        T6CompletedAt = T6CompletedAt,
        T7CompletedAt = T7CompletedAt,
        SandboxTestNote = SandboxTestNote,
        T8CompletedAt = T8CompletedAt,
    };
}

public sealed class EfTenantOnboardingStore(IDbContextFactory<BabimehDbContext> contextFactory)
    : ITenantOnboardingStore
{
    public async Task<TenantOnboarding?> FindAsync(
        string tenantCode,
        CancellationToken cancellationToken = default)
    {
        var code = Tenant.NormalizeCode(tenantCode);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var record = await context.TenantOnboardings
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantCode == code, cancellationToken)
            .ConfigureAwait(false);

        return record?.ToDomain();
    }

    public async Task<IReadOnlyDictionary<string, TenantOnboarding>> ListByTenantCodesAsync(
        IReadOnlyList<string> tenantCodes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenantCodes);
        var codes = tenantCodes
            .Select(Tenant.NormalizeCode)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var records = await context.TenantOnboardings
            .AsNoTracking()
            .Where(row => codes.Contains(row.TenantCode))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return records.ToDictionary(
            record => record.TenantCode,
            record => record.ToDomain(),
            StringComparer.Ordinal);
    }

    public async Task UpsertAsync(
        TenantOnboarding onboarding,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(onboarding);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.TenantOnboardings
            .SingleOrDefaultAsync(row => row.TenantCode == onboarding.TenantCode, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            context.TenantOnboardings.Add(TenantOnboardingRecord.FromDomain(onboarding));
        }
        else
        {
            context.Entry(existing).CurrentValues.SetValues(
                TenantOnboardingRecord.FromDomain(onboarding));
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
