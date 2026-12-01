namespace Babimeh.Application.Identity;

public sealed record OtpRequestCommand(string TenantCode, string PhoneNumber, string Purpose = "customer_login");

public sealed record OtpVerifyCommand(string TenantCode, string PhoneNumber, string Code, string Purpose = "customer_login");

public sealed record CustomerAuthResult(
    Guid UserId,
    string TenantCode,
    string PhoneNumber,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt);

public sealed record CustomerSessionResult(
    CustomerAuthResult? Auth,
    string? RefreshToken,
    DateTimeOffset? RefreshTokenExpiresAt,
    string? ErrorCode,
    string? ErrorMessage)
{
    public bool Succeeded => Auth is not null && ErrorCode is null;

    public static CustomerSessionResult Fail(string code, string message) =>
        new(null, null, null, code, message);

    public static CustomerSessionResult Ok(CustomerAuthResult auth, string refreshToken, DateTimeOffset refreshExpiresAt) =>
        new(auth, refreshToken, refreshExpiresAt, null, null);
}

public sealed record OtpRequestResult(bool Succeeded, string? ErrorCode, string? ErrorMessage, DateTimeOffset? ExpiresAt)
{
    public static OtpRequestResult Ok(DateTimeOffset expiresAt) => new(true, null, null, expiresAt);
    public static OtpRequestResult Fail(string code, string message) => new(false, code, message, null);
}

public interface ISmsSender
{
    Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Free-form text message (policy issuance notification). Default implementation for test/legacy senders
    /// calls the same OTP path with the message text.
    /// </summary>
    Task SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default) =>
        SendOtpAsync(phoneNumber, message, cancellationToken);
}

public interface ICustomerOtpService
{
    Task<OtpRequestResult> RequestAsync(OtpRequestCommand command, CancellationToken cancellationToken = default);
    Task<CustomerSessionResult> VerifyAsync(OtpVerifyCommand command, CancellationToken cancellationToken = default);
    Task<CustomerSessionResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);
    Task RevokeRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default);
}
