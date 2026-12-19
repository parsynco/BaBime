using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using InsuHub.Application.Policies;
using InsuHub.Domain.Billing;
using InsuHub.Domain.DiscountTransfers;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Inquiries;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Policies;
using InsuHub.Domain.Pricing;

namespace InsuHub.Infrastructure.Persistence.Aggregates;

/// <summary>
/// Converts between domain aggregates and the durable JSON snapshot records.
/// Enums are stored as strings so a future enum renumbering cannot corrupt persisted state.
/// </summary>
internal static class AggregateMappings
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    public static T Deserialize<T>(string payload)
    {
        var value = JsonSerializer.Deserialize<T>(payload, Json);
        return value ?? throw new InvalidOperationException($"Persisted payload for {typeof(T).Name} is empty.");
    }

    public static T? TryDeserialize<T>(string payload)
    {
        try
        {
            return Deserialize<T>(payload);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>Stable identifier for natural-key records that must be replaced in place.</summary>
    public static Guid StableId(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return new Guid(hash.AsSpan(0, 16));
    }

    public static AggregateRecord ToRecord(Inquiry inquiry)
    {
        ArgumentNullException.ThrowIfNull(inquiry);
        var state = new InquiryState
        {
            Id = inquiry.Id,
            TenantCode = inquiry.TenantCode,
            CustomerId = inquiry.CustomerId,
            Input = inquiry.Input,
            Status = inquiry.Status,
            Decision = inquiry.Decision,
            CreatedAt = inquiry.CreatedAt,
            CompletedAt = inquiry.CompletedAt,
            Services = inquiry.Services.ToList(),
        };

        return new AggregateRecord
        {
            TenantCode = inquiry.TenantCode,
            RecordType = AggregateRecordTypes.Inquiry,
            RecordId = inquiry.Id,
            OwnerId = inquiry.CustomerId,
            Status = inquiry.Status.ToString(),
            CreatedAt = inquiry.CreatedAt,
            UpdatedAt = inquiry.CompletedAt ?? inquiry.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static Inquiry ToInquiry(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<InquiryState>(record.Payload);
        return Inquiry.Restore(
            state.Id,
            state.TenantCode,
            state.CustomerId,
            state.Input,
            state.Status,
            state.Decision,
            state.CreatedAt,
            state.CompletedAt,
            state.Services);
    }

    public static AggregateRecord ToRecord(QuoteSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var state = new QuoteSetState
        {
            TenantCode = set.TenantCode,
            InquiryId = set.InquiryId,
            Product = set.Product,
            RuleSetCode = set.RuleSetCode,
            RuleSetVersion = set.RuleSetVersion,
            DiscountPercent = set.DiscountPercent,
            GeneratedAt = set.GeneratedAt,
            ExpiresAt = set.ExpiresAt,
            Excluded = set.Excluded.ToList(),
        };

        return new AggregateRecord
        {
            TenantCode = set.TenantCode,
            RecordType = AggregateRecordTypes.QuoteSet,
            RecordId = set.InquiryId,
            ParentId = set.InquiryId,
            Status = "active",
            CreatedAt = set.GeneratedAt,
            UpdatedAt = set.GeneratedAt,
            Payload = Serialize(state),
        };
    }

    public static QuoteSet ToQuoteSet(AggregateRecord record, IReadOnlyList<Quote> quotes)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(quotes);

        var state = Deserialize<QuoteSetState>(record.Payload);
        return new QuoteSet(
            state.TenantCode,
            state.InquiryId,
            state.Product,
            state.RuleSetCode,
            state.RuleSetVersion,
            state.DiscountPercent,
            state.GeneratedAt,
            state.ExpiresAt,
            quotes,
            state.Excluded);
    }

    public static AggregateRecord ToRecord(Quote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var state = new QuoteState
        {
            Id = quote.Id,
            InquiryId = quote.InquiryId,
            TariffId = quote.TariffId,
            CompanyCode = quote.CompanyCode,
            CompanyName = quote.CompanyName,
            Product = quote.Product,
            Breakdown = quote.Breakdown,
            RuleSetCode = quote.RuleSetCode,
            RuleSetVersion = quote.RuleSetVersion,
            CreatedAt = quote.CreatedAt,
            ValidUntil = quote.ValidUntil,
            CommissionPercent = quote.CommissionPercent,
            Status = quote.Status,
        };

        return new AggregateRecord
        {
            TenantCode = quote.TenantCode,
            RecordType = AggregateRecordTypes.Quote,
            RecordId = quote.Id,
            ParentId = quote.InquiryId,
            Status = quote.Status.ToString(),
            Scope = quote.CompanyCode,
            CreatedAt = quote.CreatedAt,
            UpdatedAt = quote.ValidUntil,
            Payload = Serialize(state),
        };
    }

    public static Quote ToQuote(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<QuoteState>(record.Payload);
        return Quote.Restore(
            state.Id,
            record.TenantCode,
            state.InquiryId,
            state.TariffId,
            state.CompanyCode,
            state.CompanyName,
            state.Product,
            state.Breakdown,
            state.RuleSetCode,
            state.RuleSetVersion,
            state.CreatedAt,
            state.ValidUntil,
            state.CommissionPercent,
            state.Status);
    }

    public static AggregateRecord ToRecord(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var state = new OrderState
        {
            Id = order.Id,
            OrderNo = order.OrderNo,
            TenantCode = order.TenantCode,
            CustomerId = order.CustomerId,
            InquiryId = order.InquiryId,
            QuoteId = order.QuoteId,
            CompanyCode = order.CompanyCode,
            CompanyName = order.CompanyName,
            TotalAmount = order.TotalAmount,
            Status = order.StatusCode,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            PaymentDeadline = order.PaymentDeadline,
            PaidAt = order.PaidAt,
            PaymentId = order.PaymentId,
            PolicyId = order.PolicyId,
            AdditionalQuoteId = order.AdditionalQuoteId,
            AdditionalAmount = order.AdditionalAmount,
            AdditionalPolicyId = order.AdditionalPolicyId,
            ReviewReasonCode = order.ReviewReasonCode,
            ReviewNote = order.ReviewNote,
            RejectionReasonCode = order.RejectionReasonCode,
            CancellationReason = order.CancellationReason,
            Version = order.Version,
            AssignedExpertId = order.AssignedExpertId,
            AssignedExpertName = order.AssignedExpertName,
            AssignedAt = order.AssignedAt,
            SlaBreachedAt = order.SlaBreachedAt,
            SellerId = order.SellerId,
            IssuerId = order.IssuerId,
            AssignedSupportId = order.AssignedSupportId,
            Type = order.Type,
            StatusCode = order.StatusCode,
            CreatedByRole = order.CreatedByRole,
            IsCompleted = order.IsCompleted,
            Events = order.Events.ToList(),
        };

        return new AggregateRecord
        {
            TenantCode = order.TenantCode,
            RecordType = AggregateRecordTypes.Order,
            RecordId = StableId(order.Id),
            OwnerId = order.CustomerId,
            ParentId = order.QuoteId,
            Status = order.StatusCode,
            Scope = order.CompanyCode,
            NaturalKey = order.Id,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static Order ToOrder(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<OrderState>(record.Payload);
        return Order.Restore(
            state.Id,
            state.OrderNo,
            state.TenantCode,
            state.CustomerId,
            state.InquiryId,
            state.QuoteId,
            state.CompanyCode,
            state.CompanyName,
            state.TotalAmount,
            state.CreatedAt,
            state.UpdatedAt,
            state.PaymentDeadline,
            state.PaidAt,
            state.PaymentId,
            state.PolicyId,
            state.ReviewReasonCode,
            state.ReviewNote,
            state.RejectionReasonCode,
            state.CancellationReason,
            state.Version,
            state.AssignedExpertId,
            state.AssignedExpertName,
            state.AssignedAt,
            state.SlaBreachedAt,
            state.Events,
            state.AdditionalQuoteId,
            state.AdditionalAmount,
            state.AdditionalPolicyId,
            state.SellerId,
            state.IssuerId,
            state.AssignedSupportId,
            state.Type,
            state.StatusCode,
            state.CreatedByRole,
            state.IsCompleted);
    }

    public static AggregateRecord ToRecord(Payment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var state = new PaymentState
        {
            Id = payment.Id,
            TenantCode = payment.TenantCode,
            OrderId = payment.OrderId,
            Gateway = payment.Gateway,
            Amount = payment.Amount,
            IdempotencyKey = payment.IdempotencyKey,
            Status = payment.Status,
            Authority = payment.Authority,
            ReferenceId = payment.ReferenceId,
            FailureCode = payment.FailureCode,
            CreatedAt = payment.CreatedAt,
            VerifiedAt = payment.VerifiedAt,
            RefundedAt = payment.RefundedAt,
            RefundReferenceId = payment.RefundReferenceId,
            Method = payment.Method,
            Leg = payment.Leg,
            VerifiedByAccountantId = payment.VerifiedByAccountantId,
            AccountantVerifiedAt = payment.AccountantVerifiedAt,
            TrackingCode = payment.TrackingCode,
            SourceOwnerType = payment.SourceOwnerType,
            SourceCardNumber = payment.SourceCardNumber,
            SourceAccountNumber = payment.SourceAccountNumber,
            SourceBankName = payment.SourceBankName,
            SellerId = payment.SellerId,
            SellerNameSnapshot = payment.SellerNameSnapshot,
            SellerPhoneSnapshot = payment.SellerPhoneSnapshot,
            SellerEmailSnapshot = payment.SellerEmailSnapshot,
            ApprovedBy = payment.ApprovedBy,
            RejectReason = payment.RejectReason,
            ReceiptFileUrl = payment.ReceiptFileUrl,
        };

        return new AggregateRecord
        {
            TenantCode = payment.TenantCode,
            RecordType = AggregateRecordTypes.Payment,
            RecordId = payment.Id,
            ParentId = StableId(payment.OrderId),
            Status = payment.Status.ToString(),
            NaturalKey = payment.IdempotencyKey,
            LookupKey = payment.Authority,
            CreatedAt = payment.CreatedAt,
            UpdatedAt = payment.RefundedAt ?? payment.VerifiedAt ?? payment.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static Payment ToPayment(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<PaymentState>(record.Payload);
        return Payment.Restore(
            state.Id,
            state.TenantCode,
            state.OrderId,
            state.Gateway,
            state.Amount,
            state.IdempotencyKey,
            state.CreatedAt,
            state.Status,
            state.Authority,
            state.ReferenceId,
            state.FailureCode,
            state.VerifiedAt,
            state.RefundedAt,
            state.RefundReferenceId,
            state.Method,
            state.Leg,
            state.VerifiedByAccountantId,
            state.AccountantVerifiedAt,
            state.TrackingCode,
            state.SourceOwnerType,
            state.SourceCardNumber,
            state.SourceAccountNumber,
            state.SourceBankName,
            state.SellerId,
            state.SellerNameSnapshot,
            state.SellerPhoneSnapshot,
            state.SellerEmailSnapshot,
            state.ApprovedBy,
            state.RejectReason,
            state.ReceiptFileUrl);
    }

    public static AggregateRecord ToRecord(Policy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var state = new PolicyState
        {
            Id = policy.Id,
            TenantCode = policy.TenantCode,
            OrderId = policy.OrderId,
            CustomerId = policy.CustomerId,
            CompanyCode = policy.CompanyCode,
            CompanyName = policy.CompanyName,
            PolicyNumber = policy.PolicyNumber,
            TrackingCode = policy.TrackingCode,
            ProductCode = policy.ProductCode,
            StartsAt = policy.StartsAt,
            EndsAt = policy.EndsAt,
            IssuedAt = policy.IssuedAt,
            IssueMode = policy.IssueMode,
            VehiclePlate = policy.VehiclePlate,
            OwnerNationalId = policy.OwnerNationalId,
            PremiumAmount = policy.PremiumAmount,
            Status = policy.Status,
            CancellationReason = policy.CancellationReason,
            CancelledAt = policy.CancelledAt,
            EndorsementCount = policy.EndorsementCount,
            LastEndorsedAt = policy.LastEndorsedAt,
            InsurerStatus = policy.InsurerStatus,
            InsurerStatusCheckedAt = policy.InsurerStatusCheckedAt,
        };

        return new AggregateRecord
        {
            TenantCode = policy.TenantCode,
            RecordType = AggregateRecordTypes.Policy,
            RecordId = policy.Id,
            OwnerId = policy.CustomerId,
            ParentId = StableId(policy.OrderId),
            Status = policy.Status.ToString(),
            Scope = policy.CompanyCode,
            NaturalKey = policy.PolicyNumber,
            CreatedAt = policy.IssuedAt,
            UpdatedAt = policy.IssuedAt,
            Payload = Serialize(state),
        };
    }

    public static Policy ToPolicy(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<PolicyState>(record.Payload);
        return Policy.Restore(
            state.Id,
            state.TenantCode,
            state.OrderId,
            state.CustomerId,
            state.CompanyCode,
            state.CompanyName,
            state.PolicyNumber,
            state.TrackingCode,
            state.ProductCode,
            state.StartsAt,
            state.EndsAt,
            state.IssuedAt,
            state.IssueMode,
            state.VehiclePlate,
            state.OwnerNationalId,
            state.PremiumAmount,
            state.Status,
            state.CancellationReason,
            state.CancelledAt,
            state.EndorsementCount,
            state.LastEndorsedAt,
            state.InsurerStatus,
            state.InsurerStatusCheckedAt);
    }

    public static AggregateRecord ToRecord(Guid policyId, string tenantCode, PolicyDocument document, string storageKey)
    {
        ArgumentNullException.ThrowIfNull(document);
        var state = new PolicyDocumentState
        {
            ContentType = document.ContentType,
            FileName = document.FileName,
            StorageKey = storageKey,
            SizeBytes = document.Content.LongLength,
            Sha256 = Convert.ToHexString(SHA256.HashData(document.Content)),
            CreatedAt = DateTimeOffset.UtcNow,
        };

        return new AggregateRecord
        {
            TenantCode = tenantCode,
            RecordType = AggregateRecordTypes.PolicyDocument,
            RecordId = policyId,
            ParentId = policyId,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static PolicyDocumentState ToPolicyDocumentState(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<PolicyDocumentState>(record.Payload);
    }

    public static AggregateRecord ToRecord(DiscountTransferRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = new DiscountTransferState
        {
            Id = request.Id,
            RequestNo = request.RequestNo,
            TenantCode = request.TenantCode,
            CustomerId = request.CustomerId,
            CompanyCode = request.CompanyCode,
            TransferorNationalId = request.TransferorNationalId,
            ReceiverNationalId = request.ReceiverNationalId,
            Relationship = request.Relationship,
            RelationshipVerified = request.RelationshipVerified,
            VerificationMethod = request.VerificationMethod,
            SourceVehiclePlate = request.SourceVehiclePlate,
            TargetVehiclePlate = request.TargetVehiclePlate,
            TargetVehicleCategory = request.TargetVehicleCategory,
            TargetVehicleYear = request.TargetVehicleYear,
            TargetVehicleValue = request.TargetVehicleValue,
            TargetClaimCount = request.TargetClaimCount,
            TransferorDiscountPercent = request.TransferorDiscountPercent,
            DiscountPercent = request.DiscountPercent,
            RuleSetCode = request.RuleSetCode,
            RuleSetVersion = request.RuleSetVersion,
            Checks = request.Checks.ToList(),
            RequiredDocuments = request.RequiredDocuments.ToList(),
            LegalAcceptedAt = request.LegalAcceptedAt,
            CreatedAt = request.CreatedAt,
            UpdatedAt = request.UpdatedAt,
            ExpiresAt = request.ExpiresAt,
            Status = request.Status,
            Version = request.Version,
            RejectionReason = request.RejectionReason,
            RejectionReasonCode = request.RejectionReasonCode,
            ReviewNote = request.ReviewNote,
            ReviewerName = request.ReviewerName,
            SubmittedAt = request.SubmittedAt,
            ReviewedAt = request.ReviewedAt,
            ApprovedAt = request.ApprovedAt,
            RejectedAt = request.RejectedAt,
            ExpiredAt = request.ExpiredAt,
            Events = request.Events.ToList(),
        };

        return new AggregateRecord
        {
            TenantCode = request.TenantCode,
            RecordType = AggregateRecordTypes.DiscountTransfer,
            RecordId = request.Id,
            OwnerId = request.CustomerId,
            Status = request.Status.ToString(),
            Scope = request.CompanyCode,
            NaturalKey = request.RequestNo.ToString(CultureInfo.InvariantCulture),
            CreatedAt = request.CreatedAt,
            UpdatedAt = request.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static DiscountTransferRequest ToDiscountTransfer(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<DiscountTransferState>(record.Payload);
        return DiscountTransferRequest.Restore(
            state.Id,
            state.RequestNo,
            state.TenantCode,
            state.CustomerId,
            state.CompanyCode,
            state.TransferorNationalId,
            state.ReceiverNationalId,
            state.Relationship,
            state.RelationshipVerified,
            state.VerificationMethod,
            state.SourceVehiclePlate,
            state.TargetVehiclePlate,
            state.TargetVehicleCategory,
            state.TargetVehicleYear,
            state.TargetVehicleValue,
            state.TargetClaimCount,
            state.TransferorDiscountPercent,
            state.DiscountPercent,
            state.RuleSetCode,
            state.RuleSetVersion,
            state.Checks,
            state.RequiredDocuments,
            state.LegalAcceptedAt,
            state.CreatedAt,
            state.UpdatedAt,
            state.ExpiresAt,
            state.Status,
            state.Version,
            state.RejectionReason,
            state.RejectionReasonCode,
            state.ReviewNote,
            state.ReviewerName,
            state.SubmittedAt,
            state.ReviewedAt,
            state.ApprovedAt,
            state.RejectedAt,
            state.ExpiredAt,
            state.Events);
    }

    public static AggregateRecord ToRecord(DiscountTransferDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var state = new DiscountDocumentState
        {
            Id = document.Id,
            TenantCode = document.TenantCode,
            RequestId = document.RequestId,
            DocumentType = document.DocumentType,
            FileName = document.FileName,
            ContentType = document.ContentType,
            SizeBytes = document.SizeBytes,
            StorageKey = document.StorageKey,
            Sha256 = document.Sha256,
            UploadedBy = document.UploadedBy,
            UploadedAt = document.UploadedAt,
            ScanStatus = document.ScanStatus,
            ScannedAt = document.ScannedAt,
            OcrStatus = document.OcrStatus,
            OcrFullName = document.OcrFullName,
            OcrBirthCertificateNo = document.OcrBirthCertificateNo,
            OcrConfidence = document.OcrConfidence,
        };

        return new AggregateRecord
        {
            TenantCode = document.TenantCode,
            RecordType = AggregateRecordTypes.DiscountDocument,
            RecordId = document.Id,
            ParentId = document.RequestId,
            Status = document.ScanStatus.ToString(),
            Scope = document.DocumentType,
            CreatedAt = document.UploadedAt,
            UpdatedAt = document.ScannedAt ?? document.UploadedAt,
            Payload = Serialize(state),
        };
    }

    public static DiscountTransferDocument ToDiscountDocument(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<DiscountDocumentState>(record.Payload);
        return DiscountTransferDocument.Restore(
            state.Id,
            state.TenantCode,
            state.RequestId,
            state.DocumentType,
            state.FileName,
            state.ContentType,
            state.SizeBytes,
            state.StorageKey,
            state.Sha256,
            state.UploadedBy,
            state.UploadedAt,
            state.ScanStatus,
            state.ScannedAt,
            state.OcrStatus,
            state.OcrFullName,
            state.OcrBirthCertificateNo,
            state.OcrConfidence);
    }

    public static AggregateRecord ToRecord(CustomerUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var state = new CustomerUserState
        {
            Id = user.Id,
            TenantCode = user.TenantCode,
            PhoneNumber = user.PhoneNumber,
            Email = user.Email,
            DisplayName = user.DisplayName,
            IsActive = user.IsActive,
            SellerId = user.SellerId,
            NationalCode = user.NationalCode,
            CreatedAt = user.CreatedAt,
            LastLoginAt = user.LastLoginAt,
        };

        return new AggregateRecord
        {
            TenantCode = user.TenantCode,
            RecordType = AggregateRecordTypes.CustomerUser,
            RecordId = user.Id,
            OwnerId = user.Id,
            Status = user.IsActive ? "active" : "inactive",
            NaturalKey = user.PhoneNumber,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.LastLoginAt ?? user.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static CustomerUser ToCustomerUser(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<CustomerUserState>(record.Payload);
        return new CustomerUser
        {
            Id = state.Id,
            TenantCode = state.TenantCode,
            PhoneNumber = state.PhoneNumber,
            Email = state.Email,
            DisplayName = state.DisplayName,
            IsActive = state.IsActive,
            SellerId = state.SellerId,
            NationalCode = state.NationalCode,
            CreatedAt = state.CreatedAt,
            LastLoginAt = state.LastLoginAt,
        };
    }

    public static AggregateRecord ToRecord(CustomerOtpState state, Guid id)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.CustomerOtp,
            RecordId = id,
            ParentId = null,
            Status = state.ConsumedAt is null ? "pending" : "consumed",
            NaturalKey = $"{state.PhoneNumber}|{state.Purpose}",
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.ConsumedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static CustomerOtpState ToCustomerOtp(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<CustomerOtpState>(record.Payload);
    }

    public static AggregateRecord ToRecord(OtpRequestWindowState state, Guid id)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.CustomerOtpWindow,
            RecordId = id,
            Status = "active",
            NaturalKey = $"{state.PhoneNumber}|{state.Purpose}",
            CreatedAt = state.Requests.Count > 0 ? state.Requests[0] : DateTimeOffset.UtcNow,
            UpdatedAt = state.Requests.Count > 0 ? state.Requests[^1] : DateTimeOffset.UtcNow,
            Payload = Serialize(state),
        };
    }

    public static OtpRequestWindowState ToOtpWindow(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<OtpRequestWindowState>(record.Payload);
    }

    public static AggregateRecord ToRecord(RefreshTokenState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.CustomerRefreshToken,
            RecordId = state.Id,
            OwnerId = state.CustomerUserId,
            Status = state.RevokedAt is null ? "active" : "revoked",
            NaturalKey = state.TokenHash,
            LookupKey = state.TokenHash,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.RevokedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static RefreshTokenState ToRefreshToken(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<RefreshTokenState>(record.Payload);
    }

    public static AggregateRecord ToRecord(StaffDeviceOtpState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = string.IsNullOrWhiteSpace(state.TenantCode) ? "platform" : state.TenantCode,
            RecordType = AggregateRecordTypes.StaffDeviceOtp,
            RecordId = state.ChallengeId,
            Status = "pending",
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static StaffDeviceOtpState ToStaffDeviceOtp(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<StaffDeviceOtpState>(record.Payload);
    }

    public static AggregateRecord ToRecord(StaffLoginAttemptState state, Guid id)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = "platform",
            RecordType = AggregateRecordTypes.StaffLoginAttempt,
            RecordId = id,
            Status = state.Succeeded ? "succeeded" : "failed",
            Scope = state.Email,
            CreatedAt = state.At,
            UpdatedAt = state.At,
            Payload = Serialize(state),
        };
    }

    public static StaffLoginAttemptState ToStaffLoginAttempt(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<StaffLoginAttemptState>(record.Payload);
    }

    public static AggregateRecord ToRecord(StaffPasswordResetState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = "platform",
            RecordType = AggregateRecordTypes.StaffPasswordReset,
            RecordId = StableId($"password-reset|{state.Email}"),
            Status = state.ConsumedAt is null ? "pending" : "consumed",
            Scope = state.Email,
            NaturalKey = state.TokenHash,
            LookupKey = state.TokenHash,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.ConsumedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static StaffPasswordResetState ToPasswordReset(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<StaffPasswordResetState>(record.Payload);
    }

    public static AggregateRecord ToRecord(StaffRefreshTokenState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = "platform",
            RecordType = AggregateRecordTypes.StaffRefreshToken,
            RecordId = state.Id,
            OwnerId = state.UserId,
            Status = state.RevokedAt is null ? "active" : "revoked",
            Scope = state.FamilyId.ToString("N"),
            NaturalKey = state.TokenHash,
            LookupKey = state.TokenHash,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.RevokedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static StaffRefreshTokenState ToStaffRefreshToken(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<StaffRefreshTokenState>(record.Payload);
    }

    public static AggregateRecord ToRecord(CustomerConsentState state, Guid id)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.CustomerConsent,
            RecordId = id,
            OwnerId = state.CustomerId,
            Status = "accepted",
            Scope = state.Kind,
            CreatedAt = state.AcceptedAt,
            UpdatedAt = state.AcceptedAt,
            Payload = Serialize(state),
        };
    }

    public static CustomerConsentState ToConsent(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<CustomerConsentState>(record.Payload);
    }

    public static AggregateRecord ToRecord(InAppNotificationState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.InAppNotification,
            RecordId = state.Id,
            OwnerId = state.OwnerId,
            Status = state.ReadAt is null ? "unread" : "read",
            Scope = state.OwnerType,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.ReadAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static InAppNotificationState ToInAppNotification(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<InAppNotificationState>(record.Payload);
    }

    public static AggregateRecord ToRecord(TenantDomainState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.TenantDomain,
            RecordId = StableId(state.Host),
            Status = state.VerifiedAt is null ? "pending" : "verified",
            NaturalKey = state.Host,
            LookupKey = state.Host,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.VerifiedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static AggregateRecord ToRecord(SmsBlocklistState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.SmsBlocklist,
            RecordId = StableId($"sms-blocklist|{state.TenantCode}|{state.PhoneNumber}"),
            Status = "blocked",
            NaturalKey = state.PhoneNumber,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static SmsBlocklistState ToSmsBlocklist(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<SmsBlocklistState>(record.Payload);
    }

    public static AggregateRecord ToRecord(FeatureFlagState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.FeatureFlag,
            RecordId = StableId($"feature-flag|{state.TenantCode}|{state.Key}"),
            Status = state.Enabled ? "enabled" : "disabled",
            NaturalKey = state.Key,
            CreatedAt = state.UpdatedAt,
            UpdatedAt = state.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static FeatureFlagState ToFeatureFlag(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<FeatureFlagState>(record.Payload);
    }

    public static TenantDomainState ToTenantDomain(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<TenantDomainState>(record.Payload);
    }

    public static AggregateRecord ToRecord(CaseNoteState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.CaseNote,
            RecordId = state.Id,
            ParentId = StableId(state.OrderId),
            OwnerId = state.AuthorId,
            Status = "created",
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static CaseNoteState ToCaseNote(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<CaseNoteState>(record.Payload);
    }

    public static AggregateRecord ToRecord(SavedVehicleState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.SavedVehicle,
            RecordId = state.Id,
            OwnerId = state.CustomerId,
            Status = "active",
            NaturalKey = state.Plate,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static SavedVehicleState ToSavedVehicle(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<SavedVehicleState>(record.Payload);
    }

    public static AggregateRecord ToRecord(RejectionReasonState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.RejectionReason,
            RecordId = state.Id,
            Status = state.Active ? "active" : "inactive",
            NaturalKey = state.Code,
            Scope = state.Code,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static RejectionReasonState ToRejectionReason(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<RejectionReasonState>(record.Payload);
    }

    public static AggregateRecord ToRecord(NotificationPreferenceState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.NotificationPreference,
            RecordId = state.Id,
            OwnerId = state.OwnerId,
            Status = "active",
            Scope = state.OwnerType,
            NaturalKey = $"{state.OwnerType}:{state.OwnerId:N}",
            CreatedAt = state.UpdatedAt,
            UpdatedAt = state.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static NotificationPreferenceState ToNotificationPreference(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<NotificationPreferenceState>(record.Payload);
    }

    public static AggregateRecord ToRecord(NotificationTemplateState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.NotificationTemplate,
            RecordId = state.Id,
            Status = state.Active ? "active" : "inactive",
            NaturalKey = $"{state.Key}:{state.Channel}:v{state.Version}",
            Scope = state.Channel,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static NotificationTemplateState ToNotificationTemplate(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<NotificationTemplateState>(record.Payload);
    }

    public static AggregateRecord ToRecord(PreservationCertificateState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.PreservationCertificate,
            RecordId = state.Id,
            Status = "issued",
            NaturalKey = state.Code,
            LookupKey = state.VerificationCode,
            CreatedAt = state.IssuedAt,
            UpdatedAt = state.IssuedAt,
            Payload = Serialize(state),
        };
    }

    public static PreservationCertificateState ToPreservationCertificate(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<PreservationCertificateState>(record.Payload);
    }

    public static AggregateRecord ToRecord(RefundRequestState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.RefundRequest,
            RecordId = state.Id,
            Status = state.Status,
            NaturalKey = state.InvoiceId.ToString("N"),
            LookupKey = state.Id.ToString("N"),
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.ReviewedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static RefundRequestState ToRefundRequestState(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<RefundRequestState>(record.Payload);
    }

    public static AggregateRecord ToRecord(DataSubjectRequestState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.DataSubjectRequest,
            RecordId = state.Id,
            OwnerId = state.CustomerId,
            Status = state.Status,
            NaturalKey = state.Kind,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.ProcessedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static DataSubjectRequestState ToDataSubjectRequestState(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<DataSubjectRequestState>(record.Payload);
    }

    public static AggregateRecord ToRecord(ApiKeyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new AggregateRecord
        {
            TenantCode = state.TenantCode,
            RecordType = AggregateRecordTypes.ApiKey,
            RecordId = state.Id,
            Status = state.Active ? "active" : "revoked",
            NaturalKey = state.KeyPrefix,
            LookupKey = state.KeyPrefix,
            CreatedAt = state.CreatedAt,
            UpdatedAt = state.RevokedAt ?? state.LastUsedAt ?? state.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static ApiKeyState ToApiKeyState(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Deserialize<ApiKeyState>(record.Payload);
    }

    public static AggregateRecord ToRecord(InstallmentPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var state = new InstallmentPlanState
        {
            Id = plan.Id,
            TenantCode = plan.TenantCode,
            Name = plan.Name,
            NumberOfInstallments = plan.NumberOfInstallments,
            IntervalDays = plan.IntervalDays,
            DownPaymentPercent = plan.DownPaymentPercent,
            InterestRatePercent = plan.InterestRatePercent,
            MinAmount = plan.MinAmount,
            MaxAmount = plan.MaxAmount,
            IsActive = plan.IsActive,
            CreatedAt = plan.CreatedAt,
            UpdatedAt = plan.UpdatedAt,
        };
        return new AggregateRecord
        {
            TenantCode = plan.TenantCode,
            RecordType = AggregateRecordTypes.InstallmentPlan,
            RecordId = plan.Id,
            Status = plan.IsActive ? "active" : "inactive",
            NaturalKey = plan.Name,
            CreatedAt = plan.CreatedAt,
            UpdatedAt = plan.UpdatedAt,
            Payload = Serialize(state),
        };
    }

    public static InstallmentPlan ToInstallmentPlan(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<InstallmentPlanState>(record.Payload);
        return InstallmentPlan.Restore(
            state.Id,
            state.TenantCode,
            state.Name,
            state.NumberOfInstallments,
            state.IntervalDays,
            state.DownPaymentPercent,
            state.InterestRatePercent,
            state.MinAmount,
            state.MaxAmount,
            state.IsActive,
            state.CreatedAt,
            state.UpdatedAt);
    }

    public static AggregateRecord ToRecord(Installment installment)
    {
        ArgumentNullException.ThrowIfNull(installment);
        var state = new InstallmentState
        {
            Id = installment.Id,
            TenantCode = installment.TenantCode,
            PlanId = installment.PlanId,
            OrderId = installment.OrderId,
            Number = installment.Number,
            DueDate = installment.DueDate,
            Amount = installment.Amount,
            Status = installment.Status.ToString(),
            PaidAt = installment.PaidAt,
            ReferenceId = installment.ReferenceId,
            CreatedAt = installment.CreatedAt,
        };
        return new AggregateRecord
        {
            TenantCode = installment.TenantCode,
            RecordType = AggregateRecordTypes.Installment,
            RecordId = installment.Id,
            ParentId = AggregateMappings.StableId(installment.OrderId),
            Status = installment.Status.ToString(),
            Scope = installment.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            CreatedAt = installment.CreatedAt,
            UpdatedAt = installment.PaidAt ?? installment.CreatedAt,
            Payload = Serialize(state),
        };
    }

    public static Installment ToInstallment(AggregateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var state = Deserialize<InstallmentState>(record.Payload);
        var status = Enum.TryParse<InstallmentStatus>(state.Status, true, out var parsed) ? parsed : InstallmentStatus.Pending;
        return Installment.Restore(
            state.Id,
            state.TenantCode,
            state.PlanId,
            state.OrderId,
            state.Number,
            state.DueDate,
            state.Amount,
            status,
            state.PaidAt,
            state.ReferenceId,
            state.CreatedAt);
    }
}
