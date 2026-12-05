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

    public IReadOnlyList<CircuitStateChange> History { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Health = await reports
            .GetIntegrationHealthAsync(today, today, cancellationToken)
            .ConfigureAwait(false);
        States = Enum.GetValues<VerificationServiceKind>()
            .ToDictionary(kind => kind, kind => breakers.Snapshot().TryGetValue(kind, out var state)
                ? state
                : CircuitState.Closed);
        History = breakers.History(DateTimeOffset.UtcNow.AddHours(-24));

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
