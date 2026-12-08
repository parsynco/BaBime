namespace InsuHub.Domain.Landing;

public sealed class LandingLead
{
    private LandingLead() { }

    public Guid Id { get; private set; }

    public string Type { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Company { get; private set; }

    public string Email { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public string? Message { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static LandingLead Create(
        string type,
        string name,
        string email,
        string? company = null,
        string? phone = null,
        string? message = null,
        DateTimeOffset? now = null)
    {
        var timestamp = now ?? DateTimeOffset.UtcNow;
        return new LandingLead
        {
            Id = Guid.NewGuid(),
            Type = (type ?? string.Empty).Trim().ToLowerInvariant(),
            Name = (name ?? string.Empty).Trim(),
            Company = string.IsNullOrWhiteSpace(company) ? null : company.Trim(),
            Email = (email ?? string.Empty).Trim(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim(),
            CreatedAt = timestamp,
        };
    }
}
