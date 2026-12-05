path = 'src/InsuHub.Web/Pages/Shared/_AdminLayout.cshtml'
text = open(path, encoding='utf-8').read()

old_start = '''@using System.Security.Claims
@using InsuHub.Domain.Identity
@using InsuHub.Web.Auth
@{
    var title = ViewData["Title"] as string ?? "پنل مدیریت InsuHub";
    var path = Context.Request.Path.Value ?? string.Empty;
    var isDashboard = path.Equals("/admin", StringComparison.OrdinalIgnoreCase);
    var isTenants = path.StartsWith("/admin/tenants", StringComparison.OrdinalIgnoreCase);
    var isAudit = path.StartsWith("/admin/audit", StringComparison.OrdinalIgnoreCase);
    var isReports = path.StartsWith("/admin/reports", StringComparison.OrdinalIgnoreCase);
    var isIntegrations = path.StartsWith("/admin/integrations", StringComparison.OrdinalIgnoreCase);
    var isSecurity = path.StartsWith("/admin/security", StringComparison.OrdinalIgnoreCase);
    var isUsers = path.StartsWith("/admin/users", StringComparison.OrdinalIgnoreCase);
    var isCompanies = path.StartsWith("/admin/companies", StringComparison.OrdinalIgnoreCase);
    var isTariffs = path.StartsWith("/admin/tariffs", StringComparison.OrdinalIgnoreCase);
    var isRuleSets = path.StartsWith("/admin/rulesets", StringComparison.OrdinalIgnoreCase);
    var isPlans = path.StartsWith("/admin/plans", StringComparison.OrdinalIgnoreCase);
    var isInvoices = path.StartsWith("/admin/invoices", StringComparison.OrdinalIgnoreCase);
    var isPolicies = path.StartsWith("/admin/policies", StringComparison.OrdinalIgnoreCase);
    var isFlags = path.StartsWith("/admin/flags", StringComparison.OrdinalIgnoreCase);
    var isDomain = path.StartsWith("/admin/domain", StringComparison.OrdinalIgnoreCase);
    var isSmsBlocklist = path.StartsWith("/admin/sms-blocklist", StringComparison.OrdinalIgnoreCase);
    var isSupport = path.StartsWith("/admin/support", StringComparison.OrdinalIgnoreCase);
    var isPlatformUsers = path.StartsWith("/admin/platform-users", StringComparison.OrdinalIgnoreCase);
    var role = User.FindFirstValue(StaffClaims.Role) ?? string.Empty;
    var roleLabel = StaffRoles.DisplayName(role);
    var displayName = User.FindFirstValue(StaffClaims.DisplayName)
        ?? User.Identity?.Name
        ?? "کاربر";
    var tenantCode = User.FindFirstValue(StaffClaims.TenantCode);
    var canReadAudit = User.IsInRole(StaffRoles.TenantAdmin)
        || User.IsInRole(StaffRoles.PlatformAdmin);
    var isPlatformAdmin = User.IsInRole(StaffRoles.PlatformAdmin);
    var isPlatformSupport = User.IsInRole(StaffRoles.PlatformSupport);
    var canManageUsers = canReadAudit;
}'''

new_start = '''@using System.Security.Claims
@using InsuHub.Domain.Identity
@using InsuHub.Web.Auth
@{
    var title = ViewData["Title"] as string ?? "پنل مدیریت InsuHub";
    var path = Context.Request.Path.Value ?? string.Empty;
    var panelBase = path.StartsWith("/superadmin", StringComparison.OrdinalIgnoreCase) ? "/superadmin"
        : path.StartsWith("/tenant", StringComparison.OrdinalIgnoreCase) ? "/tenant"
        : "/admin";
    var isSuperAdminPanel = panelBase == "/superadmin";
    var isTenantPanel = panelBase == "/tenant";
    string P(string segment) => segment == "" ? panelBase : panelBase + "/" + segment;
    var isDashboard = path.Equals(panelBase, StringComparison.OrdinalIgnoreCase);
    var isTenants = path.Contains("/tenants", StringComparison.OrdinalIgnoreCase) || path.Contains("/create", StringComparison.OrdinalIgnoreCase);
    var isAudit = path.Contains("/audit", StringComparison.OrdinalIgnoreCase);
    var isReports = path.Contains("/reports", StringComparison.OrdinalIgnoreCase);
    var isIntegrations = path.Contains("/integrations", StringComparison.OrdinalIgnoreCase);
    var isSecurity = path.Contains("/security", StringComparison.OrdinalIgnoreCase);
    var isUsers = path.Contains("/users", StringComparison.OrdinalIgnoreCase) && !path.Contains("/platform-users", StringComparison.OrdinalIgnoreCase);
    var isCompanies = path.Contains("/companies", StringComparison.OrdinalIgnoreCase);
    var isTariffs = path.Contains("/tariffs", StringComparison.OrdinalIgnoreCase);
    var isRuleSets = path.Contains("/rulesets", StringComparison.OrdinalIgnoreCase);
    var isPlans = path.Contains("/plans", StringComparison.OrdinalIgnoreCase);
    var isInvoices = path.Contains("/invoices", StringComparison.OrdinalIgnoreCase);
    var isPolicies = path.Contains("/policies", StringComparison.OrdinalIgnoreCase);
    var isFlags = path.Contains("/flags", StringComparison.OrdinalIgnoreCase);
    var isDomain = path.Contains("/domain", StringComparison.OrdinalIgnoreCase);
    var isSmsBlocklist = path.Contains("/sms-blocklist", StringComparison.OrdinalIgnoreCase);
    var isSupport = path.Contains("/support", StringComparison.OrdinalIgnoreCase);
    var isPlatformUsers = path.Contains("/platform-users", StringComparison.OrdinalIgnoreCase);
    var role = User.FindFirstValue(StaffClaims.Role) ?? string.Empty;
    var roleLabel = StaffRoles.DisplayName(role);
    var displayName = User.FindFirstValue(StaffClaims.DisplayName)
        ?? User.Identity?.Name
        ?? "کاربر";
    var tenantCode = User.FindFirstValue(StaffClaims.TenantCode);
    var canReadAudit = User.IsInRole(StaffRoles.TenantAdmin)
        || User.IsInRole(StaffRoles.PlatformAdmin);
    var isPlatformAdmin = User.IsInRole(StaffRoles.PlatformAdmin);
    var isPlatformSupport = User.IsInRole(StaffRoles.PlatformSupport);
    var canManageUsers = canReadAudit;
    var panelTitle = isSuperAdminPanel ? "Super Admin" : isTenantPanel ? "پنل کارگزاری" : "مدیریت";
}'''

assert old_start in text, "old start not found"
text = text.replace(old_start, new_start)

replacements = [
    ('href="/admin"', 'href="@panelBase"'),
    ('href="/admin/support"', 'href="@P("support")"'),
    ('href="/admin/platform-users"', 'href="@P("platform-users")"'),
    ('href="/admin/tenants"', 'href="@P("tenants")"'),
    ('href="/admin/tenants/@tenantCode/edit"', 'href="@P($"tenants/{tenantCode}/edit")"'),
    ('href="/admin/reports"', 'href="@P("reports")"'),
    ('href="/admin/integrations"', 'href="@P("integrations")"'),
    ('href="/admin/audit"', 'href="@P("audit")"'),
    ('href="/admin/users"', 'href="@P("users")"'),
    ('href="/admin/invoices"', 'href="@P("invoices")"'),
    ('href="/admin/policies"', 'href="@P("policies")"'),
    ('href="/admin/flags"', 'href="@P("flags")"'),
    ('href="/admin/domain"', 'href="@P("domain")"'),
    ('href="/admin/sms-blocklist"', 'href="@P("sms-blocklist")"'),
    ('href="/admin/companies"', 'href="@P("companies")"'),
    ('href="/admin/tariffs"', 'href="@P("tariffs")"'),
    ('href="/admin/rulesets"', 'href="@P("rulesets")"'),
    ('href="/admin/plans"', 'href="@P("plans")"'),
    ('href="/admin/security"', 'href="@P("security")"'),
]
for old, new in replacements:
    text = text.replace(old, new)

text = text.replace('InsuHub <span class="text-xs  text-ink-muted">مدیریت</span>',
                    'InsuHub <span class="text-xs  text-ink-muted">@panelTitle</span>', 1)

switcher = '''
                @if (isPlatformAdmin)
                {
                    <div class="mt-3 border-t border-line pt-3">
                        <p class="px-3 pb-1 text-[10px]  text-ink-muted">پنل‌ها</p>
                        <a href="/superadmin" class="flex items-center gap-3 rounded-lg px-3 py-2 text-xs transition @(isSuperAdminPanel ? "bg-brand-50  text-brand-700" : "text-ink-muted hover:bg-surface-muted hover:text-ink")">
                            <i class="fa-solid fa-shield w-4 text-center" aria-hidden="true"></i>Super Admin
                        </a>
                        <a href="/tenant" class="flex items-center gap-3 rounded-lg px-3 py-2 text-xs transition @(isTenantPanel ? "bg-brand-50  text-brand-700" : "text-ink-muted hover:bg-surface-muted hover:text-ink")">
                            <i class="fa-solid fa-building w-4 text-center" aria-hidden="true"></i>پنل کارگزاری
                        </a>
                        <a href="/issuer" class="flex items-center gap-3 rounded-lg px-3 py-2 text-xs transition text-ink-muted hover:bg-surface-muted hover:text-ink">
                            <i class="fa-solid fa-clipboard-check w-4 text-center" aria-hidden="true"></i>پنل صدور (Issuer)
                        </a>
                    </div>
                }
                else if (canManageUsers && !string.IsNullOrWhiteSpace(tenantCode))
                {
                    <div class="mt-3 border-t border-line pt-3">
                        <p class="px-3 pb-1 text-[10px]  text-ink-muted">پنل‌ها</p>
                        <a href="/tenant" class="flex items-center gap-3 rounded-lg px-3 py-2 text-xs transition @(isTenantPanel ? "bg-brand-50  text-brand-700" : "text-ink-muted hover:bg-surface-muted hover:text-ink")">
                            <i class="fa-solid fa-building w-4 text-center" aria-hidden="true"></i>پنل کارگزاری
                        </a>
                        <a href="/issuer" class="flex items-center gap-3 rounded-lg px-3 py-2 text-xs transition text-ink-muted hover:bg-surface-muted hover:text-ink">
                            <i class="fa-solid fa-clipboard-check w-4 text-center" aria-hidden="true"></i>پنل صدور (Issuer)
                        </a>
                    </div>
                }
'''
text = text.replace('            </nav>\n\n            <div class="border-t border-line p-4">', switcher + '            </nav>\n\n            <div class="border-t border-line p-4">', 1)

open(path, 'w', encoding='utf-8').write(text)
print('ok')
PY