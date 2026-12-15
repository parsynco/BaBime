using System.Globalization;
using System.Text.RegularExpressions;
using InsuHub.Application.Notifications;

namespace InsuHub.Infrastructure.Notifications;

/// <summary>FR-NOTIF-006: versioned template management with {{variable}} preview rendering.</summary>
public sealed partial class NotificationTemplateService(
    INotificationTemplateStore store,
    TimeProvider timeProvider) : INotificationTemplateService
{
    private static readonly string[] AllowedChannels = ["sms", "email", "in_app"];

    public Task<IReadOnlyList<NotificationTemplate>> ListAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        store.ListAsync(includeInactive, cancellationToken);

    public async Task<NotificationTemplate> SaveAsync(
        string key,
        string channel,
        string subject,
        string body,
        bool active,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        var normalizedKey = key.Trim().ToLowerInvariant();
        var normalizedChannel = (channel ?? string.Empty).Trim().ToLowerInvariant();
        if (!AllowedChannels.Contains(normalizedChannel, StringComparer.Ordinal))
        {
            throw new ArgumentException("Channel must be sms, email or in_app.", nameof(channel));
        }

        var normalizedSubject = (subject ?? string.Empty).Trim();
        var normalizedBody = body.Trim();
        var now = timeProvider.GetUtcNow();
        var current = await store.FindAsync(normalizedKey, normalizedChannel, cancellationToken).ConfigureAwait(false);
        if (current is not null
            && string.Equals(current.Subject, normalizedSubject, StringComparison.Ordinal)
            && string.Equals(current.Body, normalizedBody, StringComparison.Ordinal))
        {
            if (current.Active == active)
            {
                return current;
            }

            var toggled = current with { Active = active, UpdatedAt = now };
            await store.UpsertAsync(toggled, cancellationToken).ConfigureAwait(false);
            return toggled;
        }

        var next = new NotificationTemplate(
            Guid.NewGuid(),
            normalizedKey,
            normalizedChannel,
            normalizedSubject,
            normalizedBody,
            (current?.Version ?? 0) + 1,
            active,
            current?.CreatedAt ?? now,
            now);
        await store.UpsertAsync(next, cancellationToken).ConfigureAwait(false);
        if (current is not null && current.Active)
        {
            await store.UpsertAsync(current with { Active = false, UpdatedAt = now }, cancellationToken).ConfigureAwait(false);
        }

        return next;
    }

    public async Task<NotificationTemplatePreview?> PreviewAsync(
        string key,
        string channel,
        IReadOnlyDictionary<string, string>? variables,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        var template = await store.FindAsync(key.Trim().ToLowerInvariant(), channel.Trim().ToLowerInvariant(), cancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return null;
        }

        var values = variables is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(variables, StringComparer.OrdinalIgnoreCase);
        var subjectVars = ExtractVariables(template.Subject, values);
        var bodyVars = ExtractVariables(template.Body, values);
        var names = subjectVars.Concat(bodyVars).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return new NotificationTemplatePreview(
            Render(template.Subject, values),
            Render(template.Body, values),
            names);
    }

    private static string Render(string text, Dictionary<string, string> values) =>
        VariablePattern().Replace(
            text,
            match => values.TryGetValue(match.Groups[1].Value.Trim(), out var value)
                ? value
                : match.Value);

    private static string[] ExtractVariables(string text, Dictionary<string, string> values) =>
        VariablePattern().Matches(text)
            .Select(match => match.Groups[1].Value.Trim())
            .Where(name => !values.ContainsKey(name))
            .ToArray();

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_.]+)\s*\}\}")]
    private static partial Regex VariablePattern();
}
