using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Babimeh.Application.DiscountTransfers;
using Babimeh.Application.Identity;
using Babimeh.Domain.DiscountTransfers;
using Babimeh.Infrastructure.Auditing;
using Babimeh.Infrastructure.DiscountTransfers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Babimeh.Api.IntegrationTests;

public sealed class DiscountTransferS9Tests
{
    private const string Tenant = "demo-broker";

    [Fact]
    public async Task UploadingAllDocumentsQueuesRequestForReviewAndExposesOcr()
    {
        using var host = new S9Host();
        var token = await host.SignInAsync("09124450101");
        var id = await CreateAsync(host, token);

        var birth = await host.UploadAsync(
            token, id, "birth_certificate", "علی رضایی__123456.pdf", PdfBytes());
        Assert.Equal(HttpStatusCode.Created, birth.StatusCode);
        var birthData = await ReadDataAsync(birth);
        Assert.True(birthData.GetProperty("awaitingMoreDocuments").GetBoolean());
        Assert.Equal("pendingdocuments", birthData.GetProperty("status").GetString());
        Assert.Equal("clean", birthData.GetProperty("document").GetProperty("scanStatus").GetString());
        Assert.Equal("علی رضایی", birthData.GetProperty("document").GetProperty("ocrFullName").GetString());
        Assert.Equal("123456", birthData.GetProperty("document").GetProperty("ocrBirthCertificateNo").GetString());

        foreach (var type in new[] { "national_id_card", "vehicle_card" })
        {
            var response = await host.UploadAsync(token, id, type, $"{type}.jpg", JpegBytes(), "image/jpeg");
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        var last = await host.UploadAsync(
            token, id, "transfer_commitment", "commitment.png", PngBytes(), "image/png");
        Assert.Equal(HttpStatusCode.Created, last.StatusCode);
        var lastData = await ReadDataAsync(last);
        Assert.False(lastData.GetProperty("awaitingMoreDocuments").GetBoolean());
        Assert.Equal("pendingreview", lastData.GetProperty("status").GetString());
        Assert.True(lastData.GetProperty("version").GetInt32() > 1);

        var detail = await ReadDataAsync(await host.GetAsync(token, $"/api/v1/discount-transfers/{id}"));
        Assert.Equal("pendingreview", detail.GetProperty("status").GetString());
        Assert.Equal(4, detail.GetProperty("documents").GetArrayLength());
        Assert.Equal(4, detail.GetProperty("requiredDocuments").GetArrayLength());

        var afterReview = await host.UploadAsync(
            token, id, "vehicle_card", "vehicle.jpg", JpegBytes(), "image/jpeg");
        Assert.Equal(HttpStatusCode.Conflict, afterReview.StatusCode);
        Assert.Contains("DOCUMENT_UPLOAD_NOT_ALLOWED", await afterReview.Content.ReadAsStringAsync());

        var audit = host.Factory.Services.GetRequiredService<InMemoryAuditStore>().Snapshot();
        Assert.Equal(4, audit.Count(entry => entry.Action == "discount_transfer.document_uploaded"));
        Assert.Contains(audit, entry => entry.Action == "discount_transfer.pending_review");
    }

    [Fact]
    public async Task PresignedUploadAcceptsDirectPutOnlyForTheOwner()
    {
        using var host = new S9Host();
        var token = await host.SignInAsync("09124450111");
        var stranger = await host.SignInAsync("09124450112");
        var id = await CreateAsync(host, token);
        var content = PdfBytes();

        var uploadUrl = await host.PresignAsync(
            token, id, "birth_certificate", "علی رضایی__654321.pdf", content.Length);
        Assert.StartsWith("/api/v1/discount-transfers/documents/upload/", uploadUrl, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NotFound, (await host.PutAsync(stranger, uploadUrl, content)).StatusCode);

        var uploaded = await host.PutAsync(token, uploadUrl, content);
        Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
        var data = await ReadDataAsync(uploaded);
        Assert.Equal("birth_certificate", data.GetProperty("document").GetProperty("documentType").GetString());
        Assert.Equal("654321", data.GetProperty("document").GetProperty("ocrBirthCertificateNo").GetString());
        Assert.True(data.GetProperty("awaitingMoreDocuments").GetBoolean());

        var oversized = await host.PresignAsync(
            token, id, "national_id_card", "card.jpg", JpegBytes().Length, "image/jpeg");
        var tooLarge = await host.PutAsync(token, oversized, new byte[(1024 * 1024) + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
    }

    [Fact]
    public async Task UploadRejectsWrongContentTypeAndOversizedFile()
    {
        using var host = new S9Host();
        var token = await host.SignInAsync("09124450102");
        var id = await CreateAsync(host, token);

        var fake = await host.UploadAsync(
            token, id, "national_id_card", "fake.pdf", "not a pdf"u8.ToArray());
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, fake.StatusCode);
        Assert.Contains("DOCUMENT_CONTENT_INVALID", await fake.Content.ReadAsStringAsync());

        var oversized = new byte[(10 * 1024 * 1024) + 1];
        "%PDF-1.4"u8.CopyTo(oversized);
        var large = await host.UploadAsync(token, id, "national_id_card", "large.pdf", oversized);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        Assert.Contains("DOCUMENT_TOO_LARGE", await large.Content.ReadAsStringAsync());

        var wrongType = await host.UploadAsync(
            token, id, "not_a_document", "card.jpg", JpegBytes(), "image/jpeg");
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        Assert.Contains("DOCUMENT_TYPE_INVALID", await wrongType.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MalwareFileIsQuarantinedAndNotDownloadable()
    {
        using var host = new S9Host();
        var token = await host.SignInAsync("09124450103");
        var id = await CreateAsync(host, token);

        var response = await host.UploadAsync(
            token, id, "national_id_card", "infected.pdf",
            PdfBytes("EICAR-STANDARD-ANTIVIRUS-TEST-FILE"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("DOCUMENT_MALWARE_DETECTED", await response.Content.ReadAsStringAsync());

        var detail = await ReadDataAsync(await host.GetAsync(token, $"/api/v1/discount-transfers/{id}"));
        Assert.Equal("pendingdocuments", detail.GetProperty("status").GetString());
        var document = Assert.Single(detail.GetProperty("documents").EnumerateArray());
        Assert.Equal("quarantined", document.GetProperty("scanStatus").GetString());

        var documentId = document.GetProperty("id").GetGuid();
        var download = await host.GetAsync(
            token, $"/api/v1/discount-transfers/{id}/documents/{documentId}");
        Assert.Equal(HttpStatusCode.NotFound, download.StatusCode);

        var audit = host.Factory.Services.GetRequiredService<InMemoryAuditStore>().Snapshot();
        Assert.Contains(audit, entry => entry.Action == "discount_transfer.document_quarantined");
    }

    [Fact]
    public async Task DocumentsArePrivateToOwner()
    {
        using var host = new S9Host();
        var owner = await host.SignInAsync("09124450104");
        var stranger = await host.SignInAsync("09124450105");
        var id = await CreateAsync(host, owner);

        var upload = await host.UploadAsync(
            owner, id, "national_id_card", "card.jpg", JpegBytes(), "image/jpeg");
        var documentId = (await ReadDataAsync(upload)).GetProperty("document").GetProperty("id").GetGuid();

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await host.GetAsync(stranger, $"/api/v1/discount-transfers/{id}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await host.GetAsync(stranger, $"/api/v1/discount-transfers/{id}/documents/{documentId}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.OK,
            (await host.GetAsync(owner, $"/api/v1/discount-transfers/{id}/documents/{documentId}")).StatusCode);
    }

    [Fact]
    public async Task ExpertApproveRequiresCompleteDocumentsAndVersion()
    {
        using var host = new S9Host();
        var token = await host.SignInAsync("09124450106");
        var id = await CreateAsync(host, token);

        using var scope = host.Factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IDiscountTransferReviewService>();
        var context = new DiscountReviewActionContext(
            Tenant, id, ExpectedVersion: 1, Guid.NewGuid(), "کارشناس تست");

        var tooEarly = await review.ApproveAsync(context, null);
        Assert.False(tooEarly.Succeeded);
        Assert.Equal("INVALID_STATE", tooEarly.ErrorCode);

        await UploadAllAsync(host, token, id);

        var stale = await review.ApproveAsync(context, null);
        Assert.False(stale.Succeeded);
        Assert.Equal("VERSION_CONFLICT", stale.ErrorCode);

        var approved = await review.ApproveAsync(
            context with { ExpectedVersion = 2 }, "مدارک تأیید شد.");
        Assert.True(approved.Succeeded);
        Assert.Equal("approved", approved.Status?.ToString().ToLowerInvariant());
        Assert.Equal(3, approved.Version);

        var detail = await ReadDataAsync(await host.GetAsync(token, $"/api/v1/discount-transfers/{id}"));
        Assert.Equal("approved", detail.GetProperty("status").GetString());
        Assert.Equal("کارشناس تست", detail.GetProperty("reviewerName").GetString());

        var audit = host.Factory.Services.GetRequiredService<InMemoryAuditStore>().Snapshot();
        Assert.Contains(audit, entry => entry.Action == "discount_transfer.approved");
    }

    [Fact]
    public async Task ExpertCanRequestMoreDocumentsThenRejectAndFreeActiveSlot()
    {
        using var host = new S9Host();
        var token = await host.SignInAsync("09124450107");
        var id = await CreateAsync(host, token);
        await UploadAllAsync(host, token, id);

        using var scope = host.Factory.Services.CreateScope();
        var review = scope.ServiceProvider.GetRequiredService<IDiscountTransferReviewService>();
        var context = new DiscountReviewActionContext(
            Tenant, id, ExpectedVersion: 2, Guid.NewGuid(), "کارشناس تست");

        var invalidReason = await review.RejectAsync(context, "NOT_A_REASON", null);
        Assert.Equal("REASON_CODE_INVALID", invalidReason.ErrorCode);

        var requested = await review.RequestDocumentsAsync(
            context, DiscountReviewReasonCodes.DocumentsIncomplete, "تصویر پشت کارت ملی لازم است.");
        Assert.True(requested.Succeeded);
        Assert.Equal("pendingdocuments", requested.Status?.ToString().ToLowerInvariant());
        Assert.Equal(3, requested.Version);

        var uploadedAgain = await host.UploadAsync(
            token, id, "national_id_card", "card-back.jpg", JpegBytes(), "image/jpeg");
        Assert.Equal("pendingreview", (await ReadDataAsync(uploadedAgain)).GetProperty("status").GetString());

        var rejected = await review.RejectAsync(
            context with { ExpectedVersion = 4 },
            DiscountReviewReasonCodes.DocumentsMismatch,
            "کارت ملی با کد ملی مطابقت ندارد.");
        Assert.True(rejected.Succeeded);
        Assert.Equal("rejected", rejected.Status?.ToString().ToLowerInvariant());

        var second = await host.PostAsync(token, "/api/v1/discount-transfers", EligiblePayload());
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task ExpertDiscountEndpointsRejectCustomerSession()
    {
        using var host = new S9Host();
        var token = await host.SignInAsync("09124450108");

        var response = await host.GetAsync(token, "/api/v1/expert/discount-transfers");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ExpiryWorkerExpiresOverdueRequestAndReleasesActiveSlot()
    {
        using var host = new S9Host();
        var store = host.Factory.Services.GetRequiredService<IDiscountTransferStore>();
        var now = DateTimeOffset.UtcNow;
        var overdue = new DiscountTransferRequest(
            Guid.NewGuid(), 4900, Tenant, Guid.NewGuid(), "alborz",
            "0087654321", "0012345679", TransferRelationship.Parent, true,
            RelationshipVerificationMethod.Api, "45b67890", "12b34567", "sedan",
            1395, 8_500_000_000, 0, 45, 45, "alborz-transfer", 3,
            [new DiscountValidationCheck("transferor_discount", true)],
            ["national_id_card"], now.AddDays(-8), now.AddDays(-8), now.AddHours(-1));
        Assert.True(await store.TryAddAsync(overdue));

        var worker = host.Factory.Services.GetRequiredService<DiscountTransferExpiryWorker>();
        var expired = await worker.ScanAsync();

        Assert.True(expired >= 1);
        Assert.Equal(DiscountTransferStatus.Expired, overdue.Status);
        var audit = host.Factory.Services.GetRequiredService<InMemoryAuditStore>().Snapshot();
        Assert.Contains(audit, entry => entry.Action == "discount_transfer.expired");

        var token = await host.SignInAsync("09124450109");
        var created = await host.PostAsync(token, "/api/v1/discount-transfers", EligiblePayload());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    private static async Task<Guid> CreateAsync(S9Host host, string token)
    {
        var response = await host.PostAsync(token, "/api/v1/discount-transfers", EligiblePayload());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadDataAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task UploadAllAsync(S9Host host, string token, Guid id)
    {
        var responses = new[]
        {
            await host.UploadAsync(token, id, "birth_certificate", "علی رضایی__123456.pdf", PdfBytes()),
            await host.UploadAsync(token, id, "national_id_card", "card.jpg", JpegBytes(), "image/jpeg"),
            await host.UploadAsync(token, id, "vehicle_card", "vehicle.jpg", JpegBytes(), "image/jpeg"),
            await host.UploadAsync(token, id, "transfer_commitment", "commitment.png", PngBytes(), "image/png"),
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        Assert.False((await ReadDataAsync(responses[^1])).GetProperty("awaitingMoreDocuments").GetBoolean());
    }

    private static object EligiblePayload() => new
    {
        companyCode = "alborz",
        transferorNationalId = "0087654321",
        receiverNationalId = "0012345679",
        relationship = "parent",
        sourcePlate = "45ج678-90",
        targetPlate = "12ب345-67",
        targetVehicleCategory = "sedan",
        targetVehicleYear = 1395,
        targetVehicleValue = 8_500_000_000L,
        targetClaimCount = 0,
        legalAccepted = true,
    };

    private static byte[] PdfBytes(string marker = "") =>
        Encoding.UTF8.GetBytes($"%PDF-1.4\n% mock document\n{marker}\n%%EOF");

    private static byte[] JpegBytes() =>
        [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];

    private static byte[] PngBytes() =>
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];

    private static async Task<JsonElement> ReadDataAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("data").Clone();
    }

    private sealed class S9Host : IDisposable
    {
        private readonly CapturingSms _sms = new();
        private readonly WebApplicationFactory<Program> _base;
        private readonly HttpClient _client;

        public S9Host()
        {
            var baseFactory = new BabimehWebApplicationFactory();
            _base = baseFactory;
            Factory = baseFactory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<ISmsSender>();
                    services.AddSingleton<ISmsSender>(_sms);
                });
            });

            _client = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        }

        public WebApplicationFactory<Program> Factory { get; }

        public async Task<string> SignInAsync(string phone)
        {
            await _client.PostAsJsonAsync(
                "/api/v1/auth/otp/request",
                new { tenantCode = Tenant, phoneNumber = phone });
            var verify = await _client.PostAsJsonAsync(
                "/api/v1/auth/otp/verify",
                new { tenantCode = Tenant, phoneNumber = phone, code = _sms.LastCode });
            verify.EnsureSuccessStatusCode();
            var payload = await verify.Content.ReadFromJsonAsync<AuthResponse>();
            return payload?.Data?.AccessToken
                ?? throw new InvalidOperationException("OTP verify did not return an access token.");
        }

        public Task<HttpResponseMessage> PostAsync(string token, string path, object payload)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return _client.SendAsync(request);
        }

        public async Task<HttpResponseMessage> UploadAsync(
            string token,
            Guid requestId,
            string documentType,
            string fileName,
            byte[] content,
            string contentType = "application/pdf")
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(file, "file", fileName);
            form.Add(new StringContent(documentType), "documentType");

            var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/v1/discount-transfers/{requestId}/documents")
            {
                Content = form,
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await _client.SendAsync(request);
        }

        public async Task<string> PresignAsync(
            string token,
            Guid requestId,
            string documentType,
            string fileName,
            long sizeBytes,
            string contentType = "application/pdf")
        {
            var response = await PostAsync(
                token,
                $"/api/v1/discount-transfers/{requestId}/documents/presign",
                new { documentType, fileName, contentType, sizeBytes });
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("data").GetProperty("uploadUrl").GetString()
                ?? throw new InvalidOperationException("Presign did not return an upload URL.");
        }

        public Task<HttpResponseMessage> PutAsync(string token, string path, byte[] content)
        {
            var request = new HttpRequestMessage(HttpMethod.Put, path)
            {
                Content = new ByteArrayContent(content),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return _client.SendAsync(request);
        }

        public Task<HttpResponseMessage> GetAsync(string token, string path)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return _client.SendAsync(request);
        }

        public void Dispose()
        {
            _client.Dispose();
            Factory.Dispose();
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

    private sealed record AuthResponse(AuthData? Data);
    private sealed record AuthData(string? AccessToken);
}
