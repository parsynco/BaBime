using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Pricing;

public sealed class EfInsuranceCompanyStore(IDbContextFactory<InsuHubDbContext> contextFactory)
    : IInsuranceCompanyStore
{
    public async Task<IReadOnlyList<InsuranceCompany>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.InsuranceCompanies
            .AsNoTracking()
            .Where(company => !company.IsDeleted)
            .OrderBy(company => company.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<InsuranceCompany?> FindAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceCompany.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.InsuranceCompanies
            .AsNoTracking()
            .SingleOrDefaultAsync(company => company.Code == normalized && !company.IsDeleted, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(InsuranceCompany company, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(company);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.InsuranceCompanies.Add(company);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(
        InsuranceCompany company,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(company);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.InsuranceCompanies
            .SingleOrDefaultAsync(current => current.Code == company.Code, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

                context.Entry(existing).CurrentValues.SetValues(company);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceCompany.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.InsuranceCompanies
            .SingleOrDefaultAsync(current => current.Code == normalized && !current.IsDeleted, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

        existing.MarkDeleted();
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}

public sealed class EfTariffStore(IDbContextFactory<InsuHubDbContext> contextFactory) : ITariffStore
{
    public async Task<IReadOnlyList<Tariff>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.Tariffs
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<Tariff?> FindActiveAsync(
        string companyCode,
        string productCode,
        int year,
        DateOnly asOf,
        CancellationToken cancellationToken = default)
    {
        var company = InsuranceCompany.NormalizeCode(companyCode);
        var product = NormalizeProduct(productCode);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.Tariffs
            .AsNoTracking()
            .Where(tariff =>
                tariff.CompanyCode == company
                && tariff.ProductCode == product
                && tariff.Year == year
                && tariff.IsActive
                && tariff.EffectiveFrom <= asOf)
            .OrderByDescending(tariff => tariff.Version)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> NextVersionAsync(
        string companyCode,
        string productCode,
        int year,
        CancellationToken cancellationToken = default)
    {
        var company = InsuranceCompany.NormalizeCode(companyCode);
        var product = NormalizeProduct(productCode);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var max = await context.Tariffs
            .Where(tariff => tariff.CompanyCode == company && tariff.ProductCode == product && tariff.Year == year)
            .MaxAsync(tariff => (int?)tariff.Version, cancellationToken)
            .ConfigureAwait(false);

        return (max ?? 0) + 1;
    }

    public async Task AddActiveAsync(Tariff tariff, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tariff);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        await using var transaction = await context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        await context.Tariffs
            .Where(existing =>
                existing.CompanyCode == tariff.CompanyCode
                && existing.ProductCode == tariff.ProductCode
                && existing.Year == tariff.Year
                && existing.IsActive)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(existing => existing.IsActive, false),
                cancellationToken)
            .ConfigureAwait(false);

        context.Tariffs.Add(tariff);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> SetActiveAsync(
        Guid id,
        bool active,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var tariff = await context.Tariffs
            .SingleOrDefaultAsync(existing => existing.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (tariff is null)
        {
            return false;
        }

        if (active)
        {
            var siblings = await context.Tariffs
                .Where(existing =>
                    existing.CompanyCode == tariff.CompanyCode
                    && existing.ProductCode == tariff.ProductCode
                    && existing.Year == tariff.Year
                    && existing.IsActive)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var sibling in siblings)
            {
                sibling.SetActive(false);
            }
        }

        tariff.SetActive(active);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static string NormalizeProduct(string? productCode)
    {
        var product = (productCode ?? string.Empty).Trim().ToLowerInvariant();
        if (product.Length is < 2 or > 40)
        {
            throw new ArgumentException("Product code is invalid.", nameof(productCode));
        }

        return product;
    }
}

public sealed class EfRuleSetStore(IDbContextFactory<InsuHubDbContext> contextFactory) : IRuleSetStore
{
    public async Task<IReadOnlyList<RuleSetVersion>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var versions = await context.RuleSetVersions
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return versions
            .OrderBy(version => version.Code, StringComparer.Ordinal)
            .ThenByDescending(version => version.Version)
            .ToArray();
    }

    public async Task<RuleSetVersion?> FindAsync(
        string code,
        int version,
        CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.RuleSetVersions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Code == normalized && candidate.Version == version,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<RuleSetVersion?> FindActiveAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.RuleSetVersions
            .AsNoTracking()
            .Where(candidate => candidate.Code == normalized && candidate.IsActive)
            .OrderByDescending(candidate => candidate.Version)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> NextVersionAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var max = await context.RuleSetVersions
            .Where(candidate => candidate.Code == normalized)
            .MaxAsync(candidate => (int?)candidate.Version, cancellationToken)
            .ConfigureAwait(false);

        return (max ?? 0) + 1;
    }

    public async Task AddActiveAsync(RuleSetVersion version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);

        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        await using var transaction = await context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        await context.RuleSetVersions
            .Where(existing => existing.Code == version.Code && existing.IsActive)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(existing => existing.IsActive, false),
                cancellationToken)
            .ConfigureAwait(false);

        context.RuleSetVersions.Add(version);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> SetActiveAsync(
        string code,
        int version,
        bool active,
        CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var target = await context.RuleSetVersions
            .SingleOrDefaultAsync(
                candidate => candidate.Code == normalized && candidate.Version == version,
                cancellationToken)
            .ConfigureAwait(false);

        if (target is null)
        {
            return false;
        }

        if (active)
        {
            var siblings = await context.RuleSetVersions
                .Where(candidate => candidate.Code == normalized && candidate.IsActive)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var sibling in siblings)
            {
                sibling.SetActive(false);
            }
        }

        target.SetActive(active);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<int> ActiveCountAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.RuleSetVersions
            .CountAsync(candidate => candidate.Code == normalized && candidate.IsActive, cancellationToken)
            .ConfigureAwait(false);
    }
}

public sealed class EfInsuranceTypeStore(IDbContextFactory<InsuHubDbContext> contextFactory) : IInsuranceTypeStore
{
    public async Task<IReadOnlyList<InsuranceType>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.InsuranceTypes
            .AsNoTracking()
            .OrderBy(type => type.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<InsuranceType?> FindAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceType.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        return await context.InsuranceTypes
            .AsNoTracking()
            .SingleOrDefaultAsync(type => type.Code == normalized, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(InsuranceType insuranceType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insuranceType);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        context.InsuranceTypes.Add(insuranceType);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(InsuranceType insuranceType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insuranceType);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.InsuranceTypes
            .SingleOrDefaultAsync(current => current.Code == insuranceType.Code, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

        context.Entry(existing).CurrentValues.SetValues(insuranceType);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceType.NormalizeCode(code);
        await using var context = await contextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        var existing = await context.InsuranceTypes
            .SingleOrDefaultAsync(current => current.Code == normalized, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

        context.InsuranceTypes.Remove(existing);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
