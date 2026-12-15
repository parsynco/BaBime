using System.Net;
using System.Net.Http.Json;
using InsuHub.Application.Billing;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuHub.Api.IntegrationTests;

public sealed class P2DeepGapClosureTests
{
    [Fact]
    public async Task InsurerStatusSyncPersistsMatchedPolicy()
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
                "شرکت الف",
                "P-SYNC-100",
                null,
                "third-party",
                new DateOnly(2026, 1, 1),
                new DateOnly(2027, 1, 1),
                DateTimeOffset.UtcNow,
                IssueMode.Auto,
                "12ب34567",
                "0012345678",
                5_000_000));
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        var response = await client.GetAsync(
            "/api/v1/admin/insurer-status/query?tenantCode=demo-broker&insurerCode=company-a&policyNumber=P-SYNC-100");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains(policyId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        // Stub returns unknown, so local policy must not be overwritten.
        Assert.Contains("\"synced\":false", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"insurerStatus\":null", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MaintenanceExportEncryptedReturnsSignedDownloadLink()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        var response = await client.GetAsync("/api/v1/admin/maintenance/export/demo-broker?encrypted=true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ExportResponse>();
        Assert.NotNull(payload);
        Assert.True(payload!.Encrypted);
        Assert.False(string.IsNullOrWhiteSpace(payload.DownloadUrl));
        Assert.False(string.IsNullOrWhiteSpace(payload.ContentBase64));
        Assert.NotEqual(Guid.Empty, payload.ExportId);

        var download = await client.GetAsync(payload.DownloadUrl);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/octet-stream", download.Content.Headers.ContentType?.MediaType);
        var bytes = await download.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(bytes);

        // Tampered token must not leak the export.
        var tampered = payload.DownloadUrl + "tampered";
        var bad = await client.GetAsync(tampered);
        Assert.Equal(HttpStatusCode.NotFound, bad.StatusCode);
    }

    [Fact]
    public async Task RefundApproveRejectUnknownRequestReturnsNotFound()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        var missing = Guid.NewGuid();
        var approve = await client.PostAsJsonAsync($"/api/v1/admin/refunds/{missing}/approve", new { });
        Assert.Equal(HttpStatusCode.NotFound, approve.StatusCode);

        var reject = await client.PostAsJsonAsync($"/api/v1/admin/refunds/{missing}/reject", new { reason = "test" });
        Assert.Equal(HttpStatusCode.NotFound, reject.StatusCode);
    }

    [Fact]
    public async Task CorrectiveInvoiceRequiresExistingRefundRequest()
    {
        using var factory = new InsuHubWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });
        await LoginStaffAsync(client, factory.StaffOtp, "admin@insuhub.local", "Admin!23456");

        // Create a paid subscription invoice directly in the store.
        Guid invoiceId;
        using (var scope = factory.Services.CreateScope())
        {
            var plans = scope.ServiceProvider.GetRequiredService<ISubscriptionPlanStore>();
            var plan = SubscriptionPlan.Create("test-plan", "Test Plan", 1_000_000, 10_000_000, 10, 100, 10, 10, "core", isActive: true, createdAt: DateTimeOffset.UtcNow);
            await plans.AddAsync(plan);
            var totals = SubscriptionInvoiceCalculator.Calculate(plan, BillingPeriods.Monthly, 9);
            var invoice = SubscriptionInvoice.Issue(999, "demo-broker", plan, BillingPeriods.Monthly, DateOnly.FromDateTime(DateTime.UtcNow), totals, 9, DateTimeOffset.UtcNow);
            invoice.MarkPaid(DateTimeOffset.UtcNow);
            var store = scope.ServiceProvider.GetRequiredService<IInvoiceStore>();
            await store.AddAsync(invoice);
            invoiceId = invoice.Id;
        }

        var response = await client.PostAsJsonAsync("/api/v1/admin/refunds/corrective-invoice", new
        {
            tenantCode = "demo-broker",
            originalInvoiceId = invoiceId,
            reason = "test corrective",
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("REFUND_REQUEST_NOT_FOUND", body, StringComparison.Ordinal);
    }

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

    private sealed record ExportResponse(string? TenantCode, DateTimeOffset ExportedAt, DateTimeOffset ExpiresAt, bool Encrypted, string? FileName, Guid ExportId, string? DownloadUrl, string? ContentBase64);
}
