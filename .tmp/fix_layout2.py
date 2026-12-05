p = 'src/InsuHub.Web/Pages/Shared/_AdminLayout.cshtml'
s = open(p, encoding='utf-8').read()

# Root dashboard link
s = s.replace('href="/admin"', 'href="@panelBase"')

# Simple segment links
import re
pairs = [
    ("/admin/support", '@P("support")'),
    ("/admin/platform-users", '@P("platform-users")'),
    ("/admin/tenants", '@P("tenants")'),
    ("/admin/reports", '@P("reports")'),
    ("/admin/integrations", '@P("integrations")'),
    ("/admin/audit", '@P("audit")'),
    ("/admin/users", '@P("users")'),
    ("/admin/invoices", '@P("invoices")'),
    ("/admin/policies", '@P("policies")'),
    ("/admin/flags", '@P("flags")'),
    ("/admin/domain", '@P("domain")'),
    ("/admin/sms-blocklist", '@P("sms-blocklist")'),
    ("/admin/companies", '@P("companies")'),
    ("/admin/tariffs", '@P("tariffs")'),
    ("/admin/rulesets", '@P("rulesets")'),
    ("/admin/plans", '@P("plans")'),
    ("/admin/security", '@P("security")'),
]
for old, new in pairs:
    s = s.replace('href="' + old + '"', 'href="' + new + '"')

# tenants edit link
s = s.replace('href="/admin/tenants/@tenantCode/edit"', 'href="@P($"tenants/{tenantCode}/edit")"')

# asp-page logout stays /Admin/Logout (shared) - no change needed.

# Update is* checks to be panel-agnostic (contains) - already contains for most; ensure tenants check
s = s.replace('var isTenants = path.StartsWith("/admin/tenants", StringComparison.OrdinalIgnoreCase);',
              'var isTenants = path.Contains("/tenants", StringComparison.OrdinalIgnoreCase);')

open(p, 'w', encoding='utf-8').write(s)
print("done")
PY