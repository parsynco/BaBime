using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Babimeh.Application.Identity;
using Babimeh.Application.Inquiries;
using Babimeh.Domain.Inquiries;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Babimeh.Infrastructure.Inquiries;

namespace Babimeh.Api.IntegrationTests;

public sealed class VerificationResilienceTests
{
    [Fact]
    public async Task TransientFailureIsRetriedAndRecovers()
    {
        var identity = new ScriptedAdapter(VerificationServiceKind.Identity)
        {
            TransientFailuresBeforeSuccess = 1,
        };

        using var host = new ResilienceHost(
            new Dictionary<string, string?>
            {
                ["Verification:Resilience:MaxAttempts"] = "2",
                ["Verification:Resilience:RetryBaseDelayMilliseconds"] = "10",
            },
            identity);
        using var client = host.Client;

        var token = await host.SignInAsync("09121110001");
        var inquiry = await ResilienceHost.StartAndWaitAsync(token, client);

        Assert.Equal("approved", inquiry.Decision!.Outcome);
        Assert.Equal(2, identity.Calls);
        Assert.All(inquiry.Services!, s => Assert.NotEqual("unavailable", s.State));
    }

    [Fact]
    public async Task ProviderOutageOpensCircuitAndFailsFast()
    {
        var identity = new ScriptedAdapter(VerificationServiceKind.Identity) { AlwaysThrow = true };

        using var host = new ResilienceHost(
            new Dictionary<string, string?>
            {
                ["Verification:Resilience:MaxAttempts"] = "1",
                ["Verification:Resilience:CircuitMinimumSamples"] = "1",
                ["Verification:Resilience:CircuitOpenSeconds"] = "60",
            },
            identity);
        using var client = host.Client;

        var token = await host.SignInAsync("09121110002");
        var first = await ResilienceHost.StartAndWaitAsync(token, client);
        Assert.Equal("pendingprovider", first.Decision!.Outcome);
        Assert.Equal(1, identity.Calls);
        Assert.Contains(first.Services!, s => s.Kind == "identity" && s.State == "unavailable");

        //: provider.
        var second = await ResilienceHost.StartAndWaitAsync(token, client);
        Assert.Equal("pendingprovider", second.Decision!.Outcome);
        Assert.Equal(1, identity.Calls);
    }

    [Fact]
    public async Task DefinitiveNegativeAnswerDoesNotTripCircuit()
    {
        var identity = new ScriptedAdapter(VerificationServiceKind.Identity) { DefiniteFailures = int.MaxValue };

        using var host = new ResilienceHost(
            new Dictionary<string, string?>
            {
                ["Verification:Resilience:MaxAttempts"] = "1",
                ["Verification:Resilience:CircuitMinimumSamples"] = "1",
            },
            identity);
        using var client = host.Client;

        var token = await host.SignInAsync("09121110003");
        for (var i = 0; i < 3; i++)
        {
            var inquiry = await ResilienceHost.StartAndWaitAsync(token, client);
            Assert.Equal("rejected", inquiry.Decision!.Outcome);
        }

        Assert.Equal(3, identity.Calls);
    }

    [Fact]
    public async Task SlowProviderTimesOutAsTransient()
    {
        var options = new VerificationResilienceOptions { TimeoutSeconds = 1, MaxAttempts = 1 };
        var registry = new CircuitBreakerRegistry(options, TimeProvider.System);
        var invoker = new VerificationInvoker(
            registry,
            options,
            TimeProvider.System,
            NullLogger<VerificationInvoker>.Instance);
        var adapter = new ScriptedAdapter(VerificationServiceKind.Identity) { Delay = TimeSpan.FromSeconds(10) };

        var outcome = await invoker.InvokeAsync(
            adapter,
            new VerificationRequest(
                "demo-broker",
                Guid.NewGuid(),
                InquiryInput.Create("12ب345-67", "0012345679", "1990-05-12", "09120001111", "1234567890")));

        Assert.False(outcome.Succeeded);
        Assert.Equal(VerificationFailure.Transient, outcome.Failure);
        Assert.Equal("VERIFICATION_TIMEOUT", outcome.ErrorCode);
        Assert.Equal(1, adapter.Calls);
    }

    private sealed class ResilienceHost : IDisposable
    {
        private readonly CapturingSmsSender _sms = new();
        private readonly WebApplicationFactory<Program> _base;

        public ResilienceHost(Dictionary<string, string?> config, ScriptedAdapter identity)
        {
            var baseFactory = new BabimehWebApplicationFactory();
            _base = baseFactory;
            Factory = baseFactory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, configuration) =>
                    configuration.AddInMemoryCollection(config));
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<ISmsSender>();
                    services.AddSingleton<ISmsSender>(_sms);
                    services.RemoveAll<IVerificationAdapter>();
                    services.AddSingleton<IVerificationAdapter>(identity);
                    services.AddSingleton<IVerificationAdapter>(new ScriptedAdapter(VerificationServiceKind.PostalCode));
                    services.AddSingleton<IVerificationAdapter>(new ScriptedAdapter(VerificationServiceKind.InsuranceHistory));
                });
            });
        }

        public WebApplicationFactory<Program> Factory { get; }

        private HttpClient? _client;

        public HttpClient Client => _client ??=
            Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

        public async Task<string> SignInAsync(string phone)
        {
            var client = Client;
            await client.PostAsJsonAsync("/api/v1/auth/otp/request", new { tenantCode = "demo-broker", phoneNumber = phone });
            var verify = await client.PostAsJsonAsync("/api/v1/auth/otp/verify",
                new { tenantCode = "demo-broker", phoneNumber = phone, code = _sms.LastCode });
            verify.EnsureSuccessStatusCode();
            var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
            return payload?.Data?.AccessToken
                ?? throw new InvalidOperationException("OTP verify did not return an access token.");
        }

        public static async Task<InquiryData> StartAndWaitAsync(string token, HttpClient client)
        {
            using var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inquiries")
            {
                Content = JsonContent.Create(new
                {
                    plate = "12ب345-67",
                    ownerNationalId = "0012345679",
                    birthDate = "1990-05-12",
                    mobile = "09121110001",
                    postalCode = "1234567890",
                }),
            };
            create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var created = await client.SendAsync(create);
            Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
            var started = await created.Content.ReadFromJsonAsync<InquiryResponse>();

            for (var attempt = 0; attempt < 100; attempt++)
            {
                using var get = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/inquiries/{started!.Data!.Id}");
                get.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                var response = await client.SendAsync(get);
                var payload = await response.Content.ReadFromJsonAsync<InquiryResponse>();
                if (payload?.Data?.Status == "completed")
                {
                    return payload!.Data!;
                }

                await Task.Delay(100);
            }

            throw new TimeoutException("Inquiry did not complete in time.");
        }

        public void Dispose()
        {
            Factory.Dispose();
            _base.Dispose();
        }
    }

    private sealed class ScriptedAdapter(VerificationServiceKind kind) : IVerificationAdapter
    {
        private int _calls;

        public VerificationServiceKind Kind { get; } = kind;

        public int Calls => Volatile.Read(ref _calls);

        public int TransientFailuresBeforeSuccess { get; init; }

        public bool AlwaysThrow { get; init; }

        public int DefiniteFailures { get; init; }

        public TimeSpan Delay { get; init; }

        public async Task<VerificationOutcome> VerifyAsync(VerificationRequest request, CancellationToken cancellationToken = default)
        {
            var call = Interlocked.Increment(ref _calls);

            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            if (AlwaysThrow)
            {
                throw new HttpRequestException("provider unreachable");
            }

            if (call <= TransientFailuresBeforeSuccess)
            {
                return new VerificationOutcome(
                    false,
                    "scripted",
                    new Dictionary<string, string>(),
                    "INTEGRATION_TIMEOUT",
                    "timeout",
                    VerificationFailure.Transient);
            }

            if (DefiniteFailures > 0)
            {
                return new VerificationOutcome(
                    false,
                    "scripted",
                    new Dictionary<string, string>(),
                    "IDENTITY_NOT_FOUND",
                    "not found",
                    VerificationFailure.Definite);
            }

            return new VerificationOutcome(
                true,
                "scripted",
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["ownerMatch"] = "true",
                    ["hasClaims"] = "false",
                    ["noClaimDiscountPercent"] = "25",
                });
        }
    }

    private sealed class CapturingSmsSender : ISmsSender
    {
        public string? LastCode { get; private set; }

        public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }

    private sealed record InquiryResponse(InquiryData? Data);

    private sealed record InquiryData(Guid Id, string? Status, InquiryServiceData[]? Services, InquiryDecisionData? Decision);

    private sealed record InquiryServiceData(string? Kind, string? State, string? Error);

    private sealed record InquiryDecisionData(string? Outcome, bool CanContinueToQuotes, bool CanRetryLater);

    private sealed record AuthResponse(AuthData? Data);

    private sealed record AuthData(string? AccessToken);
}
