using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Identity;
using InsuHub.Application.Notifications;
using InsuHub.Domain.Identity;
using InsuHub.Infrastructure.Notifications;
using Microsoft.Extensions.DependencyInjection;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Persistence.Aggregates;

namespace InsuHub.Infrastructure.Identity;

/// <summary>
/// Issues and consumes single-use staff password reset links (FR-AUTH-004).
/// The raw token is only sent by email; storage keeps its SHA-256 hash.
/// </summary>
public sealed class StaffPasswordResetService(
    IStaffDirectory staff,
    IStaffPasswordHasher hasher,
    IAggregateRepository repository,
    IEmailSender emailSender,
    StaffPasswordResetOptions options,
    EmailOptions emailOptions,
    TimeProvider timeProvider) : IStaffPasswordResetService
{
    private const string PlatformTenant = "platform";

    public async Task RequestAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        var user = await staff.FindByEmailAsync(normalized, cancellationToken).ConfigureAwait(false);

        // Never reveal whether the account exists.
        if (user is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        var tokenHash = Hash(rawToken);

        var previous = await repository
            .ListByScopeAsync(PlatformTenant, AggregateRecordTypes.StaffPasswordReset, normalized, cancellationToken)
            .ConfigureAwait(false);
        foreach (var record in previous)
        {
            var state = AggregateMappings.ToPasswordReset(record);
            if (state.ConsumedAt is null)
            {
                state.ConsumedAt = now;
                await repository
                    .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        var reset = new StaffPasswordResetState
        {
            UserId = user.Id,
            Email = normalized,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = now.Add(options.Lifetime),
        };
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(reset), cancellationToken)
            .ConfigureAwait(false);

        var link = $"{emailOptions.PublicBaseUrl.TrimEnd('/')}/admin/reset?token={Uri.EscapeDataString(rawToken)}";
        await emailSender.SendAsync(
            new EmailMessage(
                normalized,
                "بازیابی رمز عبور پنل InsuHub",
                PlainTextBody:
                    $"برای تعیین رمز عبور جدید از لینک زیر استفاده کنید (تا {options.Lifetime.TotalMinutes:N0} دقیقه معتبر است):\n{link}\n\nاگر این درخواست را نداده‌اید، این ایمیل را نادیده بگیرید.",
                HtmlBody:
                    $"<div dir=\"rtl\" style=\"font-family:'Rubik',Arial,sans-serif;line-height:1.9\"><p>برای تعیین رمز عبور جدید روی لینک زیر بزنید؛ این لینک یک‌بارمصرف و تا {options.Lifetime.TotalMinutes:N0} دقیقه معتبر است.</p><p><a href=\"{link}\">بازیابی رمز عبور</a></p><p style=\"color:#6b7280;font-size:12px\">اگر این درخواست را نداده‌اید، این ایمیل را نادیده بگیرید.</p></div>"),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<PasswordResetResult> ConfirmAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_INVALID", "لینک بازیابی معتبر نیست.");
        }

        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 10)
        {
            return PasswordResetResult.Fail("PASSWORD_TOO_SHORT", "رمز عبور باید حداقل ۱۰ نویسه باشد.");
        }

        var hash = Hash(token.Trim());
        var record = await repository
            .FindByLookupKeyAnyTenantAsync(AggregateRecordTypes.StaffPasswordReset, hash, cancellationToken)
            .ConfigureAwait(false);
        if (record is null)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_INVALID", "لینک بازیابی معتبر نیست.");
        }

        var state = AggregateMappings.ToPasswordReset(record);
        var now = timeProvider.GetUtcNow();
        if (state.ConsumedAt is not null)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_USED", "این لینک قبلاً استفاده شده است.");
        }

        if (now > state.ExpiresAt)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_EXPIRED", "لینک بازیابی منقضی شده است؛ دوباره درخواست دهید.");
        }

        var user = await staff.FindByIdAsync(state.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_INVALID", "لینک بازیابی معتبر نیست.");
        }

        user.ResetPassword(hasher.Hash(newPassword));
        await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false);

        state.ConsumedAt = now;
        await repository
            .UpsertAsync(AggregateMappings.ToRecord(state), cancellationToken)
            .ConfigureAwait(false);

        return PasswordResetResult.Ok();
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}

/// <summary>In-memory reset links for demo/test hosts.</summary>
public sealed class InMemoryStaffPasswordResetService(
    IServiceScopeFactory scopeFactory,
    IEmailSender emailSender,
    StaffPasswordResetOptions options,
    EmailOptions emailOptions,
    TimeProvider timeProvider) : IStaffPasswordResetService
{
    private readonly ConcurrentDictionary<string, StaffPasswordResetState> _byHash = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _byEmail = new(StringComparer.Ordinal);

    public async Task RequestAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = StaffUser.NormalizeEmail(email);
        await using var scope = scopeFactory.CreateAsyncScope();
        var staff = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        var user = await staff.FindByEmailAsync(normalized, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        if (_byEmail.TryGetValue(normalized, out var previousHash)
            && _byHash.TryGetValue(previousHash, out var previous))
        {
            previous.ConsumedAt = now;
        }

        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))).ToLowerInvariant();
        _byHash[hash] = new StaffPasswordResetState
        {
            UserId = user.Id,
            Email = normalized,
            TokenHash = hash,
            CreatedAt = now,
            ExpiresAt = now.Add(options.Lifetime),
        };
        _byEmail[normalized] = hash;

        var link = $"{emailOptions.PublicBaseUrl.TrimEnd('/')}/admin/reset?token={Uri.EscapeDataString(rawToken)}";
        await emailSender.SendAsync(
            new EmailMessage(
                normalized,
                "بازیابی رمز عبور پنل InsuHub",
                $"<div dir=\"rtl\" style=\"font-family:'Rubik',Arial,sans-serif;line-height:1.9\"><p>لینک یک‌بارمصرف بازیابی رمز عبور:</p><p><a href=\"{link}\">بازیابی رمز عبور</a></p></div>",
                $"لینک بازیابی رمز عبور (تا {options.Lifetime.TotalMinutes:N0} دقیقه): {link}"),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<PasswordResetResult> ConfirmAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 10)
        {
            return PasswordResetResult.Fail("PASSWORD_TOO_SHORT", "رمز عبور باید حداقل ۱۰ نویسه باشد.");
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim()))).ToLowerInvariant();
        if (!_byHash.TryGetValue(hash, out var state))
        {
            return PasswordResetResult.Fail("RESET_TOKEN_INVALID", "لینک بازیابی معتبر نیست.");
        }

        var now = timeProvider.GetUtcNow();
        if (state.ConsumedAt is not null)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_USED", "این لینک قبلاً استفاده شده است.");
        }

        if (now > state.ExpiresAt)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_EXPIRED", "لینک بازیابی منقضی شده است؛ دوباره درخواست دهید.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var staff = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        var hasher = scope.ServiceProvider.GetRequiredService<IStaffPasswordHasher>();
        var user = await staff.FindByIdAsync(state.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null)
        {
            return PasswordResetResult.Fail("RESET_TOKEN_INVALID", "لینک بازیابی معتبر نیست.");
        }

        user.ResetPassword(hasher.Hash(newPassword));
        await staff.UpdateAsync(user, cancellationToken).ConfigureAwait(false);
        state.ConsumedAt = now;
        return PasswordResetResult.Ok();
    }
}
