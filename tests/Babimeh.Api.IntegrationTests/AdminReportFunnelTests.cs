using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Babimeh.Application.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Babimeh.Api.IntegrationTests;

/// <summary>
/// FR-REP-003: → → → →
///.
/// </summary>
public sealed class AdminReportFunnelTests
{
    private const string Tenant = "demo-broker";
    private const string CustomerPhone = "09124440123";

    [Fact]
    public async Task ReportShowsFunnelCountsForIssuedOrder()
    {
        var sms = new CapturingSms();
        var baseFactory = new BabimehWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISmsSender>();
                services.AddSingleton<ISmsSender>(sms);
            }));

        using var customer = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var token = await SignInCustomerAsync(customer, sms);
        await PlaceIssuedOrderAsync(customer, token);

        using var staff = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true,
        });
        await LoginStaffAsync(staff, baseFactory.StaffOtp);

        var page = await staff.GetAsync("/admin/reports");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();

        Assert.Contains("قیف تبدیل", html, StringComparison.Ordinal);
        Assert.Equal(1, FunnelCount(html, "inquiries"));
        Assert.Equal(1, FunnelCount(html, "quoted"));
        Assert.Equal(1, FunnelCount(html, "ordered"));
        Assert.Equal(1, FunnelCount(html, "paid"));
        Assert.Equal(1, FunnelCount(html, "issued"));
    }

    private static int FunnelCount(string html, string step)
    {
        var match = Regex.Match(
            html,
            $"data-funnel-{step}>([0-9,]+)<",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"Funnel step '{step}' was not rendered.");
        return int.Parse(
            match.Groups[1].Value.Replace(",", string.Empty, StringComparison.Ordinal),
            System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<string> SignInCustomerAsync(HttpClient client, CapturingSms sms)
    {
        var request = await client.PostAsJsonAsync(
            "/api/v1/auth/otp/request",
            new { tenantCode = Tenant, phoneNumber = CustomerPhone });
        request.EnsureSuccessStatusCode();

        var verify = await client.PostAsJsonAsync(
            "/api/v1/auth/otp/verify",
            new { tenantCode = Tenant, phoneNumber = CustomerPhone, code = sms.LastCode });
        verify.EnsureSuccessStatusCode();

        var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
        return payload?.Data?.AccessToken ?? throw new InvalidOperationException("No access token.");
    }

    private static async Task PlaceIssuedOrderAsync(HttpClient client, string token)
    {
        var inquiryId = await StartInquiryAsync(client, token);

        var quotes = await SendAsync(client, HttpMethod.Post, $"/api/v1/inquiries/{inquiryId}/quotes", token, null);
        quotes.EnsureSuccessStatusCode();
        var quoteId = (await quotes.Content.ReadFromJsonAsync<QuoteSetResponse>())!.Data!.Quotes![0].Id;

        var accepted = await SendAsync(client, HttpMethod.Post, $"/api/v1/quotes/{quoteId}/accept", token, null);
        accepted.EnsureSuccessStatusCode();
        var orderId = (await accepted.Content.ReadFromJsonAsync<OrderResponse>())!.Data!.Id;

        var payment = await SendAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/orders/{orderId}/payments",
            token,
            null,
            idempotencyKey: "funnel-payment");
        payment.EnsureSuccessStatusCode();
        var authority = (await payment.Content.ReadFromJsonAsync<PaymentResponse>())!.Data!.Authority!;

        var callback = await client.PostAsJsonAsync(
            "/api/v1/payments/callback/mock",
            new { authority, status = "OK" });
        callback.EnsureSuccessStatusCode();
        var status = (await callback.Content.ReadFromJsonAsync<CallbackResponse>())!.Data!.OrderStatus;
        Assert.Equal("issued", status);
    }

    private static async Task<Guid> StartInquiryAsync(HttpClient client, string token)
    {
        var created = await SendAsync(client, HttpMethod.Post, "/api/v1/inquiries", token, new
        {
            plate = "12ب345-67",
            ownerNationalId = "0012345679",
            birthDate = "1990-05-12",
            mobile = CustomerPhone,
            postalCode = "1234567890",
        });
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var inquiryId = (await created.Content.ReadFromJsonAsync<InquiryResponse>())!.Data!.Id;

        for (var attempt = 0; attempt < 100; attempt++)
        {
            var current = await SendAsync(client, HttpMethod.Get, $"/api/v1/inquiries/{inquiryId}", token, null);
            var body = await current.Content.ReadFromJsonAsync<InquiryResponse>();
            if (body?.Data?.Status == "completed")
            {
                return inquiryId;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Inquiry did not complete in time.");
    }

    private static Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string token,
        object? body,
        string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (idempotencyKey is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(request);
    }

    private static async Task LoginStaffAsync(HttpClient client, CapturingStaffDeviceOtpService otp)
    {
        var loginPage = await client.GetAsync("/admin/login");
        var html = await loginPage.Content.ReadAsStringAsync();

        var response = await client.PostAsync(
            "/admin/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = "tenant@demo.local",
                ["Input.Password"] = "Tenant!23456",
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html),
            }));

        var body = await response.Content.ReadAsStringAsync();
        if (body.Contains("تأیید دستگاه جدید", StringComparison.Ordinal))
        {
            response = await client.PostAsync(
                "/admin/login/otp",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Code"] = otp.LastCode ?? string.Empty,
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(body),
                }));
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("ایمیل یا رمز عبور نادرست", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, "Antiforgery token was not rendered.");
        return match.Groups[1].Value;
    }

    private sealed class CapturingSms : ISmsSender
    {
        public string? LastCode { get; private set; }

        public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
        {
            LastCode = code;
            return Task.CompletedTask;
        }
    }

    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken);
    private sealed record InquiryResponse(InquiryData? Data);
    private sealed record InquiryData(Guid Id, string? Status);
    private sealed record QuoteSetResponse(QuoteSetData? Data);
    private sealed record QuoteSetData(QuoteData[]? Quotes);
    private sealed record QuoteData(Guid Id);
    private sealed record OrderResponse(OrderData? Data);
    private sealed record OrderData(Guid Id);
    private sealed record PaymentResponse(PaymentData? Data);
    private sealed record PaymentData(string? Authority);
    private sealed record CallbackResponse(CallbackData? Data);
    private sealed record CallbackData(string? OrderStatus);
}
