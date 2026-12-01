using Babimeh.Application.Reporting;
using Babimeh.Domain.Inquiries;
using Babimeh.Infrastructure.Inquiries;
using Babimeh.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Babimeh.Web.Pages.Admin;

/// <summary>FR-ADM-009/013: integration errors and circuit-breaker dashboard.</summary>
[Authorize(Policy = StaffPolicies.AuditReader)]
public sealed class IntegrationsModel(
    IReportService reports,
    CircuitBreakerRegistry breakers) : PageModel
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

        ViewData["Title"] = "سلامت یکپارچگی‌ها | مدیریت بابیمه";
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
