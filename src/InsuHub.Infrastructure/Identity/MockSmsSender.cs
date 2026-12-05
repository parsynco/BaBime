using InsuHub.Application.Identity;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.Identity;

public sealed partial class MockSmsSender(ILogger<MockSmsSender> logger) : ISmsSender
{
    public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
    {
        LogOtp(logger, phoneNumber, code);
        return Task.CompletedTask;
    }

    public Task SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        LogMessage(logger, phoneNumber, message);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "Mock OTP for {PhoneNumber}: {Code}")]
    private static partial void LogOtp(ILogger logger, string phoneNumber, string code);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Mock SMS to {PhoneNumber}: {Message}")]
    private static partial void LogMessage(ILogger logger, string phoneNumber, string message);
}
