using InsuHub.Application.DiscountTransfers;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace InsuHub.Web.Api;

public static class PreservationCertificateEndpoints
{
    public static IEndpointRouteBuilder MapPreservationCertificateEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/preservation-certificates")
            .RequireAuthorization(StaffPolicies.PlatformAdmin);

        group.MapPost("/", async (
            [FromBody] IssuePreservationCertificateRequest request,
            IPreservationCertificateService service,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.VehiclePlate) || string.IsNullOrWhiteSpace(request.OwnerNationalId))
            {
                return Results.BadRequest(new { error = new { code = "INVALID_INPUT", message = "پلاک و کد ملی الزامی است." } });
            }

            var cert = await service.IssueAsync(
                request.TenantCode ?? "platform",
                request.VehiclePlate,
                request.OwnerNationalId,
                request.DiscountPercent,
                cancellationToken).ConfigureAwait(false);

            return Results.Ok(new
            {
                id = cert.Id,
                code = cert.Code,
                verificationCode = cert.VerificationCode,
                issuedAt = cert.IssuedAt,
            });
        });

        group.MapGet("/{code}", async (
            string code,
            IPreservationCertificateService service,
            CancellationToken cancellationToken) =>
        {
            var cert = await service.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
            if (cert is null)
            {
                return Results.NotFound(new { error = new { code = "CERTIFICATE_NOT_FOUND", message = "گواهی یافت نشد." } });
            }

            return Results.Ok(new
            {
                id = cert.Id,
                code = cert.Code,
                verificationCode = cert.VerificationCode,
                vehiclePlate = cert.VehiclePlate,
                ownerNationalId = cert.OwnerNationalId,
                discountPercent = cert.DiscountPercent,
                issuedAt = cert.IssuedAt,
            });
        });

        group.MapGet("/{code}/pdf", async (
            string code,
            IPreservationCertificateService service,
            CancellationToken cancellationToken) =>
        {
            var cert = await service.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
            if (cert is null)
            {
                return Results.NotFound();
            }

            QuestPDF.Settings.License = LicenseType.Community;
            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2, Unit.Centimetre);
                    page.ContentFromRightToLeft();
                    page.DefaultTextStyle(t => t.FontSize(11));
                    page.Content().Column(column =>
                    {
                        column.Spacing(8);
                        column.Item().Text("گواهی حفظ تخفیف عدم خسارت").FontSize(16).Bold();
                        column.Item().Text($"کد گواهی: {cert.Code}");
                        column.Item().Text($"کد استعلام: {cert.VerificationCode}");
                        column.Item().Text($"پلاک: {cert.VehiclePlate}");
                        column.Item().Text($"کد ملی مالک: {cert.OwnerNationalId}");
                        column.Item().Text($"درصد تخفیف حفظ‌شده: {cert.DiscountPercent}٪");
                        column.Item().Text($"تاریخ صدور: {cert.IssuedAt:yyyy/MM/dd}");
                    });
                });
            });

            var bytes = document.GeneratePdf();
            return Results.File(bytes, "application/pdf", $"preservation-{cert.Code}.pdf");
        });

        group.MapGet("/verify/{verificationCode}", async (
            string verificationCode,
            IPreservationCertificateService service,
            CancellationToken cancellationToken) =>
        {
            var cert = await service.FindByVerificationCodeAsync(verificationCode, cancellationToken).ConfigureAwait(false);
            if (cert is null)
            {
                return Results.NotFound(new { error = new { code = "CERTIFICATE_NOT_FOUND", message = "گواهی یافت نشد." } });
            }

            return Results.Ok(new
            {
                code = cert.Code,
                vehiclePlate = cert.VehiclePlate,
                discountPercent = cert.DiscountPercent,
                issuedAt = cert.IssuedAt,
            });
        });

        return app;
    }
}

public sealed record IssuePreservationCertificateRequest(
    string? TenantCode,
    string VehiclePlate,
    string OwnerNationalId,
    int DiscountPercent);
