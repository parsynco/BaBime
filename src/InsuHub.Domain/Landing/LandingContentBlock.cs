namespace InsuHub.Domain.Landing;

public sealed class LandingContentBlock
{
    private LandingContentBlock() { }

    public Guid Id { get; private set; }

    public string Key { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public string Body { get; private set; } = string.Empty;

    public bool IsPublished { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static LandingContentBlock Create(
        string key,
        string title,
        string body,
        bool isPublished = true,
        DateTimeOffset? now = null)
    {
        var timestamp = now ?? DateTimeOffset.UtcNow;
        return new LandingContentBlock
        {
            Id = Guid.NewGuid(),
            Key = NormalizeKey(key),
            Title = (title ?? string.Empty).Trim(),
            Body = (body ?? string.Empty).Trim(),
            IsPublished = isPublished,
            CreatedAt = timestamp,
            UpdatedAt = timestamp,
        };
    }

    public void Update(string title, string body, bool isPublished)
    {
        Title = (title ?? string.Empty).Trim();
        Body = (body ?? string.Empty).Trim();
        IsPublished = isPublished;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static string NormalizeKey(string? key)
    {
        var normalized = (key ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is < 2 or > 80
            || !normalized.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_' || c == '.'))
        {
            throw new ArgumentException("Content key must be 2-80 lowercase letters, digits, dashes, underscores or dots.", nameof(key));
        }
        return normalized;
    }
}
