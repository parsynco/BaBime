namespace InsuHub.Infrastructure.Persistence;

/// <summary>
/// Durable, tenant-scoped snapshot of a business aggregate.
/// The payload is JSON produced by the infrastructure state mappers; the indexed columns exist so
/// list/lookup queries do not need to scan the tenant's whole record set.
/// </summary>
public sealed class AggregateRecord
{
    public string TenantCode { get; set; } = string.Empty;

    public string RecordType { get; set; } = string.Empty;

    public Guid RecordId { get; set; }

    /// <summary>Customer or staff user that owns the record, when applicable.</summary>
    public Guid? OwnerId { get; set; }

    /// <summary>Parent aggregate id (for example the inquiry of a quote set).</summary>
    public Guid? ParentId { get; set; }

    public string? Status { get; set; }

    /// <summary>Secondary discriminator such as company code or document type.</summary>
    public string? Scope { get; set; }

    /// <summary>Unique business key such as policy number or idempotency key within the scope.</summary>
    public string? NaturalKey { get; set; }

    /// <summary>Non-unique external key such as a payment gateway authority.</summary>
    public string? LookupKey { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string Payload { get; set; } = "{}";
}

/// <summary>Stable record type names used by <see cref="AggregateRecord"/>.</summary>
public static class AggregateRecordTypes
{
    public const string Inquiry = "inquiry";
    public const string QuoteSet = "quote_set";
    public const string Quote = "quote";
    public const string Order = "order";
    public const string Payment = "payment";
    public const string Policy = "policy";
    public const string PolicyDocument = "policy_document";
    public const string DiscountTransfer = "discount_transfer";
    public const string DiscountDocument = "discount_document";
    public const string CustomerUser = "customer_user";
    public const string CustomerOtp = "customer_otp";
    public const string CustomerOtpWindow = "customer_otp_window";
    public const string CustomerRefreshToken = "customer_refresh_token";
    public const string StaffDeviceOtp = "staff_device_otp";
    public const string StaffLoginAttempt = "staff_login_attempt";
    public const string StaffPasswordReset = "staff_password_reset";
    public const string StaffRefreshToken = "staff_refresh_token";
    public const string CustomerConsent = "customer_consent";
    public const string InAppNotification = "in_app_notification";
    public const string TenantDomain = "tenant_domain";
    public const string FeatureFlag = "feature_flag";
    public const string SmsBlocklist = "sms_blocklist";
    public const string ReportExport = "report_export";
    public const string CaseNote = "case_note";
    public const string SavedVehicle = "saved_vehicle";
    public const string RejectionReason = "rejection_reason";
    public const string NotificationPreference = "notification_preference";
    public const string PreservationCertificate = "preservation_certificate";
    public const string ApiKey = "api_key";
    public const string RefundRequest = "refund_request";
    public const string CorrectiveInvoice = "corrective_invoice";
    public const string MaintenanceJob = "maintenance_job";
    public const string DataSubjectRequest = "data_subject_request";
    public const string InstallmentPlan = "installment_plan";
    public const string Installment = "installment";
    public const string NotificationTemplate = "notification_template";
    public const string TenantExport = "tenant_export";
}

/// <summary>Durable background job used by the inquiry executor and scheduled maintenance.</summary>
public sealed class BackgroundJobRecord
{
    public Guid Id { get; set; }

    public string? TenantCode { get; set; }

    public string JobType { get; set; } = string.Empty;

    public string Payload { get; set; } = "{}";

    public string Status { get; set; } = BackgroundJobStatus.Pending;

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string? LastError { get; set; }

    public string? DedupeKey { get; set; }
}

public static class BackgroundJobStatus
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Failed = "failed";
}

/// <summary>Per-tenant monotonic counter (order numbers, transfer request numbers).</summary>
public sealed class BusinessCounter
{
    public string TenantCode { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public long Value { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
