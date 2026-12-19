using InsuHub.Application.Common;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Tenancy;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.TenantAdmin)]
public sealed class ConfigModel(ITenantConfigService config, ITenantContext tenant) : PageModel
{
    public IReadOnlyList<ConfigKeySchema> Schema { get; private set; } = Array.Empty<ConfigKeySchema>();
    public IReadOnlyList<TenantConfig> Values { get; private set; } = Array.Empty<TenantConfig>();
    [BindProperty] public string Key { get; set; } = string.Empty;
    [BindProperty] public string ValueJson { get; set; } = string.Empty;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Schema = await config.ListSchemaAsync(ct);
        if (tenant.TenantCode is { } code)
            Values = await config.ListAsync(code, ct);
    }

    public async Task<IActionResult> OnPostSetAsync(CancellationToken ct)
    {
        if (tenant.TenantCode is not { } code) return RedirectToPage();
        if (string.IsNullOrWhiteSpace(Key)) return RedirectToPage();
        try
        {
            await config.SetAsync(code, Key, string.IsNullOrWhiteSpace(ValueJson) ? "{}" : ValueJson, User.Identity?.Name, ct);
        }
        catch (Exception) { }
        return RedirectToPage();
    }
}