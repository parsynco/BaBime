using System.Net;
using System.Net.Http.Json;
using System.Text;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using InsuHub.Infrastructure.Policies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuHub.Api.IntegrationTests;

public sealed class P2MoreTests
{
    [Fact]
    public async Task HttpInsurerAdapterReturnsRealStatus()
    {
        var policyNumber = "P-HTTP-200";
        var handler = new FakeHandler((request, _) =>
        {
            var uri = request.RequestUri!.ToString();
            Assert.Contains("/policy-status", uri, StringComparison.OrdinalIgnoreCase);
            return Task.FromResult(Json(
                HttpStatusCode.OK,
                "{\"success\":true,\"data\":{\"policyNumber\":\"" + policyNumber + "\",\"status\":\"active\",\"checkedAt\":\"2026-12-15T10:00:00Z\"}}"));
        });
        var adapter = new HttpInsurerPolicyStatusSync(
            new StubFactory(handler),
            new InsurerStatusOptions { Enabled = true, BaseUrl = "https://insurer.example.test", ApiKey = "secret" },
            TimeProvider.System);

        var result = await adapter.QueryAsync("company-a", policyNumber);

        Assert.NotNull(result);
        Assert.Equal("active", result!.Status);
        Assert.Equal(policyNumber, result.PolicyNumber);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero), result.LastCheckedAt);
    }

    [Fact]
    public async Task HttpInsurerAdapterUnknownOnServerError()
    {
        var adapter = new HttpInsurerPolicyStatusSync(
            new StubFactory(new FakeHandler((_, _) => Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, "{}")))),
            new InsurerStatusOptions { Enabled = true, BaseUrl = "https://insurer.example.test" },
            TimeProvider.System);

        var result = await adapter.QueryAsync("company-a", "P-HTTP-503");
        Assert.NotNull(result);
        Assert.Equal("unknown", result!.Status);
    }

    [Fact]
    public async Task HttpInsurerAdapterNullOnNotFound()
    {
        var adapter = new HttpInsurerPolicyStatusSync(
            new StubFactory(new FakeHandler((_, _) => Task.FromResult(Json(HttpStatusCode.NotFound, "{}")))),
            new InsurerStatusOptions { Enabled = true, BaseUrl = "https://insurer.example.test" },
            TimeProvider.System);

        var result = await adapter.QueryAsync("company-a", "P-HTTP-404");
        Assert.Null(result);
    }

    [Fact]
    public async Task ReprocessRebuildOnlyByPolicyIdWorks()
    {
        using var factory = new InsuHubWebApplicationFactory();
        var policyId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var policies = scope.ServiceProvider.GetRequiredService<IPolicyStore>();
            await policies.AddAsync(new Policy(
                policyId,
                "demo-broker",
                Guid.NewGuid().ToString(),
                Guid.NewGuid(),
                "company-a",
                "Company A",
                "P-REBUILD-1",
                null,
                "third-party",
                new DateOnly(2026, 1, 1),
                new DateOnly(2027, 1, 1),
                DateTimeOffset.UtcNow,
                IssueMode.Auto,
                "12B34567",
                "0012345678",
                5_000_000));
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true, HandleCookies = true });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        var response = await client.PostAsJsonAsync("/api/v1/admin/maintenance/reprocess", new
        {
            tenantCode = "demo-broker",
            policyId,
            rebuildDocument = true,
            reason = "test rebuild",
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"documentRebuilt\":\"rebuilt\"", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(policyId.ToString(), body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SettlementReportFlagsDiscrepancies()
    {
        // Real HTTP adapter behavior is covered above; here we test the settlement report endpoint.
        var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true, HandleCookies = true });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        using (var scope = factory.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderStore>();
            var payments = scope.ServiceProvider.GetRequiredService<IPaymentStore>();

            var orderId = "ORD-SETTLE-1";
            var order = new Order(orderId, 9001, "demo-broker", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "company-a", "Company A", 1_000_000, DateTimeOffset.UtcNow);
            await orders.AddAsync(order);

            // Verified payment with MOCK authority -> gateway reports Paid.
            var pay1 = new Payment(Guid.NewGuid(), "demo-broker", orderId, "mock", 1_000_000, "key-settle-1", DateTimeOffset.UtcNow);
            pay1.MarkRedirected("MOCK-" + pay1.Id.ToString("N"));
            await payments.AddAsync(pay1);
            // Verify via store save
            pay1.MarkVerified("MOCKREF-" + pay1.Id.ToString("N"), 1_000_000, DateTimeOffset.UtcNow);
            await payments.SaveAsync(pay1);

            // Orphan payment (no order)
            var orphan = new Payment(Guid.NewGuid(), "demo-broker", "ORD-MISSING", "mock", 500_000, "key-settle-2", DateTimeOffset.UtcNow);
            orphan.MarkRedirected("MOCK-" + orphan.Id.ToString("N"));
            await payments.AddAsync(orphan);
            orphan.MarkVerified("MOCKREF-" + orphan.Id.ToString("N"), 500_000, DateTimeOffset.UtcNow);
            await payments.SaveAsync(orphan);

            // Amount mismatch: payment amount != order total
            var order2Id = "ORD-SETTLE-2";
            var order2 = new Order(order2Id, 9002, "demo-broker", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "company-a", "Company A", 2_000_000, DateTimeOffset.UtcNow);
            await orders.AddAsync(order2);
            var pay2 = new Payment(Guid.NewGuid(), "demo-broker", order2Id, "mock", 1_500_000, "key-settle-3", DateTimeOffset.UtcNow);
            pay2.MarkRedirected("MOCK-" + pay2.Id.ToString("N"));
            await payments.AddAsync(pay2);
            pay2.MarkVerified("MOCKREF-" + pay2.Id.ToString("N"), 1_500_000, DateTimeOffset.UtcNow);
            await payments.SaveAsync(pay2);

            // Redirected payment that never reached callback: reconciliation will try gateway status.
            // Mock gateway returns Paid for MOCK- authority, so it becomes verified during reconcile.
            var stuck = new Payment(Guid.NewGuid(), "demo-broker", orderId, "mock", 1_000_000, "key-settle-4", DateTimeOffset.UtcNow);
            stuck.MarkRedirected("MOCK-" + stuck.Id.ToString("N"));
            await payments.AddAsync(stuck);
        }

        var report = await client.GetAsync("/api/v1/admin/settlement/report?tenantCode=demo-broker");
        if (report.StatusCode != HttpStatusCode.OK) { var err = await report.Content.ReadAsStringAsync(); Assert.Fail("Settlement failed: " + err); }
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
        var body = await report.Content.ReadAsStringAsync();
        Assert.Contains("amount_mismatch", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("payment_without_order", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORD-MISSING", body, StringComparison.Ordinal);
        Assert.Contains("gateway", body, StringComparison.OrdinalIgnoreCase);
        factory.Dispose();
    }

    [Fact]
    public async Task InsurerStatusSyncViaHttpAdapterPersistsCancelled()
    {
        var policyNumber = "P-CANCEL-1";
        var policyId = Guid.NewGuid();

        var handler = new FakeHandler((_, _) => Task.FromResult(Json(
            HttpStatusCode.OK,
            "{\"success\":true,\"data\":{\"policyNumber\":\"" + policyNumber + "\",\"status\":\"cancelled\",\"checkedAt\":\"2026-12-15T11:00:00Z\"}}")));

        var factory = new InsuHubWebApplicationFactory();
        using var appFactory = factory.WithWebHostBuilder(b => b.ConfigureServices(services =>
        {
            services.RemoveAll<IInsurerPolicyStatusSync>();
            services.AddScoped<IInsurerPolicyStatusSync>(_ => new HttpInsurerPolicyStatusSync(
                new StubFactory(handler),
                new InsurerStatusOptions { Enabled = true, BaseUrl = "https://insurer.example.test" },
                TimeProvider.System));
        }));

        using (var scope = appFactory.Services.CreateScope())
        {
            var policies = scope.ServiceProvider.GetRequiredService<IPolicyStore>();
            await policies.AddAsync(new Policy(
                policyId,
                "demo-broker",
                Guid.NewGuid().ToString(),
                Guid.NewGuid(),
                "company-a",
                "Company A",
                policyNumber,
                null,
                "third-party",
                new DateOnly(2026, 1, 1),
                new DateOnly(2027, 1, 1),
                DateTimeOffset.UtcNow,
                IssueMode.Auto,
                "12B34567",
                "0012345678",
                5_000_000));
        }

        using var client = appFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true, HandleCookies = true });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        var response = await client.GetAsync("/api/v1/admin/insurer-status/query?tenantCode=demo-broker&insurerCode=company-a&policyNumber=" + policyNumber);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"synced\":true", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cancelled", body, StringComparison.OrdinalIgnoreCase);

        using (var scope = appFactory.Services.CreateScope())
        {
            var policies = scope.ServiceProvider.GetRequiredService<IPolicyStore>();
            var saved = await policies.FindAsync("demo-broker", policyId);
            Assert.NotNull(saved);
            Assert.Equal("cancelled", saved!.InsurerStatus);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    private static async Task LoginStaffAsync(HttpClient client, CapturingStaffDeviceOtpService otp, string email, string password)
    {
        var loginPage = await client.GetAsync("/admin/login");
        var html = await loginPage.Content.ReadAsStringAsync();
        var token = ExtractAntiforgeryToken(html);
        var response = await client.PostAsync(
            "/admin/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = token,
            }));
        var body = await response.Content.ReadAsStringAsync();
        if (response.RequestMessage?.RequestUri?.AbsolutePath.Contains("/admin/login/otp", StringComparison.OrdinalIgnoreCase) == true
            || body.Contains("تأیید دستگاه جدید", StringComparison.Ordinal))
        {
            var otpToken = ExtractAntiforgeryToken(body);
            await client.PostAsync(
                "/admin/login/otp",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = otpToken,
                }));
        }
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        Assert.True(match.Success, "Antiforgery token was not rendered.");
        return match.Groups[1].Value;
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            responder(request, cancellationToken);
    }
}
