namespace InsuHub.Domain.Identity;

/// <summary>
/// (Platform admin Tenant admin)..
/// TenantCode. /
/// () (FR-TNT-002).
/// </summary>
public sealed class StaffUser
{
    private StaffUser()
    {
    }

    private StaffUser(
        Guid id,
        string? tenantCode,
        string email,
        string displayName,
        string passwordHash,
        string role,
        StaffUserStatus status,
        DateTimeOffset createdAt)
    {
        Id = id;
        TenantCode = tenantCode;
        Email = email;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        Role = role;
        Status = status;
        CreatedAt = createdAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    public string? TenantCode { get; init; }

    public string Email { get; init; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public string Role { get; private set; } = string.Empty;

    public StaffUserStatus Status { get; private set; } = StaffUserStatus.Active;

    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>National code for Issuer Panel users (doc 27).</summary>
    public string? NationalCode { get; private set; }

    /// <summary>FR-AUTH-006: Base32 TOTP secret; empty means MFA is disabled.</summary>
    public string TotpSecret { get; private set; } = string.Empty;

    public DateTimeOffset? TotpEnabledAt { get; private set; }

    /// <summary>Newline-separated SHA-256 hashes of unused recovery codes.</summary>
    public string TotpRecoveryCodeHashes { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public bool IsTotpEnabled => !string.IsNullOrWhiteSpace(TotpSecret);

    public bool IsActive => Status == StaffUserStatus.Active;

    /// <summary>
    /// </summary>
    public static StaffUser Create(
        string email,
        string displayName,
        string passwordHash,
        string role,
        string? tenantCode = null,
        StaffUserStatus status = StaffUserStatus.Active,
        Guid? id = null,
        DateTimeOffset? createdAt = null,
        string? nationalCode = null)
    {
        if (!StaffRoles.IsValid(role) || role is StaffRoles.Customer or StaffRoles.ServiceAccount)
        {
            throw new ArgumentException($"Role '{role}' is not assignable to a staff user.", nameof(role));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        var normalizedEmail = NormalizeEmail(email);
        if (normalizedEmail.Length is 0 or > 254 || !normalizedEmail.Contains('@', StringComparison.Ordinal))
        {
            throw new ArgumentException("Staff email is invalid.", nameof(email));
        }

        return new StaffUser(
            id ?? Guid.NewGuid(),
            string.IsNullOrWhiteSpace(tenantCode) ? null : tenantCode.Trim().ToLowerInvariant(),
            normalizedEmail,
            NormalizeDisplayName(displayName, normalizedEmail),
            passwordHash,
            role,
            status,
            createdAt ?? DateTimeOffset.UtcNow)
        {
            NationalCode = NormalizeNationalCode(nationalCode),
        };
    }

    public void Rename(string displayName) =>
        DisplayName = NormalizeDisplayName(displayName, Email);

    /// <summary> tenant.</summary>
    public void ChangeRole(string role)
    {
        if (!StaffRoles.IsValid(role) || role is StaffRoles.Customer or StaffRoles.ServiceAccount)
        {
            throw new ArgumentException($"Role '{role}' is not assignable to a staff user.", nameof(role));
        }

        Role = role;
    }

    /// <summary> (FR-TNT-002).</summary>
    public void Suspend()
    {
        if (Status == StaffUserStatus.Suspended)
        {
            return;
        }

        Status = StaffUserStatus.Suspended;
    }

    /// <summary> Invited user.</summary>
    public void Activate()
    {
        if (Status != StaffUserStatus.Suspended)
        {
            throw new InvalidOperationException($"Staff user cannot be activated from state {Status}.");
        }

        Status = StaffUserStatus.Active;
    }

    /// <summary> single-use: (FR-RBAC-006).</summary>
    public void AcceptInvitation(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        if (Status != StaffUserStatus.Invited)
        {
            throw new InvalidOperationException($"Staff user cannot accept an invitation from state {Status}.");
        }

        PasswordHash = passwordHash;
        Status = StaffUserStatus.Active;
    }

    /// <summary>Sets a new password after a verified reset link (FR-AUTH-004).</summary>
    public void ResetPassword(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        PasswordHash = passwordHash;
    }

    /// <summary>FR-AUTH-006: enables TOTP after the first valid code was verified.</summary>
    public void EnableTotp(string secret, IReadOnlyList<string> recoveryCodeHashes, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        ArgumentNullException.ThrowIfNull(recoveryCodeHashes);
        if (recoveryCodeHashes.Count == 0)
        {
            throw new ArgumentException("At least one recovery code is required.", nameof(recoveryCodeHashes));
        }

        TotpSecret = secret.Trim();
        TotpRecoveryCodeHashes = string.Join('\n', recoveryCodeHashes);
        TotpEnabledAt = now;
    }

    public void DisableTotp()
    {
        TotpSecret = string.Empty;
        TotpRecoveryCodeHashes = string.Empty;
        TotpEnabledAt = null;
    }

    /// <summary>Consumes a matching recovery code so it cannot be replayed.</summary>
    public bool ConsumeRecoveryCode(string codeHash)
    {
        if (string.IsNullOrWhiteSpace(codeHash) || string.IsNullOrWhiteSpace(TotpRecoveryCodeHashes))
        {
            return false;
        }

        var hashes = TotpRecoveryCodeHashes.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        var index = hashes.FindIndex(hash => string.Equals(hash, codeHash, StringComparison.Ordinal));
        if (index < 0)
        {
            return false;
        }

        hashes.RemoveAt(index);
        TotpRecoveryCodeHashes = string.Join('\n', hashes);
        return true;
    }

    public static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public static string? NormalizeNationalCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim();

    public void SetNationalCode(string? code) => NationalCode = NormalizeNationalCode(code);

    private static string NormalizeDisplayName(string? displayName, string fallback)
    {
        var trimmed = (displayName ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return fallback;
        }

        return trimmed.Length > 200 ? trimmed[..200] : trimmed;
    }
}
