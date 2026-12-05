namespace InsuHub.Application.Identity;

public interface IStaffPasswordHasher
{
    string Hash(string password);

    bool Verify(string passwordHash, string password);

    /// <summary>
    /// Returns true when the stored hash uses a legacy/weak algorithm and should be
    /// re-hashed to the current algorithm on the next successful login (NFR-SEC-002).
    /// </summary>
    bool NeedsRehash(string? passwordHash) =>
        string.IsNullOrEmpty(passwordHash) || !passwordHash!.StartsWith("v2", StringComparison.Ordinal);
}
