using InsuHub.Application.Auditing;
using InsuHub.Domain.Identity;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.AuditReader)]
public sealed class AuditModel(IAuditLog audit) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? Actor { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Action { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Tenant { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? From { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTime? To { get; set; }

    public IReadOnlyList<AuditRecord> Records { get; private set; } = [];

    /// <summary>.</summary>
    public IReadOnlyList<string> Actions { get; private set; } = [];

    public bool IsPlatformAdmin => User.IsInRole(StaffRoles.PlatformAdmin);

    public bool HasFilter =>
        !string.IsNullOrWhiteSpace(Actor)
        || !string.IsNullOrWhiteSpace(Action)
        || !string.IsNullOrWhiteSpace(Tenant)
        || From is not null
        || To is not null;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "گزارش حسابرسی | مدیریت InsuHub";
        ViewData["Heading"] = "گزارش حسابرسی";

        var recent = await audit.RecentAsync(200, cancellationToken).ConfigureAwait(false);
        Actions = recent
            .Select(record => record.Action)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(action => action, StringComparer.Ordinal)
            .ToArray();

        Records = await audit
            .SearchAsync(
                new AuditQuery(
                    ActorEmail: Actor,
                    Action: Action,
                    TenantCode: IsPlatformAdmin ? Tenant : null,
                    From: ToOffset(From, endOfDay: false),
                    To: ToOffset(To, endOfDay: true),
                    Take: 100),
                cancellationToken)
            .ConfigureAwait(false);

        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    private static DateTimeOffset? ToOffset(DateTime? date, bool endOfDay)
    {
        if (date is null)
        {
            return null;
        }

        var local = DateTime.SpecifyKind(date.Value.Date, DateTimeKind.Local);
        if (endOfDay)
        {
            local = local.AddDays(1).AddTicks(-1);
        }

        return new DateTimeOffset(local);
    }
}
