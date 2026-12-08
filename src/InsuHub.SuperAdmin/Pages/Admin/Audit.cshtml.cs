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

    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<AuditRecord> PagedRecords { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<AuditRecord>.Empty();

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
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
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
        PagedRecords = InsuHub.SuperAdmin.Infrastructure.PagedResult<AuditRecord>.From(Records, CurrentPage, PageSize);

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
