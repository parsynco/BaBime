using System.Globalization;
using System.Text;
using InsuHub.Application.Common;
using InsuHub.Application.Policies;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Policies;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// FR-POL-009: tenant-wide policy archive with date filtering and CSV export.
/// </summary>
[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class PoliciesModel(
    IPolicyStore policies,
    IPolicyLifecycleService lifecycle,
    ITenantDirectory tenants,
    ITenantContext tenantContext) : PageModel
{
    public Tenant? Tenant { get; private set; }

    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<Policy> PagedItems { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<Policy>.Empty();

    public IReadOnlyList<Policy> Items { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public DateOnly? From { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateOnly? To { get; set; }

    [BindProperty]
    public Guid CancelPolicyId { get; set; }

    [BindProperty]
    public string CancelReason { get; set; } = string.Empty;

    [BindProperty]
    public Guid EndorsePolicyId { get; set; }

    [BindProperty]
    public string? EndorseVehiclePlate { get; set; }

    [BindProperty]
    public string? EndorseOwnerNationalId { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        var code = tenantContext.TenantCode;
        if (string.IsNullOrWhiteSpace(code))
        {
            return NotFound();
        }

        Tenant = (await tenants.ListAsync(cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(tenant => tenant.Code == code);
        if (Tenant is null)
        {
            return NotFound();
        }

        Items = await policies.ListForTenantAsync(code, From, To, cancellationToken).ConfigureAwait(false);
        PagedItems = InsuHub.SuperAdmin.Infrastructure.PagedResult<Policy>.From(Items, CurrentPage, PageSize);

        ViewData["Title"] = $"آرشیو بیمه‌نامه‌های {Tenant.Branding.DisplayName} | InsuHub";
        ViewData["Heading"] = "آرشیو بیمه‌نامه‌ها";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Page();
    }

    public async Task<IActionResult> OnGetExportAsync(CancellationToken cancellationToken)
    {
        var code = tenantContext.TenantCode;
        if (string.IsNullOrWhiteSpace(code))
        {
            return NotFound();
        }

        var items = await policies.ListForTenantAsync(code, From, To, cancellationToken).ConfigureAwait(false);
        var csv = new StringBuilder();
        csv.AppendLine("policy_number,company,product,vehicle_plate,owner_national_id,status,starts_at,ends_at,premium_rials,issued_at,tracking_code");
        foreach (var policy in items)
        {
            csv.Append(Csv(policy.PolicyNumber)).Append(',')
                .Append(Csv(policy.CompanyName)).Append(',')
                .Append(Csv(policy.ProductCode)).Append(',')
                .Append(Csv(policy.VehiclePlate)).Append(',')
                .Append(Csv(policy.OwnerNationalId)).Append(',')
                .Append(Csv(policy.Status.ToString())).Append(',')
                .Append(policy.StartsAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(',')
                .Append(policy.EndsAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(',')
                .Append(policy.PremiumAmount.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(policy.IssuedAt.ToString("O", CultureInfo.InvariantCulture)).Append(',')
                .Append(Csv(policy.TrackingCode))
                .AppendLine();
        }

        var fileName = $"policies-{code}-{DateTime.UtcNow:yyyyMMddHHmmss}.csv";
        return File(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(csv.ToString()), "text/csv", fileName);
    }

    public async Task<IActionResult> OnPostCancelAsync(CancellationToken cancellationToken)
    {
        var code = tenantContext.TenantCode;
        if (string.IsNullOrWhiteSpace(code))
        {
            return NotFound();
        }

        var result = await lifecycle.CancelAsync(
            new PolicyChangeCommand(
                code,
                CancelPolicyId,
                ReadActorId(),
                User.FindFirstValue(StaffClaims.DisplayName) ?? User.Identity?.Name ?? "کارشناس",
                CancelReason),
            cancellationToken);
        TempData["PolicyMessage"] = result.Succeeded
            ? result.RefundSucceeded
                ? "بیمه‌نامه لغو و وجه پرداخت‌شده بازگردانده شد."
                : $"بیمه‌نامه لغو شد؛ بازگشت وجه انجام نشد: {result.ErrorMessage}"
            : result.ErrorMessage;
        TempData["PolicyMessageIsError"] = !result.Succeeded;
        return RedirectToPage(new { From, To });
    }

    public async Task<IActionResult> OnPostEndorseAsync(CancellationToken cancellationToken)
    {
        var code = tenantContext.TenantCode;
        if (string.IsNullOrWhiteSpace(code))
        {
            return NotFound();
        }

        var result = await lifecycle.EndorseAsync(
            new PolicyEndorsementCommand(
                code,
                EndorsePolicyId,
                ReadActorId(),
                User.FindFirstValue(StaffClaims.DisplayName) ?? User.Identity?.Name ?? "کارشناس",
                EndorseVehiclePlate,
                EndorseOwnerNationalId),
            cancellationToken);
        TempData["PolicyMessage"] = result.Succeeded ? "اصلاحیه ثبت و سند جدید صادر شد." : result.ErrorMessage;
        TempData["PolicyMessageIsError"] = !result.Succeeded;
        return RedirectToPage(new { From, To });
    }

    private Guid ReadActorId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    private static string Csv(string? value)
    {
        var text = value ?? string.Empty;
        return text.Contains('"', StringComparison.Ordinal)
            || text.Contains(',', StringComparison.Ordinal)
            || text.Contains('\n', StringComparison.Ordinal)
            ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : text;
    }
}
