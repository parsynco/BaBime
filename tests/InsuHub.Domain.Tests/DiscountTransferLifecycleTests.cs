using InsuHub.Domain.DiscountTransfers;

namespace InsuHub.Domain.Tests;

public sealed class DiscountTransferLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MarkPendingReviewThenApproveRecordsVersionAndEvents()
    {
        var request = Request();

        request.MarkPendingReview(Now.AddHours(1));
        Assert.Equal(DiscountTransferStatus.PendingReview, request.Status);
        Assert.Equal(2, request.Version);
        Assert.NotNull(request.SubmittedAt);

        request.Approve(Now.AddHours(2), "کارشناس الف", "مدارک کامل است.");

        Assert.Equal(DiscountTransferStatus.Approved, request.Status);
        Assert.Equal(3, request.Version);
        Assert.Equal("کارشناس الف", request.ReviewerName);
        Assert.Equal("مدارک کامل است.", request.ReviewNote);
        Assert.Equal(Now.AddHours(2), request.ApprovedAt);
        Assert.Contains(request.Events, item => item.Type == "discount_transfer.approved");
    }

    [Fact]
    public void ApproveRejectsFailedRuleSnapshotAndUnverifiedRelationship()
    {
        var failed = Request(checks: [new DiscountValidationCheck("no_claims_on_target", false, "خسارت")]);
        failed.MarkPendingReview(Now.AddHours(1));
        Assert.Throws<InvalidOperationException>(() =>
            failed.Approve(Now.AddHours(2), "کارشناس", null));

        var unverified = Request(relationshipVerified: false);
        unverified.MarkPendingReview(Now.AddHours(1));
        Assert.Throws<InvalidOperationException>(() =>
            unverified.Approve(Now.AddHours(2), "کارشناس", null));

        Assert.NotEqual(DiscountTransferStatus.Approved, failed.Status);
        Assert.NotEqual(DiscountTransferStatus.Approved, unverified.Status);
    }

    [Fact]
    public void RejectFromPendingDocumentsKeepsReasonAndReleasesActiveSlot()
    {
        var request = Request();

        request.Reject(Now.AddHours(1), "DOCUMENTS_MISMATCH", "کارت ملی ناخواناست.", "کارشناس ب");

        Assert.Equal(DiscountTransferStatus.Rejected, request.Status);
        Assert.Equal("DOCUMENTS_MISMATCH", request.RejectionReasonCode);
        Assert.Equal("کارت ملی ناخواناست.", request.RejectionReason);
        Assert.Equal(2, request.Version);
        Assert.False(DiscountTransferRequest.IsActive(request.Status));
        Assert.Contains(request.Events, item => item.Type == "discount_transfer.rejected");
    }

    [Fact]
    public void RequestMoreDocumentsReturnsToPendingDocumentsAndExtendsExpiry()
    {
        var request = Request();
        request.MarkPendingReview(Now.AddHours(1));

        var extended = Now.AddDays(10);
        request.RequestMoreDocuments(
            Now.AddHours(2),
            "کارشناس",
            "DOCUMENTS_INCOMPLETE",
            "تصویر پشت کارت ملی لازم است.",
            extended);

        Assert.Equal(DiscountTransferStatus.PendingDocuments, request.Status);
        Assert.Equal(extended, request.ExpiresAt);
        Assert.Equal("DOCUMENTS_INCOMPLETE", request.RejectionReasonCode);
        Assert.Contains(request.Events, item => item.Type == "discount_transfer.documents_requested");
        Assert.Throws<InvalidOperationException>(() =>
            request.RequestMoreDocuments(Now.AddHours(3), "کارشناس", "OTHER", null, extended));
    }

    [Fact]
    public void ExpireOnlyWorksForOpenRequestsAndReleasesSlot()
    {
        var request = Request();
        request.Expire(Now.AddDays(8));

        Assert.Equal(DiscountTransferStatus.Expired, request.Status);
        Assert.Equal(Now.AddDays(8), request.ExpiredAt);
        Assert.False(DiscountTransferRequest.IsActive(request.Status));
        Assert.Throws<InvalidOperationException>(() => request.Expire(Now.AddDays(9)));

        var approved = Request();
        approved.MarkPendingReview(Now.AddHours(1));
        approved.Approve(Now.AddHours(2), "کارشناس", null);
        Assert.Throws<InvalidOperationException>(() => approved.Expire(Now.AddDays(8)));
    }

    [Fact]
    public void DocumentScanAndOcrLifecycleIsIdempotentAndGuarded()
    {
        var document = new DiscountTransferDocument(
            Guid.NewGuid(),
            "demo-broker",
            Guid.NewGuid(),
            "birth_certificate",
            "علی رضایی__123456.pdf",
            "application/pdf",
            100,
            "demo-broker/request/doc.pdf",
            "hash",
            Guid.NewGuid(),
            Now);

        Assert.Equal(DiscountDocumentScanStatus.Pending, document.ScanStatus);
        Assert.Equal(DiscountDocumentOcrStatus.NotRequested, document.OcrStatus);
        Assert.False(document.UsableForReview);

        document.MarkScanned(DiscountDocumentScanStatus.Clean, Now);
        document.ApplyOcr(new DiscountDocumentOcrResult("علی رضایی", "123456", 0.97));

        Assert.Equal(DiscountDocumentScanStatus.Clean, document.ScanStatus);
        Assert.Equal(DiscountDocumentOcrStatus.Completed, document.OcrStatus);
        Assert.Equal("123456", document.OcrBirthCertificateNo);
        Assert.True(document.UsableForReview);
        Assert.Throws<InvalidOperationException>(() =>
            document.MarkScanned(DiscountDocumentScanStatus.Clean, Now));
    }

    [Fact]
    public void QuarantinedDocumentCannotReceiveOcr()
    {
        var document = new DiscountTransferDocument(
            Guid.NewGuid(),
            "demo-broker",
            Guid.NewGuid(),
            "national_id_card",
            "card.jpg",
            "image/jpeg",
            100,
            "key",
            "hash",
            Guid.NewGuid(),
            Now);

        document.MarkScanned(DiscountDocumentScanStatus.Quarantined, Now);
        Assert.Throws<InvalidOperationException>(() => document.ApplyOcr(null));
        Assert.False(document.UsableForReview);
    }

    private static DiscountTransferRequest Request(
        bool relationshipVerified = true,
        IReadOnlyList<DiscountValidationCheck>? checks = null) =>
        new(
            Guid.NewGuid(),
            4001,
            "demo-broker",
            Guid.NewGuid(),
            "alborz",
            "0087654321",
            "0012345679",
            TransferRelationship.Parent,
            relationshipVerified,
            RelationshipVerificationMethod.Api,
            "45b67890",
            "12b34567",
            "sedan",
            1395,
            8_500_000_000,
            0,
            45,
            45,
            "alborz-transfer",
            3,
            checks ?? [new DiscountValidationCheck("transferor_discount", true)],
            ["national_id_card"],
            Now,
            Now,
            Now.AddDays(7));
}
