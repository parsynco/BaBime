using System.Collections.Concurrent;
using InsuHub.Application.Identity;
using InsuHub.Application.Policies;
using InsuHub.Domain.Policies;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Policies;

public sealed class InMemoryPolicyStore : IPolicyStore
{
    private readonly ConcurrentDictionary<(string TenantCode, Guid Id), Policy> _policies = new();
    private readonly ConcurrentDictionary<(string TenantCode, string Company, string Number), Guid> _numbers = new();

    public Task AddAsync(Policy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);

        // Policy number is unique per company (FR-POL-005).
        if (!_numbers.TryAdd((policy.TenantCode, policy.CompanyCode, policy.PolicyNumber), policy.Id))
        {
            throw new InvalidOperationException("Duplicate policy number for this insurer.");
        }

        _policies[(policy.TenantCode, policy.Id)] = policy;
        return Task.CompletedTask;
    }

    public Task SaveAsync(Policy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        _policies[(policy.TenantCode, policy.Id)] = policy;
        return Task.CompletedTask;
    }

    public Task<Policy?> FindAsync(string tenantCode, Guid policyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_policies.GetValueOrDefault((tenantCode, policyId)));

    public Task<Policy?> FindByOrderAsync(string tenantCode, string orderId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_policies.Values.FirstOrDefault(p => p.TenantCode == tenantCode && p.OrderId == orderId));

    public Task<IReadOnlyList<Policy>> ListForCustomerAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Policy>>(
            _policies.Values
                .Where(p => p.TenantCode == tenantCode && p.CustomerId == customerId)
                .OrderByDescending(p => p.IssuedAt)
                .ToList());

    public Task<IReadOnlyList<Policy>> ListForTenantAsync(
        string tenantCode,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Policy>>(
            _policies.Values
                .Where(p => p.TenantCode == tenantCode)
                .Where(p => fromDate is null || DateOnly.FromDateTime(p.IssuedAt.UtcDateTime) >= fromDate)
                .Where(p => toDate is null || DateOnly.FromDateTime(p.IssuedAt.UtcDateTime) <= toDate)
                .OrderByDescending(p => p.IssuedAt)
                .ToList());

    public Task<Policy?> FindByNumberAsync(
        string tenantCode,
        string companyCode,
        string policyNumber,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_policies.Values.FirstOrDefault(p =>
            p.TenantCode == tenantCode &&
            string.Equals(p.CompanyCode, companyCode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.PolicyNumber, policyNumber, StringComparison.OrdinalIgnoreCase)));
}

/// <summary> Object Storage (FR-POL-003).</summary>
public sealed class InMemoryPolicyDocumentStore : IPolicyDocumentStore
{
    private readonly ConcurrentDictionary<Guid, PolicyDocument> _documents = new();

    public Task SaveAsync(Guid policyId, PolicyDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        _documents[policyId] = document;
        return Task.CompletedTask;
    }

    public Task<PolicyDocument?> GetAsync(Guid policyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_documents.GetValueOrDefault(policyId));
}

/// <summary> provider (FR-POL-004).</summary>
public sealed partial class LoggingPolicyNotificationSender(
    ISmsSender smsSender,
    ILogger<LoggingPolicyNotificationSender> logger)
    : IPolicyNotificationSender
{
    public async Task SendPolicyIssuedAsync(
        string phoneNumber,
        string policyNumber,
        string documentUrl,
        CancellationToken cancellationToken = default)
    {
        LogPolicySms(logger, phoneNumber, policyNumber, documentUrl);
        await smsSender.SendAsync(
            phoneNumber,
            $"بیمه‌نامه {policyNumber} صادر شد. مشاهده سند: {documentUrl}",
            cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 5020, Level = LogLevel.Information,
        Message = "Policy SMS to {PhoneNumber}: policy {PolicyNumber} is ready at {DocumentUrl}")]
    private static partial void LogPolicySms(ILogger logger, string phoneNumber, string policyNumber, string documentUrl);
}
