using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class InsuranceTypesEditModel(IPlatformCatalogService catalog) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Code { get; set; } = string.Empty;

    [BindProperty]
    public InsuranceTypeInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public InsuranceType? Type { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "ویرایش نوع بیمه | مدیریت InsuHub";
        ViewData["Heading"] = "ویرایش نوع بیمه";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        var types = await catalog.ListInsuranceTypesAsync(cancellationToken).ConfigureAwait(false);
        Type = types.FirstOrDefault(candidate => string.Equals(candidate.Code, Code, StringComparison.Ordinal));
        if (Type is null)
        {
            return NotFound();
        }

        Input = new InsuranceTypeInput
        {
            Code = Type.Code,
            Name = Type.Name,
            IsActive = Type.IsActive,
        };

        return Page();
    }

    public async Task<IActionResult> OnPostUpdateAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await OnGetAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        var result = await catalog
            .UpdateInsuranceTypeAsync(Actor(), Code, Input.Name, Input.IsActive, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            StatusMessage = "نوع بیمه به‌روزرسانی شد.";
            return RedirectToPage("/Admin/InsuranceTypes");
        }

        ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        await OnGetAsync(cancellationToken).ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostToggleAsync(bool active, CancellationToken cancellationToken)
    {
        var types = await catalog.ListInsuranceTypesAsync(cancellationToken).ConfigureAwait(false);
        var type = types.FirstOrDefault(candidate => string.Equals(candidate.Code, Code, StringComparison.Ordinal));
        if (type is null)
        {
            ErrorMessage = "نوع بیمه یافت نشد.";
            return RedirectToPage("/Admin/InsuranceTypes");
        }

        await catalog.UpdateInsuranceTypeAsync(Actor(), type.Code, type.Name, active, cancellationToken).ConfigureAwait(false);
        StatusMessage = active ? "نوع بیمه فعال شد." : "نوع بیمه غیرفعال شد.";
        return RedirectToPage("/Admin/InsuranceTypes");
    }

    public async Task<IActionResult> OnPostDeleteAsync(CancellationToken cancellationToken)
    {
        await catalog.DeleteInsuranceTypeAsync(Actor(), Code, cancellationToken).ConfigureAwait(false);
        StatusMessage = "نوع بیمه حذف شد.";
        return RedirectToPage("/Admin/InsuranceTypes");
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}
