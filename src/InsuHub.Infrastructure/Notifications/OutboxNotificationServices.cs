using System.Net;
using System.Net.Mail;
using InsuHub.Application.Identity;
using InsuHub.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using InsuHub.Application.Policies;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Notifications;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    public bool EnableSsl { get; set; } = true;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    public string From { get; set; } = "no-reply@insuhub.local";

    public string FromName { get; set; } = "InsuHub";

    public string PublicBaseUrl { get; set; } = "http://localhost:5099";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
}

/// <summary>SMTP transport; falls back to structured logging when SMTP is not configured.</summary>
public sealed partial class SmtpEmailSender(
    EmailOptions options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!options.IsConfigured)
        {
            LogEmail(logger, message.To, message.Subject, message.PlainTextBody ?? message.HtmlBody);
            return;
        }

        using var client = new SmtpClient(options.Host, options.Port)
        {
            EnableSsl = options.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
        };

        if (!string.IsNullOrWhiteSpace(options.UserName))
        {
            client.Credentials = new NetworkCredential(options.UserName, options.Password);
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(options.From, options.FromName),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true,
        };
        mail.To.Add(message.To);

        if (!string.IsNullOrWhiteSpace(message.PlainTextBody))
        {
            mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                message.PlainTextBody,
                null,
                "text/plain"));
        }

        await client.SendMailAsync(mail, cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 5060, Level = LogLevel.Information,
        Message = "Email to {Recipient} ({Subject}): {Body}")]
    private static partial void LogEmail(ILogger logger, string recipient, string subject, string body);
}

/// <summary>Wraps policy SMS in the durable outbox instead of calling the provider inline.</summary>
public sealed class OutboxPolicyNotificationSender(IOutboxStore outbox) : IPolicyNotificationSender
{
    public Task SendPolicyIssuedAsync(
        string phoneNumber,
        string policyNumber,
        string documentUrl,
        CancellationToken cancellationToken = default) =>
        outbox.EnqueueAsync(
            tenantCode: "policy",
            kind: OutboxMessageKinds.Sms,
            recipient: phoneNumber,
            subject: null,
            body: $"بیمه‌نامه {policyNumber} صادر شد. مشاهده سند: {documentUrl}",
            dueAt: null,
            cancellationToken);
}

/// <summary>Queues the policy email with a branded HTML body and tracking code.</summary>
public sealed class OutboxPolicyEmailNotifier(
    IOutboxStore outbox,
    EmailOptions options) : IPolicyEmailNotifier
{
    public Task SendPolicyIssuedAsync(
        string email,
        string customerName,
        string policyNumber,
        string? trackingCode,
        string documentUrl,
        CancellationToken cancellationToken = default)
    {
        var absolute = documentUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? documentUrl
            : options.PublicBaseUrl.TrimEnd('/') + "/" + documentUrl.TrimStart('/');

        var tracking = string.IsNullOrWhiteSpace(trackingCode)
            ? string.Empty
            : $"<p>کد رهگیری: <strong>{WebUtility.HtmlEncode(trackingCode)}</strong></p>";

        var html = $"""
            <div dir="rtl" style="font-family:'Rubik',Arial,sans-serif;line-height:1.9">
              <h2>بیمه‌نامه شما صادر شد</h2>
              <p>{WebUtility.HtmlEncode(customerName)} عزیز،</p>
              <p>بیمه‌نامه <strong>{WebUtility.HtmlEncode(policyNumber)}</strong> با موفقیت صادر شد.</p>
              {tracking}
              <p><a href="{WebUtility.HtmlEncode(absolute)}">دریافت فایل بیمه‌نامه (PDF)</a></p>
              <p style="color:#666;font-size:12px">این لینک زمان‌دار است؛ در صورت انقضا از پنل کاربری خود دوباره دریافت کنید.</p>
            </div>
            """;

        var plain = $"بیمه‌نامه {policyNumber} صادر شد.{(trackingCode is null ? string.Empty : $" کد رهگیری: {trackingCode}.")} دریافت سند: {absolute}";

        return outbox.EnqueueAsync(
            tenantCode: "policy",
            kind: OutboxMessageKinds.Email,
            recipient: email,
            subject: $"صدور بیمه‌نامه {policyNumber}",
            body: html,
            dueAt: null,
            cancellationToken);
    }
}

public sealed partial class LoggingPolicyEmailNotifier(ILogger<LoggingPolicyEmailNotifier> logger) : IPolicyEmailNotifier
{
    public Task SendPolicyIssuedAsync(
        string email,
        string customerName,
        string policyNumber,
        string? trackingCode,
        string documentUrl,
        CancellationToken cancellationToken = default)
    {
        LogEmail(logger, email, policyNumber, trackingCode, documentUrl);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 5064, Level = LogLevel.Information,
        Message = "Policy email to {Email} for {PolicyNumber} ({TrackingCode}): {DocumentUrl}")]
    private static partial void LogEmail(ILogger logger, string email, string policyNumber, string? trackingCode, string documentUrl);
}

/// <summary>Delivers queued SMS/email messages and applies retry backoff.</summary>
public sealed partial class OutboxWorker(
    ISmsSender smsSender,
    IServiceScopeFactory scopeFactory,
    IEmailSender emailSender,
    OutboxOptions options,
    ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Clamp(options.PollIntervalSeconds, 5, 300));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var outbox = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
                var blocklist = scope.ServiceProvider.GetRequiredService<ISmsBlocklist>();
                var messages = await outbox
                    .LeaseAsync(options.BatchSize, TimeSpan.FromMinutes(2), stoppingToken)
                    .ConfigureAwait(false);

                foreach (var message in messages)
                {
                    await DeliverAsync(message, outbox, blocklist, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogScanFailure(logger, ex);
            }

            try
            {
                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task DeliverAsync(
        OutboxMessage message,
        IOutboxStore outbox,
        ISmsBlocklist blocklist,
        CancellationToken cancellationToken)
    {
        try
        {
            if (string.Equals(message.Kind, OutboxMessageKinds.Sms, StringComparison.Ordinal))
            {
                if (await blocklist.IsBlockedAsync(message.TenantCode, message.Recipient, cancellationToken)
                    .ConfigureAwait(false))
                {
                    LogBlocked(logger, message.Recipient);
                }
                else
                {
                    await smsSender.SendAsync(message.Recipient, message.Body, cancellationToken).ConfigureAwait(false);
                }
            }
            else if (string.Equals(message.Kind, OutboxMessageKinds.Email, StringComparison.Ordinal))
            {
                await emailSender.SendAsync(
                    new EmailMessage(
                        message.Recipient,
                        message.Subject ?? "InsuHub",
                        message.Body,
                        StripHtml(message.Body)),
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                throw new InvalidOperationException($"Unknown outbox message kind '{message.Kind}'.");
            }

            await outbox.CompleteAsync(message.Id, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogDeliveryFailure(logger, message.Id, message.Kind, ex);
            await outbox.FailAsync(message.Id, ex.Message, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string StripHtml(string html) =>
        System.Text.RegularExpressions.Regex.Replace(html, "<[^>]+>", " ").Trim();

    [LoggerMessage(EventId = 5061, Level = LogLevel.Debug, Message = "Outbox worker is disabled.")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(EventId = 5062, Level = LogLevel.Error, Message = "Outbox scan failed.")]
    private static partial void LogScanFailure(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 5063, Level = LogLevel.Warning,
        Message = "Outbox delivery of {MessageId} ({Kind}) failed.")]
    private static partial void LogDeliveryFailure(ILogger logger, Guid messageId, string kind, Exception exception);

    [LoggerMessage(EventId = 5065, Level = LogLevel.Information,
        Message = "SMS to {Recipient} skipped because the number is on the opt-out list.")]
    private static partial void LogBlocked(ILogger logger, string recipient);
}
