using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using InsuHub.Application.Identity;
using InsuHub.Application.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Notifications;

/// <summary>
/// FarazSMS / IranPayamak web service client (https://api.iranpayamak.com).
/// Implements the recommended pattern-send path plus free-form, keyword, peer-to-peer,
/// balance, profile and line queries. Also adapts to <see cref="ISmsSender"/> so the outbox
/// can use it as the active SMS provider.
/// </summary>
/// <remarks>
/// Authentication uses the <c>Api-Key</c> header (case-sensitive). Transient network and
/// 5xx failures are retried with exponential backoff; 4xx responses are returned immediately.
/// </remarks>
public sealed partial class FarazSmsService(
    HttpClient httpClient,
    IOptions<SmsOptions> options,
    ILogger<FarazSmsService> logger) : IFarazSmsService, ISmsSender
{
    public const string DefaultBaseUrl = "https://api.iranpayamak.com";

    private const int MaxAttempts = 3;
    private static readonly TimeSpan RetryBaseDelay = TimeSpan.FromMilliseconds(300);

    private readonly SmsOptions _options = options.Value;

    private string BaseUrl => string.IsNullOrWhiteSpace(_options.BaseUrl)
        ? DefaultBaseUrl
        : _options.BaseUrl.Trim().TrimEnd('/');

    private string ApiKey => string.IsNullOrWhiteSpace(_options.ApiKey)
        ? throw new InvalidOperationException("Sms:ApiKey is required when Sms:Provider is farazsms.")
        : _options.ApiKey.Trim();

    private string Sender => string.IsNullOrWhiteSpace(_options.Sender)
        ? throw new InvalidOperationException("Sms:Sender is required when Sms:Provider is farazsms.")
        : _options.Sender.Trim();

    private string NumberFormat => string.IsNullOrWhiteSpace(_options.NumberFormat)
        ? "english"
        : _options.NumberFormat.Trim();

    // ---------------------------------------------------------------- ISmsSender

    public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default) =>
        SendOtpCoreAsync(phoneNumber, code, cancellationToken);

    public Task SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default) =>
        SendFreeFormCoreAsync(phoneNumber, message, cancellationToken);

    private async Task SendOtpCoreAsync(string phoneNumber, string code, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        FarazSmsResult result;
        if (!string.IsNullOrWhiteSpace(_options.OtpPatternCode))
        {
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [_options.OtpPatternVariable ?? "code"] = code,
            };
            result = await SendPatternAsync(
                new FarazSmsPatternRequest(phoneNumber, _options.OtpPatternCode!.Trim(), attributes, Sender, NumberFormat),
                cancellationToken).ConfigureAwait(false);
        }
        else
        {
            result = await SendKeywordAsync(
                new FarazSmsKeywordRequest(
                    [new FarazSmsKeywordRecipient(phoneNumber, new Dictionary<string, string>(StringComparer.Ordinal) { ["code"] = code })],
                    $"کد ورود شما در InsuHub: %code%",
                    Sender,
                    NumberFormat),
                cancellationToken).ConfigureAwait(false);
        }

        EnsureSucceeded(result, "OTP");
    }

    private async Task SendFreeFormCoreAsync(string phoneNumber, string message, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var result = await SendPeerToPeerAsync(
            new FarazSmsPeerToPeerRequest(
                [new FarazSmsPeer(message, [phoneNumber])],
                Sender,
                NumberFormat),
            cancellationToken).ConfigureAwait(false);

        EnsureSucceeded(result, "SMS");
    }

    // ---------------------------------------------------------------- IFarazSmsService

    public async Task<FarazSmsResult> SendPatternAsync(
        FarazSmsPatternRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PatternCode);

        var body = new PatternBody
        {
            Code = request.PatternCode.Trim(),
            Recipient = request.Recipient.Trim(),
            Attributes = request.Attributes is null
                ? null
                : new Dictionary<string, string>(request.Attributes, StringComparer.Ordinal),
            LineNumber = string.IsNullOrWhiteSpace(request.LineNumber) ? Sender : request.LineNumber.Trim(),
            NumberFormat = NormalizeFormat(request.NumberFormat),
            Schedule = string.IsNullOrWhiteSpace(request.Schedule) ? null : request.Schedule,
        };

        return await SendEnvelopeAsync("/ws/v1/sms/pattern", body, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FarazSmsResult> SendSimpleAsync(
        FarazSmsSimpleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);
        if (request.Recipients.Count == 0)
        {
            return FarazSmsResult.Fail("FARAZSMS_NO_RECIPIENTS", "دریافت‌کننده‌ای برای ارسال تعیین نشده است.");
        }

        var recipients = request.Recipients
            .Where(number => !string.IsNullOrWhiteSpace(number))
            .Select(number => new Dictionary<string, object?> { ["mobile"] = number.Trim() })
            .ToList();

        return await SendKeywordPayloadAsync(
            request.Text,
            string.IsNullOrWhiteSpace(request.LineNumber) ? Sender : request.LineNumber.Trim(),
            NormalizeFormat(request.NumberFormat),
            string.IsNullOrWhiteSpace(request.Schedule) ? null : request.Schedule,
            recipients,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<FarazSmsResult> SendKeywordAsync(
        FarazSmsKeywordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);
        if (request.Recipients.Count == 0)
        {
            return FarazSmsResult.Fail("FARAZSMS_NO_RECIPIENTS", "دریافت‌کننده‌ای برای ارسال تعیین نشده است.");
        }

        var recipients = request.Recipients
            .Where(recipient => !string.IsNullOrWhiteSpace(recipient.Mobile))
            .Select(recipient =>
            {
                var entry = new Dictionary<string, object?> { ["mobile"] = recipient.Mobile.Trim() };
                if (recipient.Variables is not null)
                {
                    foreach (var pair in recipient.Variables)
                    {
                        entry[pair.Key] = pair.Value;
                    }
                }

                return entry;
            })
            .ToList();

        return await SendKeywordPayloadAsync(
            request.Text,
            string.IsNullOrWhiteSpace(request.LineNumber) ? Sender : request.LineNumber.Trim(),
            NormalizeFormat(request.NumberFormat),
            string.IsNullOrWhiteSpace(request.Schedule) ? null : request.Schedule,
            recipients,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<FarazSmsResult> SendKeywordPayloadAsync(
        string text,
        string lineNumber,
        string numberFormat,
        string? schedule,
        IReadOnlyList<Dictionary<string, object?>> recipients,
        CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object?>
        {
            ["text"] = text,
            ["line_number"] = lineNumber,
            ["number_format"] = numberFormat,
            ["recipients"] = recipients,
        };

        if (!string.IsNullOrWhiteSpace(schedule))
        {
            body["schedule"] = schedule;
        }

        return await SendEnvelopeAsync("/ws/v1/sms/keywords", body, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FarazSmsResult> SendSampleAsync(
        FarazSmsSampleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);

        var body = new SampleBody
        {
            Text = request.Text,
            LineNumber = string.IsNullOrWhiteSpace(request.LineNumber) ? Sender : request.LineNumber.Trim(),
            NumberFormat = NormalizeFormat(request.NumberFormat),
            Schedule = string.IsNullOrWhiteSpace(request.Schedule) ? null : request.Schedule,
        };

        return await SendEnvelopeAsync("/ws/v1/sms/sample", body, cancellationToken).ConfigureAwait(false);
    }

    public async Task<FarazSmsResult> SendPeerToPeerAsync(
        FarazSmsPeerToPeerRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Peers.Count == 0 || request.Peers.All(peer => peer.Recipients.Count == 0))
        {
            return FarazSmsResult.Fail("FARAZSMS_NO_RECIPIENTS", "دریافت‌کننده‌ای برای ارسال تعیین نشده است.");
        }

        var body = new PeerToPeerBody
        {
            LineNumber = string.IsNullOrWhiteSpace(request.LineNumber) ? Sender : request.LineNumber.Trim(),
            NumberFormat = NormalizeFormat(request.NumberFormat),
            Schedule = string.IsNullOrWhiteSpace(request.Schedule) ? null : request.Schedule,
            Peers = request.Peers
                .Where(peer => peer.Recipients.Count > 0)
                .Select(peer => new PeerBody
                {
                    Text = peer.Text,
                    Recipients = peer.Recipients
                        .Where(number => !string.IsNullOrWhiteSpace(number))
                        .Select(number => number.Trim())
                        .ToList(),
                })
                .ToList(),
        };

        return await SendEnvelopeAsync("/ws/v1/sms/peer-to-peer", body, cancellationToken, expectArray: true)
            .ConfigureAwait(false);
    }

    public async Task<FarazSmsBalanceResult> GetBalanceAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var envelope = await GetEnvelopeAsync("/ws/v1/account/balance", cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsBalanceResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت موجودی.");
            }

            var data = envelope.Data;
            if (data.ValueKind != JsonValueKind.Object)
            {
                return FarazSmsBalanceResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ موجودی نامعتبر است.");
            }

            long? amount = TryReadLong(data, "balanceAmount", "balance_amount");
            int? count = (int?)TryReadLong(data, "balanceCount", "balance_count");
            return FarazSmsBalanceResult.Ok(amount, count);
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "balance", ex);
            return FarazSmsBalanceResult.Fail(
                ex.StatusCode is >= 400 and < 500 ? $"FARAZSMS_HTTP_{ex.StatusCode}" : "FARAZSMS_UNAVAILABLE",
                ex.StatusCode is >= 400 and < 500 ? "سرویس پیامک درخواست را رد کرد." : "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "balance", ex);
            return FarazSmsBalanceResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    public async Task<FarazSmsAccountProfileResult> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var envelope = await GetEnvelopeAsync("/ws/v1/account/profile", cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsAccountProfileResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت پروفایل.");
            }

            var data = envelope.Data;
            if (data.ValueKind != JsonValueKind.Object)
            {
                return FarazSmsAccountProfileResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ پروفایل نامعتبر است.");
            }

            return FarazSmsAccountProfileResult.Ok(
                TryReadString(data, "displayName", "display_name"),
                TryReadString(data, "mobile"),
                TryReadBool(data, "verified"),
                TryReadBool(data, "blocked"));
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "profile", ex);
            return FarazSmsAccountProfileResult.Fail(
                ex.StatusCode is >= 400 and < 500 ? $"FARAZSMS_HTTP_{ex.StatusCode}" : "FARAZSMS_UNAVAILABLE",
                ex.StatusCode is >= 400 and < 500 ? "سرویس پیامک درخواست را رد کرد." : "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "profile", ex);
            return FarazSmsAccountProfileResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    public async Task<FarazSmsLinesResult> GetAccessibleLinesAsync(
        string? search = null,
        bool? isDedicated = null,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        }

        if (isDedicated is { } dedicated)
        {
            query.Add($"is_dedicated={(dedicated ? "true" : "false")}");
        }

        var path = "/ws/v1/lines/accessible" + (query.Count > 0 ? $"?{string.Join('&', query)}" : string.Empty);
        try
        {
            var envelope = await GetEnvelopeAsync(path, cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsLinesResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت خطوط.");
            }

            var lines = new List<FarazSmsLine>();
            if (envelope.Data.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in envelope.Data.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var number = TryReadString(item, "number", "line_number", "lineNumber", "value");
                    if (string.IsNullOrWhiteSpace(number))
                    {
                        continue;
                    }

                    lines.Add(new FarazSmsLine(number, TryReadBool(item, "is_dedicated", "isDedicated") ?? false));
                }
            }

            return FarazSmsLinesResult.Ok(lines);
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "lines", ex);
            return FarazSmsLinesResult.Fail(
                ex.StatusCode is >= 400 and < 500 ? $"FARAZSMS_HTTP_{ex.StatusCode}" : "FARAZSMS_UNAVAILABLE",
                ex.StatusCode is >= 400 and < 500 ? "سرویس پیامک درخواست را رد کرد." : "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "lines", ex);
            return FarazSmsLinesResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    public async Task<FarazSmsPatternsResult> GetPatternsAsync(
        string? search = null,
        string? status = null,
        bool? isShared = null,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status.Trim())}");
        if (isShared is { } s) query.Add($"share={(s ? 1 : 0)}");
        var path = "/ws/v1/patterns" + (query.Count > 0 ? $"?{string.Join('&', query)}" : string.Empty);
        try
        {
            var envelope = await GetEnvelopeAsync(path, cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsPatternsResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت پترن‌ها.");
            }

            var items = new List<FarazSmsPatternSummary>();
            foreach (var item in ExtractArray(envelope.Data))
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                items.Add(new FarazSmsPatternSummary(
                    TryReadString(item, "code", "pattern_code", "id") ?? string.Empty,
                    TryReadString(item, "title", "name"),
                    TryReadString(item, "status"),
                    TryReadString(item, "text", "pattern")));
            }

            return FarazSmsPatternsResult.Ok(items);
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "patterns", ex);
            return FarazSmsPatternsResult.Fail("FARAZSMS_UNAVAILABLE", "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "patterns", ex);
            return FarazSmsPatternsResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    public async Task<FarazSmsSendRequestsResult> GetSendRequestsAsync(
        string? search = null,
        string? status = null,
        long? lineId = null,
        int page = 1,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status.Trim())}");
        if (lineId is { } l) query.Add($"line_id={l}");
        query.Add($"page={Math.Max(1, page)}");
        query.Add($"limit={Math.Clamp(limit, 1, 100)}");
        var path = $"/ws/v1/send_request?{string.Join('&', query)}";
        try
        {
            var envelope = await GetEnvelopeAsync(path, cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsSendRequestsResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت گزارش ارسال.");
            }

            var items = new List<FarazSmsSendRequestSummary>();
            foreach (var item in ExtractArray(envelope.Data))
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                items.Add(new FarazSmsSendRequestSummary(
                    TryReadString(item, "id", "send_request_id") ?? string.Empty,
                    TryReadString(item, "status"),
                    TryReadString(item, "type", "send_type"),
                    (int?)TryReadLong(item, "recipient_count", "recipients_count", "count"),
                    TryReadString(item, "line_number", "line")));
            }

            return FarazSmsSendRequestsResult.Ok(items, TryReadTotal(envelope.Data));
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "send-requests", ex);
            return FarazSmsSendRequestsResult.Fail("FARAZSMS_UNAVAILABLE", "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "send-requests", ex);
            return FarazSmsSendRequestsResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    public async Task<FarazSmsSendRequestDetailResult> GetSendRequestAsync(
        string sendRequestId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sendRequestId);
        var path = $"/ws/v1/send_request/{Uri.EscapeDataString(sendRequestId.Trim())}";
        try
        {
            var envelope = await GetEnvelopeAsync(path, cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsSendRequestDetailResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت جزئیات ارسال.");
            }

            var data = envelope.Data.ValueKind == JsonValueKind.Object ? envelope.Data : default;
            return FarazSmsSendRequestDetailResult.Ok(
                TryReadString(data, "id", "send_request_id") ?? sendRequestId,
                TryReadString(data, "status"),
                TryReadString(data, "type", "send_type"),
                (int?)TryReadLong(data, "recipient_count", "recipients_count", "count"),
                TryReadString(data, "line_number", "line"));
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "send-request", ex);
            return FarazSmsSendRequestDetailResult.Fail("FARAZSMS_UNAVAILABLE", "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "send-request", ex);
            return FarazSmsSendRequestDetailResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    public async Task<FarazSmsSendRequestItemsResult> GetSendRequestItemsAsync(
        string sendRequestId,
        string? search = null,
        string? status = null,
        int page = 1,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sendRequestId);
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status.Trim())}");
        query.Add($"page={Math.Max(1, page)}");
        query.Add($"limit={Math.Clamp(limit, 1, 200)}");
        var path = $"/ws/v1/send_request/{Uri.EscapeDataString(sendRequestId.Trim())}/items?{string.Join('&', query)}";
        try
        {
            var envelope = await GetEnvelopeAsync(path, cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsSendRequestItemsResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت آیتم‌های ارسال.");
            }

            var items = new List<FarazSmsSendRequestItem>();
            foreach (var item in ExtractArray(envelope.Data))
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                items.Add(new FarazSmsSendRequestItem(
                    TryReadString(item, "mobile", "recipient"),
                    TryReadString(item, "status"),
                    TryReadString(item, "message", "error"),
                    TryReadDate(item, "sent_at", "sentAt", "delivered_at")));
            }

            return FarazSmsSendRequestItemsResult.Ok(items, TryReadTotal(envelope.Data));
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "send-request-items", ex);
            return FarazSmsSendRequestItemsResult.Fail("FARAZSMS_UNAVAILABLE", "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "send-request-items", ex);
            return FarazSmsSendRequestItemsResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    public async Task<FarazSmsInboxResult> GetInboxAsync(
        int page = 1,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var path = $"/ws/v1/inbox?page={Math.Max(1, page)}&limit={Math.Clamp(limit, 1, 100)}";
        try
        {
            var envelope = await GetEnvelopeAsync(path, cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                return FarazSmsInboxResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "خطا در دریافت صندوق ورودی.");
            }

            var items = new List<FarazSmsInboxMessage>();
            foreach (var item in ExtractArray(envelope.Data))
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                items.Add(new FarazSmsInboxMessage(
                    TryReadString(item, "mobile", "sender"),
                    TryReadString(item, "text", "message"),
                    TryReadString(item, "line_number", "line"),
                    TryReadDate(item, "received_at", "receivedAt", "created_at")));
            }

            return FarazSmsInboxResult.Ok(items, TryReadTotal(envelope.Data));
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, "inbox", ex);
            return FarazSmsInboxResult.Fail("FARAZSMS_UNAVAILABLE", "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, "inbox", ex);
            return FarazSmsInboxResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    // ---------------------------------------------------------------- transport

    private async Task<FarazSmsResult> SendEnvelopeAsync<TBody>(
        string path,
        TBody body,
        CancellationToken cancellationToken,
        bool expectArray = false)
    {
        try
        {
            var envelope = await PostEnvelopeAsync(path, body, cancellationToken).ConfigureAwait(false);
            if (!envelope.Succeeded)
            {
                LogRejected(logger, path, envelope.ErrorCode, envelope.ErrorMessage);
                return FarazSmsResult.Fail(envelope.ErrorCode ?? "FARAZSMS_ERROR", envelope.ErrorMessage ?? "ارسال پیامک ناموفق بود.");
            }

            var requestId = expectArray ? ReadFirstRequestId(envelope.Data) : ReadRequestId(envelope.Data);
            LogSent(logger, path, requestId);
            return FarazSmsResult.Ok(requestId);
        }
        catch (FarazSmsTransportException ex)
        {
            LogTransportFailure(logger, path, ex);
            return ex.StatusCode is >= 400 and < 500
                ? FarazSmsResult.Fail($"FARAZSMS_HTTP_{ex.StatusCode}", "سرویس پیامک درخواست را رد کرد.")
                : FarazSmsResult.Fail("FARAZSMS_UNAVAILABLE", "سرویس پیامک در دسترس نیست.");
        }
        catch (JsonException ex)
        {
            LogTransportFailure(logger, path, ex);
            return FarazSmsResult.Fail("FARAZSMS_INVALID_RESPONSE", "پاسخ سرویس پیامک قابل خواندن نیست.");
        }
    }

    private async Task<ApiEnvelope> GetEnvelopeAsync(string path, CancellationToken cancellationToken)
    {
        var payload = await ExecuteWithRetryAsync<object?>(HttpMethod.Get, path, body: null, cancellationToken).ConfigureAwait(false);
        return ParseEnvelope(payload);
    }

    private async Task<ApiEnvelope> PostEnvelopeAsync<TBody>(string path, TBody body, CancellationToken cancellationToken)
    {
        var payload = await ExecuteWithRetryAsync(HttpMethod.Post, path, body, cancellationToken).ConfigureAwait(false);
        return ParseEnvelope(payload);
    }

    private async Task<string> ExecuteWithRetryAsync<TBody>(
        HttpMethod method,
        string path,
        TBody? body,
        CancellationToken cancellationToken)
    {
        var uri = new Uri($"{BaseUrl}{path}");
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, uri);
            request.Headers.TryAddWithoutValidation("Api-Key", ApiKey);
            request.Headers.Accept.ParseAdd("application/json");
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, body.GetType(), options: null);
                request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            }

            try
            {
                using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
                var isTransient = (int)response.StatusCode >= 500;
                if (isTransient && attempt < MaxAttempts)
                {
                    await DelayAsync(attempt, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new FarazSmsTransportException(
                        $"FarazSMS {method} {path} returned {(int)response.StatusCode} ({response.StatusCode}).",
                        statusCode: (int)response.StatusCode);
                }

                return payload;
            }
            catch (FarazSmsTransportException)
            {
                throw;
            }
            catch (HttpRequestException) when (attempt < MaxAttempts)
            {
                await DelayAsync(attempt, cancellationToken).ConfigureAwait(false);
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < MaxAttempts)
            {
                await DelayAsync(attempt, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                throw new FarazSmsTransportException($"FarazSMS {method} {path} failed.", inner: ex);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new FarazSmsTransportException($"FarazSMS {method} {path} timed out.", inner: ex);
            }
        }
    }

    private static Task DelayAsync(int attempt, CancellationToken cancellationToken) =>
        Task.Delay(TimeSpan.FromMilliseconds(RetryBaseDelay.TotalMilliseconds * attempt), cancellationToken);

    private static ApiEnvelope ParseEnvelope(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return ApiEnvelope.Fail("FARAZSMS_EMPTY_RESPONSE", "پاسخ خالی از سرویس پیامک.");
        }

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return ApiEnvelope.Fail("FARAZSMS_INVALID_RESPONSE", "ساختار پاسخ سرویس پیامک نامعتبر است.");
        }

        var status = TryReadString(root, "status");
        var message = ReadMessage(root);
        var succeeded = string.Equals(status, "success", StringComparison.OrdinalIgnoreCase);
        var data = root.TryGetProperty("data", out var dataElement) ? dataElement.Clone() : default;

        return succeeded
            ? ApiEnvelope.Ok(data)
            : ApiEnvelope.Fail(status ?? "FARAZSMS_ERROR", message ?? "سرویس پیامک درخواست را رد کرد.");
    }

    private static string? ReadMessage(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var message))
        {
            return null;
        }

        return message.ValueKind switch
        {
            JsonValueKind.String => message.GetString(),
            JsonValueKind.Null => null,
            JsonValueKind.Object => message.GetRawText(),
            _ => message.ToString(),
        };
    }

    private static string? ReadRequestId(JsonElement data) =>
        data.ValueKind switch
        {
            JsonValueKind.Number => data.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonValueKind.String => data.GetString(),
            _ => null,
        };

    private static string? ReadFirstRequestId(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Array)
        {
            return ReadRequestId(data);
        }

        foreach (var item in data.EnumerateArray())
        {
            var id = ReadRequestId(item);
            if (!string.IsNullOrWhiteSpace(id))
            {
                return id;
            }
        }

        return null;
    }

    private static long? TryReadLong(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var value))
            {
                if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
                {
                    return number;
                }

                if (value.ValueKind == JsonValueKind.String
                    && long.TryParse(value.GetString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }
            }
        }

        return null;
    }

    private static string? TryReadString(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static bool? TryReadBool(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (!obj.TryGetProperty(name, out var value))
            {
                continue;
            }

            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }

            if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static IEnumerable<JsonElement> ExtractArray(JsonElement data)
    {
        if (data.ValueKind == JsonValueKind.Array)
        {
            return data.EnumerateArray();
        }

        if (data.ValueKind == JsonValueKind.Object)
        {
            foreach (var name in new[] { "data", "items", "results", "rows", "list" })
            {
                if (data.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    return arr.EnumerateArray();
                }
            }
        }

        return Array.Empty<JsonElement>();
    }

    private static int? TryReadTotal(JsonElement data)
    {
        if (data.ValueKind == JsonValueKind.Object)
        {
            var total = TryReadLong(data, "total", "totalCount", "total_count", "count");
            if (total is not null)
            {
                return (int)total;
            }
        }

        return null;
    }

    private static DateTimeOffset? TryReadDate(JsonElement obj, params string[] names)
    {
        foreach (var name in names)
        {
            if (obj.TryGetProperty(name, out var value))
            {
                if (value.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
                {
                    return parsed;
                }
            }
        }

        return null;
    }

    private static string NormalizeFormat(string? numberFormat) =>
        string.Equals(numberFormat?.Trim(), "persian", StringComparison.OrdinalIgnoreCase) ? "persian" : "english";

    private static void EnsureSucceeded(FarazSmsResult result, string kind)
    {
        if (!result.Succeeded)
        {
            throw new FarazSmsException(
                $"{kind} send via FarazSMS failed: {result.ErrorCode} {result.ErrorMessage}".Trim());
        }
    }

    // ---------------------------------------------------------------- bodies

    private sealed class PatternBody
    {
        [JsonPropertyName("code")] public string Code { get; set; } = string.Empty;
        [JsonPropertyName("recipient")] public string Recipient { get; set; } = string.Empty;
        [JsonPropertyName("attributes")] public Dictionary<string, string>? Attributes { get; set; }
        [JsonPropertyName("line_number")] public string LineNumber { get; set; } = string.Empty;
        [JsonPropertyName("number_format")] public string NumberFormat { get; set; } = "english";
        [JsonPropertyName("schedule")] public string? Schedule { get; set; }
    }

    private sealed class SampleBody
    {
        [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
        [JsonPropertyName("line_number")] public string LineNumber { get; set; } = string.Empty;
        [JsonPropertyName("number_format")] public string NumberFormat { get; set; } = "english";
        [JsonPropertyName("schedule")] public string? Schedule { get; set; }
    }

    private sealed class PeerToPeerBody
    {
        [JsonPropertyName("line_number")] public string LineNumber { get; set; } = string.Empty;
        [JsonPropertyName("number_format")] public string NumberFormat { get; set; } = "english";
        [JsonPropertyName("schedule")] public string? Schedule { get; set; }
        [JsonPropertyName("peers")] public List<PeerBody> Peers { get; set; } = [];
    }

    private sealed class PeerBody
    {
        [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
        [JsonPropertyName("recipients")] public List<string> Recipients { get; set; } = [];
    }

    private sealed record ApiEnvelope(bool Succeeded, string? ErrorCode, string? ErrorMessage, JsonElement Data)
    {
        public static ApiEnvelope Ok(JsonElement data) => new(true, null, null, data);
        public static ApiEnvelope Fail(string code, string message) => new(false, code, message, default);
    }

    private sealed class FarazSmsTransportException(string message, int? statusCode = null, Exception? inner = null)
        : Exception(message, inner)
    {
        public int? StatusCode { get; } = statusCode;
    }

    private sealed class FarazSmsException(string message) : Exception(message);

    [LoggerMessage(EventId = 5070, Level = LogLevel.Information,
        Message = "FarazSMS {Path} accepted; request id {RequestId}.")]
    private static partial void LogSent(ILogger logger, string path, string? requestId);

    [LoggerMessage(EventId = 5071, Level = LogLevel.Warning,
        Message = "FarazSMS {Path} rejected: {ErrorCode} {ErrorMessage}")]
    private static partial void LogRejected(ILogger logger, string path, string? errorCode, string? errorMessage);

    [LoggerMessage(EventId = 5072, Level = LogLevel.Error,
        Message = "FarazSMS transport failure for {Operation}.")]
    private static partial void LogTransportFailure(ILogger logger, string operation, Exception exception);
}
