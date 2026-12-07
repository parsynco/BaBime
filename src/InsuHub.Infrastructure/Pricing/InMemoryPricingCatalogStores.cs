using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;

namespace InsuHub.Infrastructure.Pricing;

/// <summary> / connection string.</summary>
public sealed class InMemoryInsuranceCompanyStore : IInsuranceCompanyStore
{
    private readonly object _gate = new();
    private readonly List<InsuranceCompany> _companies;

    public InMemoryInsuranceCompanyStore(TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        _companies = MockInsurerQuoteSource.CreateDefaults()
            .Select(source => InsuranceCompany.Create(
                source.CompanyCode,
                source.CompanyName,
                "third_party,body",
                isActive: true,
                createdAt: now))
            .ToList();
    }

    public Task<IReadOnlyList<InsuranceCompany>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<InsuranceCompany>>(
                _companies.Where(company => !company.IsDeleted).OrderBy(company => company.Name, StringComparer.Ordinal).ToArray());
        }
    }

    public Task<InsuranceCompany?> FindAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceCompany.NormalizeCode(code);
        lock (_gate)
        {
            return Task.FromResult(_companies.FirstOrDefault(company =>
                string.Equals(company.Code, normalized, StringComparison.Ordinal) && !company.IsDeleted));
        }
    }

    public Task AddAsync(InsuranceCompany company, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(company);
        lock (_gate)
        {
            if (_companies.Any(existing => existing.Code == company.Code))
            {
                throw new InvalidOperationException($"Company '{company.Code}' already exists.");
            }

            _companies.Add(company);
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(InsuranceCompany company, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(company);
        lock (_gate)
        {
            var index = _companies.FindIndex(existing => existing.Code == company.Code);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            _companies[index] = company;
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceCompany.NormalizeCode(code);
        lock (_gate)
        {
            var index = _companies.FindIndex(existing => existing.Code == normalized && !existing.IsDeleted);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            _companies[index].MarkDeleted();
            return Task.FromResult(true);
        }
    }
}

/// <summary> adapter.</summary>
public sealed class InMemoryTariffStore : ITariffStore
{
    private readonly object _gate = new();
    private readonly List<Tariff> _tariffs = [];

    public Task<IReadOnlyList<Tariff>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<Tariff>>(_tariffs.ToArray());
        }
    }

    public Task<Tariff?> FindActiveAsync(
        string companyCode,
        string productCode,
        int year,
        DateOnly asOf,
        CancellationToken cancellationToken = default)
    {
        var company = InsuranceCompany.NormalizeCode(companyCode);
        var product = NormalizeProduct(productCode);

        lock (_gate)
        {
            var match = _tariffs
                .Where(tariff =>
                    tariff.CompanyCode == company
                    && tariff.ProductCode == product
                    && tariff.Year == year
                    && tariff.IsActive
                    && tariff.EffectiveFrom <= asOf)
                .OrderByDescending(tariff => tariff.Version)
                .FirstOrDefault();

            return Task.FromResult(match);
        }
    }

    public Task<int> NextVersionAsync(
        string companyCode,
        string productCode,
        int year,
        CancellationToken cancellationToken = default)
    {
        var company = InsuranceCompany.NormalizeCode(companyCode);
        var product = NormalizeProduct(productCode);

        lock (_gate)
        {
            var max = _tariffs
                .Where(tariff => tariff.CompanyCode == company && tariff.ProductCode == product && tariff.Year == year)
                .Select(tariff => tariff.Version)
                .DefaultIfEmpty(0)
                .Max();

            return Task.FromResult(max + 1);
        }
    }

    public Task AddActiveAsync(Tariff tariff, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tariff);
        lock (_gate)
        {
            foreach (var existing in _tariffs.Where(candidate =>
                         candidate.CompanyCode == tariff.CompanyCode
                         && candidate.ProductCode == tariff.ProductCode
                         && candidate.Year == tariff.Year))
            {
                existing.SetActive(false);
            }

            _tariffs.Add(tariff);
        }

        return Task.CompletedTask;
    }

    public Task<bool> SetActiveAsync(Guid id, bool active, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var tariff = _tariffs.FirstOrDefault(candidate => candidate.Id == id);
            if (tariff is null)
            {
                return Task.FromResult(false);
            }

            if (active)
            {
                foreach (var sibling in _tariffs.Where(candidate =>
                             candidate.CompanyCode == tariff.CompanyCode
                             && candidate.ProductCode == tariff.ProductCode
                             && candidate.Year == tariff.Year))
                {
                    sibling.SetActive(false);
                }
            }

            tariff.SetActive(active);
            return Task.FromResult(true);
        }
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

/// <summary> RuleSet baseline.</summary>
public sealed class InMemoryRuleSetStore : IRuleSetStore
{
    private readonly object _gate = new();
    private readonly List<RuleSetVersion> _versions;

    public InMemoryRuleSetStore(TimeProvider timeProvider)
    {
        _versions =
        [
            RuleSetVersion.Create(
                PricingRuleSet.Baseline.Code,
                PricingRuleSet.Baseline.Version,
                PricingRuleSet.Baseline.RoundingUnit,
                PricingRuleSet.Baseline.MaxDiscountPercent,
                PricingRuleSet.Baseline.DefaultLeviesAmount,
                isActive: true,
                createdAt: timeProvider.GetUtcNow()),
        ];
    }

    public Task<IReadOnlyList<RuleSetVersion>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<RuleSetVersion>>(
                _versions
                    .OrderBy(version => version.Code, StringComparer.Ordinal)
                    .ThenByDescending(version => version.Version)
                    .ToArray());
        }
    }

    public Task<RuleSetVersion?> FindAsync(
        string code,
        int version,
        CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        lock (_gate)
        {
            return Task.FromResult(_versions.FirstOrDefault(candidate =>
                candidate.Code == normalized && candidate.Version == version));
        }
    }

    public Task<RuleSetVersion?> FindActiveAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        lock (_gate)
        {
            return Task.FromResult(_versions
                .Where(candidate => candidate.Code == normalized && candidate.IsActive)
                .OrderByDescending(candidate => candidate.Version)
                .FirstOrDefault());
        }
    }

    public Task<int> NextVersionAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        lock (_gate)
        {
            var max = _versions
                .Where(candidate => candidate.Code == normalized)
                .Select(candidate => candidate.Version)
                .DefaultIfEmpty(0)
                .Max();

            return Task.FromResult(max + 1);
        }
    }

    public Task AddActiveAsync(RuleSetVersion version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        lock (_gate)
        {
            foreach (var existing in _versions.Where(candidate => candidate.Code == version.Code))
            {
                existing.SetActive(false);
            }

            _versions.Add(version);
        }

        return Task.CompletedTask;
    }

    public Task<bool> SetActiveAsync(
        string code,
        int version,
        bool active,
        CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        lock (_gate)
        {
            var target = _versions.FirstOrDefault(candidate =>
                candidate.Code == normalized && candidate.Version == version);
            if (target is null)
            {
                return Task.FromResult(false);
            }

            if (active)
            {
                foreach (var sibling in _versions.Where(candidate => candidate.Code == normalized))
                {
                    sibling.SetActive(false);
                }
            }

            target.SetActive(active);
            return Task.FromResult(true);
        }
    }

    public Task<int> ActiveCountAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = RuleSetVersion.NormalizeCode(code);
        lock (_gate)
        {
            return Task.FromResult(_versions.Count(candidate =>
                candidate.Code == normalized && candidate.IsActive));
        }
    }
}

/// <summary>Global insurance type catalog store (in-memory).</summary>
public sealed class InMemoryInsuranceTypeStore : IInsuranceTypeStore
{
    private readonly object _gate = new();
    private readonly List<InsuranceType> _types;

    public InMemoryInsuranceTypeStore(TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        _types =
        [
            InsuranceType.Create("third_party", "شخص ثالث", isActive: true, createdAt: now),
            InsuranceType.Create("body", "بدنه", isActive: true, createdAt: now),
        ];
    }

    public Task<IReadOnlyList<InsuranceType>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<InsuranceType>>(
                _types.OrderBy(type => type.Name, StringComparer.Ordinal).ToArray());
        }
    }

    public Task<InsuranceType?> FindAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceType.NormalizeCode(code);
        lock (_gate)
        {
            return Task.FromResult(_types.FirstOrDefault(type =>
                string.Equals(type.Code, normalized, StringComparison.Ordinal)));
        }
    }

    public Task AddAsync(InsuranceType insuranceType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insuranceType);
        lock (_gate)
        {
            if (_types.Any(existing => existing.Code == insuranceType.Code))
            {
                throw new InvalidOperationException($"Insurance type '{insuranceType.Code}' already exists.");
            }

            _types.Add(insuranceType);
        }

        return Task.CompletedTask;
    }

    public Task<bool> UpdateAsync(InsuranceType insuranceType, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insuranceType);
        lock (_gate)
        {
            var index = _types.FindIndex(existing => existing.Code == insuranceType.Code);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            _types[index] = insuranceType;
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = InsuranceType.NormalizeCode(code);
        lock (_gate)
        {
            var index = _types.FindIndex(existing => existing.Code == normalized);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            _types.RemoveAt(index);
            return Task.FromResult(true);
        }
    }
}
