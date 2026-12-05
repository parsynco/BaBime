using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using InsuHub.Application.Identity;
using InsuHub.Application.Orders;
using InsuHub.Application.Policies;
using InsuHub.Domain.Orders;
using InsuHub.Infrastructure.Orders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuHub.Api.IntegrationTests;

/// <summary> S7 API (FR-EXP-001..012).</summary>
public sealed class ExpertQueueApiTests
{
    private const string Tenant = "demo-broker";
    private static readonly string[] InsurerCodes = ["asia", "iran", "alborz", "sina"];

    [Fact]
    public async Task QueueListsReviewCasesWithMaskedData()
    {
        using var host = new ExpertHost();
        await host.SignInStaffAsync();
        var customerToken = await host.SignInCustomerAsync("09125660001");
        var (orderId, _) = await host.PaidOrderAsync(customerToken, "09125660001");

        var response = await host.GetAsync("/api/v1/expert/queue");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var queue = (await response.Content.ReadFromJsonAsync<QueueResponse>())!;
        var item = Assert.Single(queue.Data!, i => i.OrderId == orderId);
        Assert.Equal("pending_review", item.Status);
        Assert.Equal("ISSUER_DOWN", item.ReviewReasonCode);
        Assert.Equal("۱۲ب۳۴۵-۶۷", item.VehiclePlateDisplay);
        Assert.Equal("001*****79", item.MaskedNationalId);
        Assert.Null(item.AssignedExpertName);
        Assert.Null(item.PolicyNumber);
        Assert.True(item.Version > 0);
        Assert.Equal(1, queue.Summary!.PendingReview);

        //.
        var byPlate = await host.GetAsync("/api/v1/expert/queue?search=12ب345-67");
        var plateQueue = (await byPlate.Content.ReadFromJsonAsync<QueueResponse>())!;
        Assert.Contains(plateQueue.Data!, i => i.OrderId == orderId);

        var empty = await host.GetAsync("/api/v1/expert/queue?status=issued");
        Assert.Empty((await empty.Content.ReadFromJsonAsync<QueueResponse>())!.Data!);
    }

    [Fact]
    public async Task CaseDetailShowsVerdictServicesAndEvents()
    {
        using var host = new ExpertHost();
        await host.SignInStaffAsync();
        var customerToken = await host.SignInCustomerAsync("09125660002");
        var (orderId, _) = await host.PaidOrderAsync(customerToken, "09125660002");

        var response = await host.GetAsync($"/api/v1/expert/cases/{orderId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var detail = (await response.Content.ReadFromJsonAsync<CaseResponse>())!.Data!;
        Assert.True(detail.CanIssue);
        Assert.Equal("approved", detail.Decision);
        Assert.Equal("0912*****02", detail.CustomerPhoneMasked);
        Assert.Contains(detail.Verification!, s => s.Service == "identity" && s.Status == "success");
        Assert.Contains(detail.Events!, e => e.Type == "order.pending_review");
        Assert.Contains("DOCUMENTS_MISMATCH", detail.ReasonCodes!);

        var missing = await host.GetAsync($"/api/v1/expert/cases/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task AssignThenApproveWithManualPolicyNumberIssuesPolicy()
    {
        using var host = new ExpertHost();
        await host.SignInStaffAsync();
        var customerToken = await host.SignInCustomerAsync("09125660003");
        var (orderId, _) = await host.PaidOrderAsync(customerToken, "09125660003");

        var queue = (await (await host.GetAsync("/api/v1/expert/queue"))
            .Content.ReadFromJsonAsync<QueueResponse>())!.Data!;
        var version = queue.First(i => i.OrderId == orderId).Version;

        var assign = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/assign",
            new { expectedVersion = version });
        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);
        var afterAssign = (await assign.Content.ReadFromJsonAsync<ActionResponse>())!.Data!;
        Assert.True(afterAssign.Version > version);

        var approve = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/approve",
            new
            {
                expectedVersion = afterAssign.Version,
                policyNumber = "MAN-EXP-0001",
                trackingCode = "TRK-EXP-1",
                note = "مدارک با استعلام مطابقت دارد.",
            });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
        var issued = (await approve.Content.ReadFromJsonAsync<ActionResponse>())!.Data!;
        Assert.Equal("MAN-EXP-0001", issued.PolicyNumber);

        //.
        var policyResponse = await host.GetCustomerAsync(customerToken, "/api/v1/me/policies");
        var policies = (await policyResponse.Content.ReadFromJsonAsync<PolicyListResponse>())!.Data!;
        var policy = Assert.Single(policies);
        Assert.Equal("MAN-EXP-0001", policy.PolicyNumber);
        Assert.Equal("manual", policy.IssueMode);
        var download = await host.GetCustomerAsync(customerToken, policy.DocumentUrl!);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);

        var detail = (await (await host.GetAsync($"/api/v1/expert/cases/{orderId}"))
            .Content.ReadFromJsonAsync<CaseResponse>())!.Data!;
        Assert.Equal("issued", detail.Item.Status);
        Assert.Equal("MAN-EXP-0001", detail.Item.PolicyNumber);

        //.
        var secondCustomer = await host.SignInCustomerAsync("09125660004");
        var (secondOrderId, _) = await host.PaidOrderAsync(secondCustomer, "09125660004");
        var conflict = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{secondOrderId}/approve",
            new { expectedVersion = await host.VersionOfAsync(secondOrderId), policyNumber = "MAN-EXP-0001" });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("POLICY_NUMBER_TAKEN", (await conflict.Content.ReadFromJsonAsync<ActionResponse>())!.Error!.Code);
    }

    [Fact]
    public async Task RequestDocumentsThenRejectChangesStatusAndRecordsReason()
    {
        using var host = new ExpertHost();
        await host.SignInStaffAsync();
        var customerToken = await host.SignInCustomerAsync("09125660005");
        var (orderId, _) = await host.PaidOrderAsync(customerToken, "09125660005");
        var version = await host.VersionOfAsync(orderId);

        var documents = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/documents",
            new { expectedVersion = version, reasonCode = "DOCUMENTS_MISMATCH", note = "کارت خودرو ناخواناست." });
        Assert.Equal(HttpStatusCode.OK, documents.StatusCode);
        var afterDocuments = (await documents.Content.ReadFromJsonAsync<ActionResponse>())!.Data!.Version!.Value;

        var invalid = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/reject",
            new { expectedVersion = afterDocuments, reasonCode = "WHATEVER" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var reject = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/reject",
            new { expectedVersion = afterDocuments, reasonCode = "VEHICLE_MISMATCH", note = "پلاک با سند نمی‌خواند." });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        var detail = (await (await host.GetAsync($"/api/v1/expert/cases/{orderId}"))
            .Content.ReadFromJsonAsync<CaseResponse>())!.Data!;
        Assert.Equal("rejected", detail.Item.Status);
        Assert.Equal("VEHICLE_MISMATCH", detail.Item.RejectionReasonCode);
        Assert.False(detail.CanIssue);

        //.
        var again = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/approve",
            new { expectedVersion = detail.Item.Version });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("ORDER_STATE_INVALID", (await again.Content.ReadFromJsonAsync<ActionResponse>())!.Error!.Code);
    }

    [Fact]
    public async Task RejectingPaidCaseRefundsPaymentBeforeClosing()
    {
        using var host = new ExpertHost();
        await host.SignInStaffAsync();
        var customerToken = await host.SignInCustomerAsync("09125660008");
        var (orderId, _) = await host.PaidOrderAsync(customerToken, "09125660008");
        var version = await host.VersionOfAsync(orderId);

        var reject = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/reject",
            new { expectedVersion = version, reasonCode = "POLICY_NOT_ISSUABLE", note = "شرکت بیمه صدور را نپذیرفت." });
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);

        // Refunded (FR-PAY-004).
        var payment = Assert.Single(await host.PaymentsOfAsync(orderId));
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.False(string.IsNullOrWhiteSpace(payment.RefundReferenceId));
        Assert.NotNull(payment.RefundedAt);

        var detail = (await (await host.GetAsync($"/api/v1/expert/cases/{orderId}"))
            .Content.ReadFromJsonAsync<CaseResponse>())!.Data!;
        Assert.Equal("rejected", detail.Item.Status);
    }

    [Fact]
    public async Task RefundFailureKeepsCaseInReviewForRetry()
    {
        using var host = new ExpertHost(failRefund: true);
        await host.SignInStaffAsync();
        var customerToken = await host.SignInCustomerAsync("09125660009");
        var (orderId, _) = await host.PaidOrderAsync(customerToken, "09125660009");
        var version = await host.VersionOfAsync(orderId);

        var reject = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/reject",
            new { expectedVersion = version, reasonCode = "POLICY_NOT_ISSUABLE" });
        Assert.Equal(HttpStatusCode.Conflict, reject.StatusCode);
        var error = (await reject.Content.ReadFromJsonAsync<ActionResponse>())!.Error!;
        Assert.Equal("PAYMENT_REFUND_FAILED", error.Code);

        // Verified.
        var detail = (await (await host.GetAsync($"/api/v1/expert/cases/{orderId}"))
            .Content.ReadFromJsonAsync<CaseResponse>())!.Data!;
        Assert.Equal("pending_review", detail.Item.Status);
        Assert.Equal(version, detail.Item.Version);
        Assert.Equal(PaymentStatus.Verified, Assert.Single(await host.PaymentsOfAsync(orderId)).Status);
    }

    [Fact]
    public async Task StaleVersionIsRejectedWithConflict()
    {
        using var host = new ExpertHost();
        await host.SignInStaffAsync();
        var customerToken = await host.SignInCustomerAsync("09125660006");
        var (orderId, _) = await host.PaidOrderAsync(customerToken, "09125660006");
        var version = await host.VersionOfAsync(orderId);

        var stale = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/assign",
            new { expectedVersion = version - 1 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var error = (await stale.Content.ReadFromJsonAsync<ActionResponse>())!.Error!;
        Assert.Equal("ORDER_VERSION_CONFLICT", error.Code);

        //.
        var ok = await host.PostJsonAsync(
            $"/api/v1/expert/cases/{orderId}/assign",
            new { expectedVersion = version });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task ExpertEndpointsRequireStaffTenantSession()
    {
        using var host = new ExpertHost();
        var customerToken = await host.SignInCustomerAsync("09125660007");

        using var anonymous = host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/expert/queue")).StatusCode);

        var customerRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/expert/queue");
        customerRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        using var bare = host.CreateClient();
        // API staff.
        Assert.Equal(HttpStatusCode.Unauthorized, (await bare.SendAsync(customerRequest)).StatusCode);

        // platform_admin tenant (tenant).
        await host.SignInStaffAsync(email: "admin@insuhub.local", password: "Admin!23456");
        var platform = await host.GetAsync("/api/v1/expert/queue");
        Assert.Equal(HttpStatusCode.Forbidden, platform.StatusCode);
        Assert.Equal(
            "TENANT_REQUIRED",
            (await platform.Content.ReadFromJsonAsync<ActionResponse>())?.Error?.Code);
    }

    private sealed class ExpertHost : IDisposable
    {
        private readonly CapturingSms _sms = new();
        private readonly InsuHubWebApplicationFactory _factory;
        private readonly WebApplicationFactory<Program> _base;
        private readonly HttpClient _staff;

        public ExpertHost(bool failRefund = false)
        {
            _factory = new InsuHubWebApplicationFactory();
            _base = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<ISmsSender>();
                    services.AddSingleton<ISmsSender>(_sms);
                    services.RemoveAll<IPolicyIssuer>();
                    foreach (var company in InsurerCodes)
                    {
                        services.AddSingleton<IPolicyIssuer>(new FailingIssuer(company));
                    }

                    if (failRefund)
                    {
                        services.RemoveAll<IPaymentGateway>();
                        services.AddSingleton<IPaymentGateway, FailingRefundGateway>();
                    }
                });
            });

            _staff = _base.CreateClient(new WebApplicationFactoryClientOptions
            {
                HandleCookies = true,
                AllowAutoRedirect = true,
            });
        }

        public HttpClient CreateClient() => _base.CreateClient();

        public async Task SignInStaffAsync(
            string email = "tenant@demo.local",
            string password = "Tenant!23456")
        {
            var loginPage = await _staff.GetAsync("/admin/login");
            var html = await loginPage.Content.ReadAsStringAsync();
            var token = ExtractAntiforgeryToken(html);

            var response = await _staff.PostAsync(
                "/admin/login",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Input.Email"] = email,
                    ["Input.Password"] = password,
                    ["Input.RememberMe"] = "false",
                    ["__RequestVerificationToken"] = token,
                }));

            var body = await response.Content.ReadAsStringAsync();
            if (body.Contains("تأیید دستگاه جدید", StringComparison.Ordinal))
            {
                var otpToken = ExtractAntiforgeryToken(body);
                response = await _staff.PostAsync(
                    "/admin/login/otp",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["Input.Code"] = _factory.StaffOtp.LastCode ?? string.Empty,
                        ["__RequestVerificationToken"] = otpToken,
                    }));
            }

            response.EnsureSuccessStatusCode();
        }

        public async Task<string> SignInCustomerAsync(string phone)
        {
            using var client = CreateClient();
            await client.PostAsJsonAsync("/api/v1/auth/otp/request", new { tenantCode = Tenant, phoneNumber = phone });
            var verify = await client.PostAsJsonAsync(
                "/api/v1/auth/otp/verify",
                new { tenantCode = Tenant, phoneNumber = phone, code = _sms.LastCode });
            verify.EnsureSuccessStatusCode();
            return (await verify.Content.ReadFromJsonAsync<AuthResponse>())!.Data!.AccessToken!;
        }

        public async Task<(string OrderId, string? Authority)> PaidOrderAsync(string token, string phone)
        {
            using var client = CreateClient();
            var inquiryId = await StartInquiryAsync(client, token, phone);
            var quoteResponse = await SendAsync(client, HttpMethod.Post, token, $"/api/v1/inquiries/{inquiryId}/quotes");
            quoteResponse.EnsureSuccessStatusCode();
            var quotes = (await quoteResponse.Content.ReadFromJsonAsync<QuoteSetResponse>())!.Data!.Quotes!;

            var accept = await SendAsync(client, HttpMethod.Post, token, $"/api/v1/quotes/{quotes[0].Id}/accept");
            accept.EnsureSuccessStatusCode();
            var order = (await accept.Content.ReadFromJsonAsync<OrderResponse>())!.Data!;

            var paymentRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/orders/{order.Id}/payments");
            paymentRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            paymentRequest.Headers.TryAddWithoutValidation("Idempotency-Key", $"expert-{Guid.NewGuid():N}");
            var paymentResponse = await client.SendAsync(paymentRequest);
            paymentResponse.EnsureSuccessStatusCode();
            var payment = (await paymentResponse.Content.ReadFromJsonAsync<PaymentResponse>())!.Data!;

            var callback = await client.PostAsJsonAsync(
                "/api/v1/payments/callback/mock",
                new { authority = payment.Authority, status = "OK" });
            callback.EnsureSuccessStatusCode();

            return (order.Id, payment.Authority);
        }

        public Task<HttpResponseMessage> GetAsync(string path) => _staff.GetAsync(path);

        public Task<HttpResponseMessage> PostJsonAsync(string path, object body) =>
            _staff.PostAsJsonAsync(path, body);

        public async Task<HttpResponseMessage> GetCustomerAsync(string token, string path)
        {
            using var client = CreateClient();
            return await SendAsync(client, HttpMethod.Get, token, path);
        }

        public Task<IReadOnlyList<Payment>> PaymentsOfAsync(string orderId) =>
            _base.Services.GetRequiredService<IPaymentStore>().ListForOrderAsync(Tenant, orderId);

        public async Task<int> VersionOfAsync(string orderId)
        {
            var detail = await (await GetAsync($"/api/v1/expert/cases/{orderId}"))
                .Content.ReadFromJsonAsync<CaseResponse>();
            return detail!.Data!.Item.Version;
        }

        private static async Task<Guid> StartInquiryAsync(HttpClient client, string token, string phone)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/inquiries")
            {
                Content = JsonContent.Create(new
                {
                    plate = "12ب345-67",
                    ownerNationalId = "0012345679",
                    birthDate = "1990-05-12",
                    mobile = phone,
                    postalCode = "1234567890",
                }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var created = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
            var id = (await created.Content.ReadFromJsonAsync<InquiryResponse>())!.Data!.Id;

            for (var attempt = 0; attempt < 100; attempt++)
            {
                var current = await SendAsync(client, HttpMethod.Get, token, $"/api/v1/inquiries/{id}");
                if ((await current.Content.ReadFromJsonAsync<InquiryResponse>())?.Data?.Status == "completed")
                {
                    return id;
                }

                await Task.Delay(100);
            }

            throw new TimeoutException("Inquiry did not complete in time.");
        }

        private static Task<HttpResponseMessage> SendAsync(
            HttpClient client,
            HttpMethod method,
            string token,
            string path)
        {
            var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client.SendAsync(request);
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

        public void Dispose()
        {
            _staff.Dispose();
            _base.Dispose();
        }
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

    private sealed class FailingIssuer(string companyCode) : IPolicyIssuer
    {
        public string CompanyCode => companyCode;

        public Task<PolicyIssuanceResult> IssueAsync(
            PolicyIssuanceRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(PolicyIssuanceResult.Fail("ISSUER_DOWN", "شرکت بیمه پاسخ نداد."));
    }

    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken);
    private sealed record InquiryResponse(InquiryData? Data);
    private sealed record InquiryData(Guid Id, string? Status);
    private sealed record QuoteSetResponse(QuoteSetData? Data);
    private sealed record QuoteSetData(QuoteData[]? Quotes);
    private sealed record QuoteData(Guid Id);
    private sealed record OrderResponse(OrderData? Data);
    private sealed record OrderData(string Id);
    private sealed record PaymentResponse(PaymentData? Data);
    private sealed record PaymentData(string OrderId, string? Authority);
    private sealed record PolicyListResponse(PolicyData[]? Data);

    private sealed record PolicyData(
        Guid Id,
        string? PolicyNumber,
        string? IssueMode,
        string? DocumentUrl);

    private sealed record QueueResponse(ItemData[]? Data, SummaryData? Summary);

    private sealed record SummaryData(int PendingReview, int PendingDocuments, int IssuedToday, int Overdue);

    private sealed record ItemData(
        string OrderId,
        long OrderNo,
        string? Status,
        string? VehiclePlateDisplay,
        string? MaskedNationalId,
        string? ReviewReasonCode,
        string? RejectionReasonCode,
        string? AssignedExpertName,
        string? PolicyNumber,
        int Version);

    private sealed record CaseResponse(CaseData? Data);

    private sealed record CaseData(
        ItemData Item,
        string? CustomerPhoneMasked,
        string? Decision,
        CaseServiceData[]? Verification,
        CaseEventData[]? Events,
        bool CanIssue,
        string[]? ReasonCodes);

    private sealed record CaseServiceData(string Service, string Status);
    private sealed record CaseEventData(string Type);
    private sealed record ActionResponse(ActionData? Data, ErrorData? Error);
    private sealed record ActionData(int? Version, string? PolicyNumber);
    private sealed record ErrorData(string? Code);

    private sealed class FailingRefundGateway : IPaymentGateway
    {
        private readonly MockPaymentGateway _inner = new();

        public string Name => _inner.Name;

        public Task<GatewayRequestResult> RequestAsync(
            GatewayPaymentRequest request,
            CancellationToken cancellationToken = default) => _inner.RequestAsync(request, cancellationToken);

        public Task<GatewayVerifyResult> VerifyAsync(
            string authority,
            long expectedAmount,
            CancellationToken cancellationToken = default) => _inner.VerifyAsync(authority, expectedAmount, cancellationToken);

        public Task<GatewayRefundResult> RefundAsync(
            string authority,
            long amount,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(GatewayRefundResult.Fail("PAYMENT_REFUND_FAILED", "درگاه بازگشت وجه را نپذیرفت."));

        public string RedirectUrlFor(string authority) => _inner.RedirectUrlFor(authority);
    }
}
