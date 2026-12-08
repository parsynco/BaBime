using InsuHub.Application.Inquiries;
using InsuHub.Application.Reporting;
using InsuHub.Domain.Inquiries;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>FR-ADM-009/013: integration errors and circuit-breaker dashboard.</summary>
[Authorize(Policy = StaffPolicies.AuditReader)]
public sealed class IntegrationsModel(
    IReportService reports,
    ICircuitBreakerSnapshot breakers) : PageModel
{
    public IntegrationHealthReport Health { get; private set; } = null!;

    public IReadOnlyDictionary<VerificationServiceKind, CircuitState> States { get; private set; } =
        new Dictionary<VerificationServiceKind, CircuitState>();

    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<CircuitStateChange> PagedHistory { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<CircuitStateChange>.Empty();

    public IReadOnlyList<CircuitStateChange> History { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Health = await reports
            .GetIntegrationHealthAsync(today, today, cancellationToken)
            .ConfigureAwait(false);
        States = Enum.GetValues<VerificationServiceKind>()
            .ToDictionary(kind => kind, kind => breakers.Snapshot().TryGetValue(kind, out var state)
                ? state
                : CircuitState.Closed);
        History = breakers.History(DateTimeOffset.UtcNow.AddHours(-24));
        PagedHistory = InsuHub.SuperAdmin.Infrastructure.PagedResult<CircuitStateChange>.From(History, CurrentPage, PageSize);

        ViewData["Title"] = "سلامت یکپارچگی‌ها | مدیریت InsuHub";
        ViewData["Heading"] = "سلامت یکپارچگی‌ها";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    public static string ServiceLabel(VerificationServiceKind kind) => kind switch
    {
        VerificationServiceKind.Identity => "شاهکار / احراز هویت",
        VerificationServiceKind.PostalCode => "کد پستی",
        VerificationServiceKind.InsuranceHistory => "سابقه بیمه",
        _ => kind.ToString(),
    };
}
