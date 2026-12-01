using System.Security.Claims;
using Babimeh.Application.Policies;
using Babimeh.Domain.Inquiries;
using Babimeh.Domain.Policies;
using Babimeh.Infrastructure.Identity;

namespace Babimeh.Web.Api;

/// <summary>
/// API S6. /
/// (FR-POL-003) Object Storage.
/// </summary>
public static class PolicyEndpoints
{
    public static IEndpointRouteBuilder MapPolicyEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var customer = app.MapGroup("/api/v1").RequireAuthorization("Customer");

        customer.MapGet("/me/policies", async (
            ClaimsPrincipal user,
            IIssuanceService issuance,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var list = await issuance.ListAsync(tenantCode, customerId, ct);
            return Results.Ok(new { data = list.Select(p => MapPolicy(p, issuance)).ToArray() });
        });

        customer.MapGet("/me/policies/{policyId:guid}", async (
            Guid policyId,
            ClaimsPrincipal user,
            IIssuanceService issuance,
            CancellationToken ct) =>
        {
            if (!TryReadCaller(user, out var tenantCode, out var customerId))
            {
                return Unauthorized();
            }

            var policy = await issuance.GetAsync(tenantCode, customerId, policyId, ct);
            return policy is null
                ? NotFound("POLICY_NOT_FOUND", "بیمه‌نامه یافت نشد.")
                : Results.Ok(new { data = MapPolicy(policy, issuance) });
        });

        //.
        app.MapGet("/api/v1/policies/{policyId:guid}/document", async (
            Guid policyId,
            string? token,
            IPolicyDocumentStore documents,
            IDocumentTokenService tokens,
            CancellationToken ct) =>
        {
            if (!tokens.Validate(policyId, token ?? string.Empty))
            {
                return Results.Json(
                    new { error = new { code = "POLICY_DOCUMENT_TOKEN_INVALID", message = "لینک دانلود منقضی یا نامعتبر است." } },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var document = await documents.GetAsync(policyId, ct);
            return document is null
                ? NotFound("POLICY_DOCUMENT_NOT_FOUND", "سند بیمه‌نامه یافت نشد.")
                : Results.File(document.Content, document.ContentType, document.FileName);
        }).AllowAnonymous();

        return app;
    }

    private static IResult NotFound(string code, string message) => Results.Json(
        new { error = new { code, message } },
        statusCode: StatusCodes.Status404NotFound);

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

    internal static object MapPolicy(Policy policy, IIssuanceService issuance) => new
    {
        id = policy.Id,
        orderId = policy.OrderId,
        policyNumber = policy.PolicyNumber,
        trackingCode = policy.TrackingCode,
        companyCode = policy.CompanyCode,
        companyName = policy.CompanyName,
        productCode = policy.ProductCode,
        premiumAmount = policy.PremiumAmount,
        vehiclePlate = policy.VehiclePlate,
        vehiclePlateDisplay = string.IsNullOrEmpty(policy.VehiclePlate)
            ? null
            : InquiryInput.FormatPlate(policy.VehiclePlate),
        ownerNationalId = policy.OwnerNationalId,
        status = policy.Status.ToString().ToLowerInvariant(),
        issueMode = policy.IssueMode == IssueMode.Auto ? "auto" : "manual",
        startsAt = policy.StartsAt,
        endsAt = policy.EndsAt,
        issuedAt = policy.IssuedAt,
        documentUrl = issuance.BuildDocumentPath(policy),
    };
}
