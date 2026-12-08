using System.Security.Claims;
using InsuHub.Application.Pricing;
using InsuHub.Domain.Pricing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class InsuranceTypesModel(IPlatformCatalogService catalog) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;

    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<InsuranceType> PagedTypes { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<InsuranceType>.Empty();

    public IReadOnlyList<InsuranceType> Types { get; private set; } = [];

    [BindProperty]
    public InsuranceTypeInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        ViewData["Title"] = "انواع بیمه | مدیریت InsuHub";
        ViewData["Heading"] = "انواع بیمه";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Types = await catalog.ListInsuranceTypesAsync(cancellationToken).ConfigureAwait(false);
        PagedTypes = InsuHub.SuperAdmin.Infrastructure.PagedResult<InsuranceType>.From(Types, CurrentPage, PageSize);
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await OnGetAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        var result = await catalog
            .CreateInsuranceTypeAsync(Actor(), Input.Code, Input.Name, Input.IsActive, cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, "نوع بیمه ثبت شد.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(string code, string name, bool active, CancellationToken cancellationToken)
    {
        var result = await catalog
            .UpdateInsuranceTypeAsync(Actor(), code, name, active, cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, "نوع بیمه به‌روزرسانی شد.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleAsync(string code, bool active, CancellationToken cancellationToken)
    {
        var types = await catalog.ListInsuranceTypesAsync(cancellationToken).ConfigureAwait(false);
        var type = types.FirstOrDefault(candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));
        if (type is null)
        {
            ErrorMessage = "نوع بیمه یافت نشد.";
            return RedirectToPage();
        }

        var result = await catalog
            .UpdateInsuranceTypeAsync(Actor(), type.Code, type.Name, active, cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, active ? "نوع بیمه فعال شد." : "نوع بیمه غیرفعال شد.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(string code, CancellationToken cancellationToken)
    {
        var result = await catalog
            .DeleteInsuranceTypeAsync(Actor(), code, cancellationToken)
            .ConfigureAwait(false);

        SetResult(result, "نوع بیمه حذف شد.");
        return RedirectToPage();
    }

    private void SetResult(CatalogResult result, string success)
    {
        if (result.Succeeded)
        {
            StatusMessage = success;
        }
        else
        {
            ErrorMessage = result.ErrorMessage ?? "عملیات انجام نشد.";
        }
    }

    private CatalogActor Actor() => new(
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name);
}
