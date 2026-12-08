using System.Security.Claims;
using InsuHub.Application.Auditing;
using InsuHub.Application.Orders;
using InsuHub.Application.Tenancy;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Tenancy;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;

namespace InsuHub.SuperAdmin.Pages.Admin;

/// <summary>
/// FR-RBAC-008: platform support gets a read-only case browser. There is no mutation handler on
/// this page, only tenant-scoped reads plus an audit record for every viewed case.
/// </summary>
[Authorize(Policy = StaffPolicies.PlatformSupportRead)]
public sealed partial class SupportModel(
    ITenantDirectory tenants,
    IOrderStore orders,
    IAuditLog audit,
    ILogger<SupportModel> logger) : PageModel
{
    public IReadOnlyList<Tenant> Tenants { get; private set; } = [];

    [BindProperty(SupportsGet = true, Name = "p")]
    public int CurrentPage { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "pageSize")]
    public int PageSize { get; set; } = 20;

    public InsuHub.SuperAdmin.Infrastructure.PagedResult<Order> PagedOrders { get; private set; } =
        InsuHub.SuperAdmin.Infrastructure.PagedResult<Order>.Empty();

    public IReadOnlyList<Order> Orders { get; private set; } = [];

    public Order? SelectedOrder { get; private set; }

    public Tenant? SelectedTenant { get; private set; }

    [BindProperty(SupportsGet = true)]
    public string? Tenant { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? OrderId { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("p", out var __p) && int.TryParse(__p, out var __pi)) CurrentPage = __pi;
        if (Request.Query.TryGetValue("pageSize", out var __s) && int.TryParse(__s, out var __si)) PageSize = __si;
        ViewData["Title"] = "پشتیبانی خواندنی | مدیریت InsuHub";
        ViewData["Heading"] = "پشتیبانی (فقط مشاهده)";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

        Tenants = (await tenants.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(tenant => tenant.IsActive)
            .OrderBy(tenant => tenant.Branding.DisplayName, StringComparer.Ordinal)
            .ToArray();

        SelectedTenant = Tenants.FirstOrDefault(tenant =>
            string.Equals(tenant.Code, Tenant, StringComparison.OrdinalIgnoreCase))
            ?? (Tenants.Count == 0 ? null : Tenants[0]);
        if (SelectedTenant is null)
        {
            return;
        }

        Tenant = SelectedTenant.Code;

        if (OrderId is { } orderId)
        {
            SelectedOrder = await orders
                .FindAsync(SelectedTenant.Code, orderId, cancellationToken)
                .ConfigureAwait(false);

            if (SelectedOrder is not null)
            {
                await RecordViewAsync(
                    SelectedOrder,
                    $"مشاهده پرونده {SelectedOrder.OrderNo} توسط پشتیبانی",
                    cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        var all = await orders.ListForTenantAsync(SelectedTenant.Code, cancellationToken).ConfigureAwait(false);
        var query = Q?.Trim();
        Orders = all
            .Where(order => string.IsNullOrWhiteSpace(query)
                || order.OrderNo.ToString(System.Globalization.CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal)
                || order.CompanyName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(order => order.UpdatedAt)
            .Take(200)
            .ToArray();
        PagedOrders = InsuHub.SuperAdmin.Infrastructure.PagedResult<Order>.From(Orders, CurrentPage, PageSize);

        await audit.RecordAsync(
            new AuditEntry(
                "support.tenant_view",
                $"مشاهده فهرست پرونده‌های کارگزاری {SelectedTenant.Branding.DisplayName}",
                TenantCode: SelectedTenant.Code,
                ActorId: ActorId(),
                ActorEmail: User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name,
                EntityType: "tenant",
                EntityId: SelectedTenant.Code,
                IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task RecordViewAsync(Order order, string summary, CancellationToken cancellationToken)
    {
        try
        {
            await audit.RecordAsync(
                new AuditEntry(
                    "support.order_view",
                    summary,
                    TenantCode: order.TenantCode,
                    ActorId: ActorId(),
                    ActorEmail: User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name,
                    EntityType: "order",
                    EntityId: order.Id.ToString(),
                    IpAddress: HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAuditFailure(logger, order.Id, ex);
        }
    }

    private Guid? ActorId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    [LoggerMessage(
        EventId = 3001,
        Level = LogLevel.Error,
        Message = "Could not record support view audit for order {OrderId}.")]
    private static partial void LogAuditFailure(ILogger logger, string orderId, Exception exception);
}
