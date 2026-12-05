using InsuHub.Application.Policies;

namespace InsuHub.Infrastructure.Policies;

public sealed class StubInsurerPolicyStatusSync(TimeProvider timeProvider) : IInsurerPolicyStatusSync
{
    public Task<InsurerPolicyStatusResult?> QueryAsync(
        string insurerCode,
        string policyNumber,
        CancellationToken cancellationToken = default)
    {
        // No real insurer status API wired; return a stub result indicating unknown.
        return Task.FromResult<InsurerPolicyStatusResult?>(
            new InsurerPolicyStatusResult(
                policyNumber,
                "unknown",
                timeProvider.GetUtcNow()));
    }
}
