namespace InsuHub.Application.Policies;

public sealed record InsurerPolicyStatusResult(
    string PolicyNumber,
    string Status,
    DateTimeOffset? LastCheckedAt);

public interface IInsurerPolicyStatusSync
{
    Task<InsurerPolicyStatusResult?> QueryAsync(
        string insurerCode,
        string policyNumber,
        CancellationToken cancellationToken = default);
}
