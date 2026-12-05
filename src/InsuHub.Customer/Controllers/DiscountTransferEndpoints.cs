using System.Security.Claims;
using InsuHub.Application.DiscountTransfers;
using Microsoft.AspNetCore.Mvc;
using InsuHub.Domain.DiscountTransfers;
using InsuHub.Infrastructure.Identity;

namespace InsuHub.Web.Api;

/// <summary>
/// API S8.
/// claim precheck.
/// </summary>
public static class DiscountTransferEndpoints
{
    public static IEndpointRouteBuilder MapDiscountTransferEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/v1/discount-transfers").RequireAuthorization("Customer");

        group.MapGet(string.Empty, async (
            ClaimsPrincipal user,
            IDiscountTransferService service,
            IDiscountTransferDocumentService documentService,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var requests = await service.ListAsync(tenantCode, customerId, ct);
            var items = new List<object>(requests.Count);
            foreach (var request in requests)
            {
                var requestDocuments = await documentService.ListAsync(tenantCode, customerId, request.Id, ct)
                    ?? [];
                items.Add(MapRequest(request, requestDocuments));
            }

            return Results.Ok(new { data = items });
        });

        group.MapPost("/precheck", async (
            DiscountTransferPrecheckRequest body,
            ClaimsPrincipal user,
            IDiscountTransferService service,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var result = await service.PrecheckAsync(
                new DiscountTransferPrecheckCommand(
                    tenantCode,
                    customerId,
                    body.CompanyCode ?? string.Empty,
                    body.TransferorNationalId ?? string.Empty,
                    body.ReceiverNationalId ?? string.Empty,
                    body.Relationship ?? string.Empty,
                    body.SourcePlate ?? string.Empty,
                    body.TargetPlate ?? string.Empty,
                    body.TargetVehicleCategory ?? string.Empty,
                    body.TargetVehicleYear,
                    body.TargetVehicleValue,
                    body.TargetClaimCount),
                ct);

            return result.Succeeded
                ? Results.Ok(new { data = MapEvaluation(result.Evaluation!, result.RuleSet!) })
                : Failure(result.Failure, result.ErrorCode, result.ErrorMessage);
        });

        group.MapPost(string.Empty, async (
            DiscountTransferCreateRequest body,
            ClaimsPrincipal user,
            IDiscountTransferService service,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var result = await service.CreateAsync(
                new DiscountTransferCreateCommand(
                    tenantCode,
                    customerId,
                    body.CompanyCode ?? string.Empty,
                    body.TransferorNationalId ?? string.Empty,
                    body.ReceiverNationalId ?? string.Empty,
                    body.Relationship ?? string.Empty,
                    body.SourcePlate ?? string.Empty,
                    body.TargetPlate ?? string.Empty,
                    body.TargetVehicleCategory ?? string.Empty,
                    body.TargetVehicleYear,
                    body.TargetVehicleValue,
                    body.TargetClaimCount,
                    body.LegalAccepted),
                ct);

            return result.Succeeded
                ? Results.Created(
                    $"/api/v1/discount-transfers/{result.Request!.Id}",
                    new { data = MapRequest(result.Request!, []) })
                : Failure(result.Failure, result.ErrorCode, result.ErrorMessage, result.Evaluation);
        });

        group.MapGet("/{requestId:guid}", async (
            Guid requestId,
            ClaimsPrincipal user,
            IDiscountTransferService service,
            IDiscountTransferDocumentService documentService,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var request = await service.GetAsync(tenantCode, customerId, requestId, ct);
            if (request is null)
            {
                return Results.Json(
                    new { error = new { code = "DISCOUNT_TRANSFER_NOT_FOUND", message = "درخواست انتقال تخفیف یافت نشد." } },
                    statusCode: StatusCodes.Status404NotFound);
            }

            var requestDocuments = await documentService.ListAsync(tenantCode, customerId, requestId, ct) ?? [];
            return Results.Ok(new { data = MapRequest(request, requestDocuments) });
        });

        group.MapPost("/{requestId:guid}/documents/presign", async (
            Guid requestId,
            DiscountDocumentPresignRequest body,
            ClaimsPrincipal user,
            IDiscountTransferDocumentService documentService,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var result = await documentService.PresignAsync(
                new DiscountDocumentPresignCommand(
                    tenantCode,
                    customerId,
                    requestId,
                    body.DocumentType ?? string.Empty,
                    body.FileName ?? string.Empty,
                    body.ContentType,
                    body.SizeBytes),
                ct);

            return result.Succeeded
                ? Results.Ok(new
                {
                    data = new
                    {
                        method = "PUT",
                        uploadUrl = $"/api/v1/discount-transfers/documents/upload/{result.Token}",
                        expiresAt = result.ExpiresAt,
                        declaredSizeBytes = body.SizeBytes,
                    },
                })
                : DocumentFailure(result.Failure, result.ErrorCode, result.ErrorMessage);
        });

        group.MapPut("/documents/upload/{token}", async (
            string token,
            HttpRequest request,
            ClaimsPrincipal user,
            IDiscountTransferDocumentService documentService,
            IDiscountDocumentUploadTicketService ticketService,
            CancellationToken ct) =>
        {
            var ticket = ticketService.Validate(token);
            if (ticket is null || !TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Results.Json(
                    new { error = new { code = "UPLOAD_TICKET_INVALID", message = "لینک بارگذاری معتبر یا منقضی شده است." } },
                    statusCode: StatusCodes.Status404NotFound);
            }

            if (!string.Equals(ticket.TenantCode, tenantCode, StringComparison.Ordinal)
                || ticket.CustomerId != customerId)
            {
                return Results.Json(
                    new { error = new { code = "UPLOAD_TICKET_INVALID", message = "لینک بارگذاری معتبر یا منقضی شده است." } },
                    statusCode: StatusCodes.Status404NotFound);
            }

            if (request.ContentLength is { } length && length > ticket.SizeBytes)
            {
                return DocumentFailure(
                    DiscountDocumentFailure.TooLarge,
                    "DOCUMENT_TOO_LARGE",
                    "حجم مدرک بیشتر از مقدار اعلام‌شده در لینک بارگذاری است.");
            }

            var result = await documentService.UploadAsync(
                new DiscountDocumentUploadCommand(
                    ticket.TenantCode,
                    ticket.CustomerId,
                    ticket.RequestId,
                    ticket.DocumentType,
                    ticket.FileName,
                    ticket.DeclaredContentType,
                    ticket.SizeBytes,
                    request.Body),
                ct);

            return result.Succeeded
                ? Results.Created(
                    $"/api/v1/discount-transfers/{ticket.RequestId}/documents/{result.Document!.Id}",
                    new
                    {
                        data = new
                        {
                            document = MapDocument(result.Document),
                            status = result.Request!.Status.ToString().ToLowerInvariant(),
                            version = result.Request.Version,
                            awaitingMoreDocuments = result.AwaitingMoreDocuments,
                        },
                    })
                : DocumentFailure(result.Failure, result.ErrorCode, result.ErrorMessage);
        }).DisableAntiforgery();

        group.MapPost("/{requestId:guid}/documents", async (
            Guid requestId,
            IFormFile file,
            [FromForm] string? documentType,
            ClaimsPrincipal user,
            IDiscountTransferDocumentService documentService,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            await using var stream = file.OpenReadStream();
            var result = await documentService.UploadAsync(
                new DiscountDocumentUploadCommand(
                    tenantCode,
                    customerId,
                    requestId,
                    documentType ?? string.Empty,
                    file.FileName,
                    file.ContentType,
                    file.Length,
                    stream),
                ct);

            return result.Succeeded
                ? Results.Created(
                    $"/api/v1/discount-transfers/{requestId}/documents/{result.Document!.Id}",
                    new
                    {
                        data = new
                        {
                            document = MapDocument(result.Document),
                            status = result.Request!.Status.ToString().ToLowerInvariant(),
                            version = result.Request.Version,
                            awaitingMoreDocuments = result.AwaitingMoreDocuments,
                        },
                    })
                : DocumentFailure(result.Failure, result.ErrorCode, result.ErrorMessage);
        }).DisableAntiforgery();

        group.MapGet("/{requestId:guid}/documents/{documentId:guid}", async (
            Guid requestId,
            Guid documentId,
            ClaimsPrincipal user,
            IDiscountTransferDocumentService documentService,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var result = await documentService.OpenAsync(tenantCode, customerId, requestId, documentId, ct);
            return result.Succeeded
                ? Results.File(
                    result.Content!.Content,
                    result.Content.ContentType,
                    result.Content.FileName)
                : DocumentFailure(result.Failure, result.ErrorCode, result.ErrorMessage);
        });

        return app;
    }

    private static object MapEvaluation(
        DiscountTransferEvaluation evaluation,
        DiscountTransferRuleSet ruleSet) => new
        {
            eligible = evaluation.Eligible,
            discountPercent = evaluation.DiscountPercent,
            rejectionReasonCode = evaluation.RejectionReasonCode,
            ruleSet = new { code = ruleSet.Code, version = ruleSet.Version, companyCode = ruleSet.CompanyCode },
            checks = evaluation.Checks.Select(MapCheck).ToArray(),
            requiredDocuments = ruleSet.RequiredDocuments,
        };

    private static object MapRequest(
        DiscountTransferRequest request,
        IReadOnlyList<InsuHub.Domain.DiscountTransfers.DiscountTransferDocument> documents) => new
        {
            id = request.Id,
            requestNo = request.RequestNo,
            status = request.Status.ToString().ToLowerInvariant(),
            version = request.Version,
            companyCode = request.CompanyCode,
            transferorNationalIdMasked = Mask(request.TransferorNationalId),
            receiverNationalIdMasked = Mask(request.ReceiverNationalId),
            relationship = request.Relationship.ToString().ToLowerInvariant(),
            relationshipVerified = request.RelationshipVerified,
            verificationMethod = request.VerificationMethod.ToString().ToLowerInvariant(),
            sourceVehiclePlate = request.SourceVehiclePlate,
            targetVehiclePlate = request.TargetVehiclePlate,
            targetVehicleCategory = request.TargetVehicleCategory,
            targetVehicleYear = request.TargetVehicleYear,
            targetVehicleValue = request.TargetVehicleValue,
            targetClaimCount = request.TargetClaimCount,
            transferorDiscountPercent = request.TransferorDiscountPercent,
            discountPercent = request.DiscountPercent,
            ruleSet = new { code = request.RuleSetCode, version = request.RuleSetVersion },
            checks = request.Checks.Select(MapCheck).ToArray(),
            requiredDocuments = request.RequiredDocuments,
            documents = documents.Select(MapDocument).ToArray(),
            rejectionReasonCode = request.RejectionReasonCode,
            rejectionReason = request.RejectionReason,
            reviewNote = request.ReviewNote,
            reviewerName = request.ReviewerName,
            reviewedAt = request.ReviewedAt,
            submittedAt = request.SubmittedAt,
            legalAcceptedAt = request.LegalAcceptedAt,
            createdAt = request.CreatedAt,
            expiresAt = request.ExpiresAt,
            events = request.Events.Select(e => new
            {
                type = e.Type,
                from = e.From?.ToString().ToLowerInvariant(),
                to = e.To.ToString().ToLowerInvariant(),
                at = e.At,
                actorType = e.ActorType,
            }),
        };

    private static object MapCheck(DiscountValidationCheck check) => new
    {
        rule = check.Rule,
        passed = check.Passed,
        message = check.Message,
        method = check.Method,
    };

    private static object MapDocument(InsuHub.Domain.DiscountTransfers.DiscountTransferDocument document) => new
    {
        id = document.Id,
        documentType = document.DocumentType,
        fileName = document.FileName,
        contentType = document.ContentType,
        sizeBytes = document.SizeBytes,
        scanStatus = document.ScanStatus.ToString().ToLowerInvariant(),
        ocrStatus = document.OcrStatus.ToString().ToLowerInvariant(),
        ocrFullName = document.OcrFullName,
        ocrBirthCertificateNo = document.OcrBirthCertificateNo,
        ocrConfidence = document.OcrConfidence,
        uploadedAt = document.UploadedAt,
    };

    private static IResult DocumentFailure(
        DiscountDocumentFailure failure,
        string? code,
        string? message)
    {
        var status = failure switch
        {
            DiscountDocumentFailure.NotFound => StatusCodes.Status404NotFound,
            DiscountDocumentFailure.InvalidState => StatusCodes.Status409Conflict,
            DiscountDocumentFailure.UnsupportedType => StatusCodes.Status415UnsupportedMediaType,
            DiscountDocumentFailure.TooLarge => StatusCodes.Status413PayloadTooLarge,
            DiscountDocumentFailure.Malware => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status400BadRequest,
        };

        return Results.Json(
            new { error = new { code, message } },
            statusCode: status);
    }

    private static string Mask(string nationalId) =>
        nationalId.Length <= 3
            ? nationalId
            : $"{new string('*', nationalId.Length - 3)}{nationalId[^3..]}";

    private static IResult Failure(
        DiscountTransferFailure failure,
        string? code,
        string? message,
        DiscountTransferEvaluation? evaluation = null)
    {
        var status = failure switch
        {
            DiscountTransferFailure.ActiveRequestExists => StatusCodes.Status409Conflict,
            DiscountTransferFailure.NotEligible => StatusCodes.Status422UnprocessableEntity,
            DiscountTransferFailure.NotFound => StatusCodes.Status404NotFound,
            DiscountTransferFailure.Disabled => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status400BadRequest,
        };

        return Results.Json(
            new
            {
                error = new { code, message },
                evaluation = evaluation is null
                    ? null
                    : new
                    {
                        eligible = evaluation.Eligible,
                        discountPercent = evaluation.DiscountPercent,
                        rejectionReasonCode = evaluation.RejectionReasonCode,
                        checks = evaluation.Checks.Select(MapCheck).ToArray(),
                    },
            },
            statusCode: status);
    }

    private static IResult Unauthorized() => Results.Json(
        new { error = new { code = "AUTH_UNAUTHORIZED", message = "احراز هویت نشده است." } },
        statusCode: StatusCodes.Status401Unauthorized);

    private static bool TryReadCaller(ClaimsPrincipal user, out string tenantCode, out Guid customerId)
    {
        tenantCode = user.FindFirstValue(CustomerJwtIssuer.TenantCodeClaim) ?? string.Empty;
        var idValue = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId);
    }
}

public sealed record DiscountDocumentPresignRequest(
    string? DocumentType,
    string? FileName,
    string? ContentType,
    long SizeBytes);

public sealed record DiscountTransferPrecheckRequest(
    string? CompanyCode,
    string? TransferorNationalId,
    string? ReceiverNationalId,
    string? Relationship,
    string? SourcePlate,
    string? TargetPlate,
    string? TargetVehicleCategory,
    int TargetVehicleYear,
    long TargetVehicleValue,
    int TargetClaimCount);

public sealed record DiscountTransferCreateRequest(
    string? CompanyCode,
    string? TransferorNationalId,
    string? ReceiverNationalId,
    string? Relationship,
    string? SourcePlate,
    string? TargetPlate,
    string? TargetVehicleCategory,
    int TargetVehicleYear,
    long TargetVehicleValue,
    int TargetClaimCount,
    bool LegalAccepted);
