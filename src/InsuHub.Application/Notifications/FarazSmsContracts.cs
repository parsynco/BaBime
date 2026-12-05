namespace InsuHub.Application.Notifications;

/// <summary>
/// Shared service for the FarazSMS / IranPayamak web service (https://api.iranpayamak.com).
/// Exposes the recommended (pattern) send path plus balance, profile and line queries.
/// </summary>
public interface IFarazSmsService
{
    /// <summary>Send a templated (pattern) SMS — fastest and most reliable path.</summary>
    Task<FarazSmsResult> SendPatternAsync(
        FarazSmsPatternRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Send a free-form simple SMS to one or more recipients.</summary>
    Task<FarazSmsResult> SendSimpleAsync(
        FarazSmsSimpleRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Send a message with variable keywords to many recipients.</summary>
    Task<FarazSmsResult> SendKeywordAsync(
        FarazSmsKeywordRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Send a sample message to the account owner (testing).</summary>
    Task<FarazSmsResult> SendSampleAsync(
        FarazSmsSampleRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Peer-to-peer send: different text per recipient group.</summary>
    Task<FarazSmsResult> SendPeerToPeerAsync(
        FarazSmsPeerToPeerRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Account credit balance.</summary>
    Task<FarazSmsBalanceResult> GetBalanceAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Account profile.</summary>
    Task<FarazSmsAccountProfileResult> GetProfileAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Accessible sender lines.</summary>
    Task<FarazSmsLinesResult> GetAccessibleLinesAsync(
        string? search = null,
        bool? isDedicated = null,
        CancellationToken cancellationToken = default);

    /// <summary>List the account's SMS patterns (templates).</summary>
    Task<FarazSmsPatternsResult> GetPatternsAsync(
        string? search = null,
        string? status = null,
        bool? isShared = null,
        CancellationToken cancellationToken = default);

    /// <summary>Paged list of send requests (delivery reports).</summary>
    Task<FarazSmsSendRequestsResult> GetSendRequestsAsync(
        string? search = null,
        string? status = null,
        long? lineId = null,
        int page = 1,
        int limit = 20,
        CancellationToken cancellationToken = default);

    /// <summary>Details of a single send request.</summary>
    Task<FarazSmsSendRequestDetailResult> GetSendRequestAsync(
        string sendRequestId,
        CancellationToken cancellationToken = default);

    /// <summary>Paged items (recipient-level delivery status) of a send request.</summary>
    Task<FarazSmsSendRequestItemsResult> GetSendRequestItemsAsync(
        string sendRequestId,
        string? search = null,
        string? status = null,
        int page = 1,
        int limit = 50,
        CancellationToken cancellationToken = default);

    /// <summary>Paged inbound (inbox) messages.</summary>
    Task<FarazSmsInboxResult> GetInboxAsync(
        int page = 1,
        int limit = 20,
        CancellationToken cancellationToken = default);
}

public sealed record FarazSmsResult(
    bool Succeeded,
    string? RequestId,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsResult Ok(string? requestId) => new(true, requestId, null, null);
    public static FarazSmsResult Fail(string code, string message) => new(false, null, code, message);
}

public sealed record FarazSmsBalanceResult(
    bool Succeeded,
    long? BalanceAmount,
    int? BalanceCount,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsBalanceResult Ok(long? amount, int? count) => new(true, amount, count, null, null);
    public static FarazSmsBalanceResult Fail(string code, string message) => new(false, null, null, code, message);
}

public sealed record FarazSmsAccountProfileResult(
    bool Succeeded,
    string? DisplayName,
    string? Mobile,
    bool? Verified,
    bool? Blocked,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsAccountProfileResult Ok(string? displayName, string? mobile, bool? verified, bool? blocked) =>
        new(true, displayName, mobile, verified, blocked, null, null);
    public static FarazSmsAccountProfileResult Fail(string code, string message) =>
        new(false, null, null, null, null, code, message);
}

public sealed record FarazSmsLinesResult(
    bool Succeeded,
    IReadOnlyList<FarazSmsLine> Lines,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsLinesResult Ok(IReadOnlyList<FarazSmsLine> lines) => new(true, lines, null, null);
    public static FarazSmsLinesResult Fail(string code, string message) => new(false, Array.Empty<FarazSmsLine>(), code, message);
}

public sealed record FarazSmsLine(string Number, bool IsDedicated);

public sealed record FarazSmsPatternRequest(
    string Recipient,
    string PatternCode,
    IDictionary<string, string>? Attributes = null,
    string? LineNumber = null,
    string NumberFormat = "english",
    string? Schedule = null);

public sealed record FarazSmsSimpleRequest(
    IReadOnlyList<string> Recipients,
    string Text,
    string LineNumber,
    string NumberFormat = "english",
    string? Schedule = null);

public sealed record FarazSmsKeywordRequest(
    IReadOnlyList<FarazSmsKeywordRecipient> Recipients,
    string Text,
    string LineNumber,
    string NumberFormat = "english",
    string? Schedule = null);

public sealed record FarazSmsKeywordRecipient(
    string Mobile,
    IDictionary<string, string>? Variables = null);

public sealed record FarazSmsSampleRequest(
    string Text,
    string LineNumber,
    string NumberFormat = "english",
    string? Schedule = null);

public sealed record FarazSmsPeerToPeerRequest(
    IReadOnlyList<FarazSmsPeer> Peers,
    string LineNumber,
    string NumberFormat = "english",
    string? Schedule = null);

public sealed record FarazSmsPeer(
    string Text,
    IReadOnlyList<string> Recipients);

public sealed record FarazSmsPatternsResult(
    bool Succeeded,
    IReadOnlyList<FarazSmsPatternSummary> Items,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsPatternsResult Ok(IReadOnlyList<FarazSmsPatternSummary> items) => new(true, items, null, null);
    public static FarazSmsPatternsResult Fail(string code, string message) => new(false, Array.Empty<FarazSmsPatternSummary>(), code, message);
}

public sealed record FarazSmsPatternSummary(string Code, string? Title, string? Status, string? Text);

public sealed record FarazSmsSendRequestsResult(
    bool Succeeded,
    IReadOnlyList<FarazSmsSendRequestSummary> Items,
    int? TotalCount,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsSendRequestsResult Ok(IReadOnlyList<FarazSmsSendRequestSummary> items, int? total) => new(true, items, total, null, null);
    public static FarazSmsSendRequestsResult Fail(string code, string message) => new(false, Array.Empty<FarazSmsSendRequestSummary>(), null, code, message);
}

public sealed record FarazSmsSendRequestSummary(string Id, string? Status, string? Type, int? RecipientCount, string? LineNumber);

public sealed record FarazSmsSendRequestDetailResult(
    bool Succeeded,
    string? Id,
    string? Status,
    string? Type,
    int? RecipientCount,
    string? LineNumber,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsSendRequestDetailResult Ok(string? id, string? status, string? type, int? recipientCount, string? lineNumber) =>
        new(true, id, status, type, recipientCount, lineNumber, null, null);
    public static FarazSmsSendRequestDetailResult Fail(string code, string message) =>
        new(false, null, null, null, null, null, code, message);
}

public sealed record FarazSmsSendRequestItemsResult(
    bool Succeeded,
    IReadOnlyList<FarazSmsSendRequestItem> Items,
    int? TotalCount,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsSendRequestItemsResult Ok(IReadOnlyList<FarazSmsSendRequestItem> items, int? total) => new(true, items, total, null, null);
    public static FarazSmsSendRequestItemsResult Fail(string code, string message) => new(false, Array.Empty<FarazSmsSendRequestItem>(), null, code, message);
}

public sealed record FarazSmsSendRequestItem(string? Mobile, string? Status, string? Message, DateTimeOffset? SentAt);

public sealed record FarazSmsInboxResult(
    bool Succeeded,
    IReadOnlyList<FarazSmsInboxMessage> Items,
    int? TotalCount,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static FarazSmsInboxResult Ok(IReadOnlyList<FarazSmsInboxMessage> items, int? total) => new(true, items, total, null, null);
    public static FarazSmsInboxResult Fail(string code, string message) => new(false, Array.Empty<FarazSmsInboxMessage>(), null, code, message);
}

public sealed record FarazSmsInboxMessage(string? Mobile, string? Text, string? LineNumber, DateTimeOffset? ReceivedAt);
