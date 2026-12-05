using System.Globalization;
using InsuHub.Application.Auditing;
using InsuHub.Application.DiscountTransfers;
using InsuHub.Application.Platform;
using InsuHub.Domain.DiscountTransfers;
using InsuHub.Domain.Inquiries;
using Microsoft.Extensions.Logging;

namespace InsuHub.Infrastructure.DiscountTransfers;

/// <summary>
/// (S8).
/// Rule Engine.
/// </summary>
public sealed class DiscountTransferService(
    IDiscountTransferStore store,
    ITransferorDiscountProvider transferorProvider,
    IRelationshipVerifier relationshipVerifier,
    IDiscountTransferRuleProvider ruleProvider,
    DiscountTransferOptions options,
    IFeatureFlagService featureFlags,
    TimeProvider timeProvider,
    IAuditLog audit,
    ILogger<DiscountTransferService> logger) : IDiscountTransferService
{
    public async Task<DiscountTransferPrecheckResult> PrecheckAsync(
        DiscountTransferPrecheckCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!await featureFlags.IsEnabledAsync(command.TenantCode, FeatureFlagKeys.DiscountTransfer, cancellationToken)
            .ConfigureAwait(false))
        {
            return DiscountTransferPrecheckResult.Fail(
                DiscountTransferFailure.Disabled,
                "MODULE_DISABLED",
                "ماژول انتقال تخفیف برای این کارگزاری غیرفعال است.");
        }

        var currentYear = CurrentVehicleYear();
        if (!TryNormalize(
                command.TenantCode,
                command.CompanyCode,
                command.TransferorNationalId,
                command.ReceiverNationalId,
                command.Relationship,
                command.SourcePlate,
                command.TargetPlate,
                command.TargetVehicleCategory,
                command.TargetVehicleYear,
                command.TargetVehicleValue,
                command.TargetClaimCount,
                currentYear,
                out var input,
                out var errorCode,
                out var errorMessage))
        {
            return DiscountTransferPrecheckResult.Fail(
                DiscountTransferFailure.InvalidInput, errorCode!, errorMessage!);
        }

        var resolved = await ResolveAsync(input, cancellationToken);
        if (resolved.Rules is null)
        {
            return DiscountTransferPrecheckResult.Fail(
                DiscountTransferFailure.CompanyNotFound, "COMPANY_NOT_FOUND", "شرکت بیمه انتخاب‌شده برای انتقال تخفیف پیکربندی نشده است.");
        }

        var evaluation = DiscountTransferEvaluator.Evaluate(
            BuildEvaluationInput(input, resolved),
            resolved.Rules);

        return DiscountTransferPrecheckResult.Ok(evaluation, resolved.Rules);
    }

    public async Task<DiscountTransferCreateResult> CreateAsync(
        DiscountTransferCreateCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!await featureFlags.IsEnabledAsync(command.TenantCode, FeatureFlagKeys.DiscountTransfer, cancellationToken)
            .ConfigureAwait(false))
        {
            return DiscountTransferCreateResult.Fail(
                DiscountTransferFailure.Disabled,
                "MODULE_DISABLED",
                "ماژول انتقال تخفیف برای این کارگزاری غیرفعال است.");
        }

        if (!command.LegalAccepted)
        {
            return DiscountTransferCreateResult.Fail(
                DiscountTransferFailure.InvalidInput,
                "LEGAL_ACCEPTANCE_REQUIRED",
                "پیش از ثبت درخواست، هشدار حقوقی انتقال تخفیف را تأیید کنید.");
        }

        var currentYear = CurrentVehicleYear();
        if (!TryNormalize(
                command.TenantCode,
                command.CompanyCode,
                command.TransferorNationalId,
                command.ReceiverNationalId,
                command.Relationship,
                command.SourcePlate,
                command.TargetPlate,
                command.TargetVehicleCategory,
                command.TargetVehicleYear,
                command.TargetVehicleValue,
                command.TargetClaimCount,
                currentYear,
                out var input,
                out var errorCode,
                out var errorMessage))
        {
            return DiscountTransferCreateResult.Fail(
                DiscountTransferFailure.InvalidInput, errorCode!, errorMessage!);
        }

        var resolved = await ResolveAsync(input, cancellationToken);
        if (resolved.Rules is null)
        {
            return DiscountTransferCreateResult.Fail(
                DiscountTransferFailure.CompanyNotFound, "COMPANY_NOT_FOUND", "شرکت بیمه انتخاب‌شده برای انتقال تخفیف پیکربندی نشده است.");
        }

        var active = await store.FindActiveAsync(command.TenantCode, input.TransferorNationalId, cancellationToken);
        if (active is not null)
        {
            return DiscountTransferCreateResult.Fail(
                DiscountTransferFailure.ActiveRequestExists,
                "ACTIVE_TRANSFER_EXISTS",
                "درخواست انتقال فعال موجود است؛ تا تعیین تکلیف آن، درخواست جدید ثبت نمی‌شود.");
        }

        var evaluation = DiscountTransferEvaluator.Evaluate(
            BuildEvaluationInput(input, resolved),
            resolved.Rules);

        if (!evaluation.Eligible)
        {
            return DiscountTransferCreateResult.Fail(
                DiscountTransferFailure.NotEligible,
                evaluation.RejectionReasonCode ?? "DISCOUNT_TRANSFER_NOT_ELIGIBLE",
                evaluation.FailedCheck?.Message ?? "شرایط انتقال تخفیف برقرار نیست.",
                evaluation);
        }

        var now = timeProvider.GetUtcNow();
        var requestNo = await store.NextRequestNumberAsync(command.TenantCode, cancellationToken);
        var requiredDocuments = input.Relationship == TransferRelationship.OwnerDeath
            ? resolved.Rules.RequiredDocuments
                .Concat(["death_certificate", "inheritance_document"])
                .Distinct(StringComparer.Ordinal)
                .ToArray()
            : resolved.Rules.RequiredDocuments;
        var request = new DiscountTransferRequest(
            Guid.NewGuid(),
            requestNo,
            command.TenantCode,
            command.CustomerId,
            resolved.Rules.CompanyCode,
            input.TransferorNationalId,
            input.ReceiverNationalId,
            input.Relationship,
            resolved.Verification.Verified,
            resolved.Verification.Method,
            input.SourcePlate,
            input.TargetPlate,
            input.TargetCategory,
            input.TargetVehicleYear,
            input.TargetVehicleValue,
            input.TargetClaimCount,
            resolved.Transferor!.DiscountPercent,
            evaluation.DiscountPercent,
            resolved.Rules.Code,
            resolved.Rules.Version,
            evaluation.Checks,
            requiredDocuments,
            now,
            now,
            now + options.Expiry);

        if (!await store.TryAddAsync(request, cancellationToken))
        {
            return DiscountTransferCreateResult.Fail(
                DiscountTransferFailure.ActiveRequestExists,
                "ACTIVE_TRANSFER_EXISTS",
                "درخواست انتقال فعال موجود است؛ تا تعیین تکلیف آن، درخواست جدید ثبت نمی‌شود.");
        }

        await audit.RecordAsync(
            new AuditEntry(
                "discount_transfer.created",
                $"درخواست انتقال تخفیف {request.RequestNo} برای شرکت {request.CompanyCode} با تخفیف {request.DiscountPercent}٪ ثبت شد.",
                TenantCode: command.TenantCode,
                ActorId: command.CustomerId,
                EntityType: "discount_transfer",
                EntityId: request.Id.ToString()),
            cancellationToken);

        LogCreated(logger, request.Id, request.RequestNo, request.DiscountPercent);

        return DiscountTransferCreateResult.Ok(request);
    }

    public async Task<DiscountTransferRequest?> GetAsync(
        string tenantCode,
        Guid customerId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var request = await store.FindAsync(tenantCode, requestId, cancellationToken);
        return request is not null && request.CustomerId == customerId ? request : null;
    }

    public Task<IReadOnlyList<DiscountTransferRequest>> ListAsync(
        string tenantCode,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        store.ListForCustomerAsync(tenantCode, customerId, cancellationToken);

    private async Task<ResolvedInputs> ResolveAsync(NormalizedInput input, CancellationToken cancellationToken)
    {
        var rules = await ruleProvider.GetAsync(input.CompanyCode, cancellationToken);
        if (rules is null)
        {
            return new ResolvedInputs(rules, null, new RelationshipVerification(false, RelationshipVerificationMethod.None));
        }

        var transferor = await transferorProvider.GetAsync(
            new TransferorDiscountRequest(input.TenantCode, input.TransferorNationalId, input.SourcePlate),
            cancellationToken);

        var verification = input.Relationship == TransferRelationship.Self
            ? new RelationshipVerification(true, RelationshipVerificationMethod.None)
            : await relationshipVerifier.VerifyAsync(
                input.TenantCode,
                input.TransferorNationalId,
                input.ReceiverNationalId,
                input.Relationship,
                cancellationToken);

        return new ResolvedInputs(rules, transferor, verification);
    }

    private DiscountTransferEvaluationInput BuildEvaluationInput(
        NormalizedInput input,
        ResolvedInputs resolved) =>
        new(
            input.Relationship,
            resolved.Verification.Verified,
            resolved.Verification.Method,
            input.TargetCategory,
            input.TargetVehicleYear,
            input.TargetVehicleValue,
            input.TargetClaimCount,
            CurrentVehicleYear(),
            resolved.Transferor,
            HasActiveRequest: false);

    private int CurrentVehicleYear()
    {
        var year = new PersianCalendar().GetYear(timeProvider.GetUtcNow().UtcDateTime);
        return year >= 1300 ? year : 1404;
    }

    private static bool TryNormalize(
        string tenantCode,
        string? companyCode,
        string? transferorNationalId,
        string? receiverNationalId,
        string? relationship,
        string? sourcePlate,
        string? targetPlate,
        string? targetCategory,
        int targetYear,
        long targetValue,
        int targetClaimCount,
        int currentYear,
        out NormalizedInput input,
        out string? errorCode,
        out string? errorMessage)
    {
        input = default!;
        errorCode = null;
        errorMessage = null;

        var transferor = InquiryInput.Digits(transferorNationalId);
        if (transferor.Length != 10)
        {
            errorCode = "TRANSFEROR_NATIONAL_ID_INVALID";
            errorMessage = "کد ملی انتقال‌دهنده باید ۱۰ رقم باشد.";
            return false;
        }

        var receiver = InquiryInput.Digits(receiverNationalId);
        if (receiver.Length != 10)
        {
            errorCode = "RECEIVER_NATIONAL_ID_INVALID";
            errorMessage = "کد ملی گیرنده باید ۱۰ رقم باشد.";
            return false;
        }

        if (!Enum.TryParse<TransferRelationship>(relationship, ignoreCase: true, out var parsedRelationship)
            || !Enum.IsDefined(parsedRelationship))
        {
            errorCode = "RELATIONSHIP_INVALID";
            errorMessage = "نسبت باید یکی از خود، همسر، والد، فرزند یا انتقال پس از فوت مالک باشد.";
            return false;
        }

        var source = InquiryInput.NormalizePlate(sourcePlate);
        if (source.Length < 7)
        {
            errorCode = "SOURCE_PLATE_INVALID";
            errorMessage = "پلاک خودروی مبدأ معتبر نیست.";
            return false;
        }

        var target = InquiryInput.NormalizePlate(targetPlate);
        if (target.Length < 7)
        {
            errorCode = "TARGET_PLATE_INVALID";
            errorMessage = "پلاک خودروی مقصد معتبر نیست.";
            return false;
        }

        var category = (targetCategory ?? string.Empty).Trim().ToLowerInvariant();
        if (category.Length is 0 or > 40)
        {
            errorCode = "TARGET_VEHICLE_CATEGORY_INVALID";
            errorMessage = "گروه خودروی مقصد را انتخاب کنید.";
            return false;
        }

        if (targetYear < 1300 || targetYear > currentYear + 1)
        {
            errorCode = "TARGET_VEHICLE_YEAR_INVALID";
            errorMessage = "سال ساخت خودروی مقصد معتبر نیست.";
            return false;
        }

        if (targetValue <= 0)
        {
            errorCode = "TARGET_VEHICLE_VALUE_INVALID";
            errorMessage = "ارزش خودروی مقصد باید بیشتر از صفر باشد.";
            return false;
        }

        if (targetClaimCount < 0)
        {
            errorCode = "TARGET_CLAIM_COUNT_INVALID";
            errorMessage = "تعداد خسارت‌های خودروی مقصد معتبر نیست.";
            return false;
        }

        var company = (companyCode ?? string.Empty).Trim().ToLowerInvariant();
        if (company.Length == 0)
        {
            errorCode = "COMPANY_NOT_FOUND";
            errorMessage = "شرکت بیمه انتخاب‌شده برای انتقال تخفیف پیکربندی نشده است.";
            return false;
        }

        input = new NormalizedInput(
            tenantCode,
            company,
            transferor,
            receiver,
            parsedRelationship,
            source,
            target,
            category,
            targetYear,
            targetValue,
            targetClaimCount);
        return true;
    }

    private static void LogCreated(
        ILogger logger,
        Guid requestId,
        long requestNo,
        int discountPercent) =>
        LoggerMessage.Define<Guid, long, int>(
            LogLevel.Information,
            new EventId(5040, "DiscountTransferCreated"),
            "Discount transfer {RequestId} #{RequestNo} created with {DiscountPercent}% discount.")(
            logger, requestId, requestNo, discountPercent, null);

    private sealed record NormalizedInput(
        string TenantCode,
        string CompanyCode,
        string TransferorNationalId,
        string ReceiverNationalId,
        TransferRelationship Relationship,
        string SourcePlate,
        string TargetPlate,
        string TargetCategory,
        int TargetVehicleYear,
        long TargetVehicleValue,
        int TargetClaimCount);

    private sealed record ResolvedInputs(
        DiscountTransferRuleSet? Rules,
        TransferorDiscountProfile? Transferor,
        RelationshipVerification Verification);
}
