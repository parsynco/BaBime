# Platform Architecture (Module-Separated)

## Modules (separate projects / deployable apps)

| Module | Project | Responsibility | Owns |
|---|---|---|---|
| **Core** | `src/InsuHub.Core` (Core host) | Single source of truth. Owns DB, migrations, domain/application/infrastructure, and the Core HTTP API. All authoritative data lives here. | Data, auth issuance, business rules, persistence |
| **Super Admin** | `src/InsuHub.SuperAdmin` | Platform-level administration UI + module logic. Creates/manages tenants. No tenant scope of its own. | Super-admin UI, tenant-provisioning workflows |
| **Tenant** | `src/InsuHub.TenantPanel` | Tenant-scoped administration UI + module logic. Manages tenant users/settings within a tenant provisioned by Super Admin. | Tenant admin UI/logic |
| **Issuer** | `src/InsuHub.Issuer` | Issuer-side UI + module logic. Always scoped to a tenant. | Issuer UI/logic |
| **Customer** | `src/InsuHub.Customer` (RCL) + `src/InsuHub.Customer.Host` | Customer-side UI + logic, scoped to a tenant. Public landing, /app flow, error/suspended pages. | Customer UI/logic |

Supporting shared projects (not modules): `InsuHub.Domain`, `InsuHub.Application` (contracts/use-cases), `InsuHub.Infrastructure` (Core persistence), `InsuHub.Web.Auth` (auth contracts/middleware), `InsuHub.Core.Client` (typed HTTP client for consuming Core API).

## Hierarchy (enforced)

```
Super Admin
   └── creates & manages → Tenant
                              ├── contains → Issuer  (tenant-scoped)
                              └── contains → Customer (tenant-scoped)

Core Module = central data source feeding ALL of the above
```

Enforcement rules:
- **Tenant provisioning is Super-Admin-only.** Tenant create/edit/delete endpoints and pages require `StaffPolicies.PlatformAdmin` (and platform-admin session). There is no self-registration endpoint for tenants.
- **Issuer/Customer are tenant-scoped.** Every issuer/customer identity carries `tenant_code`; data access is filtered by resolved tenant (`ITenantContext` / `X-Tenant` / host resolution). An issuer/customer cannot exist without a tenant.
- **Super Admin is top-level.** Platform admin policy is separate from tenant policies; platform admins are not tenant-subordinate.
- **Core is authoritative.** Only Core references Infrastructure/DB. Module projects consume Core through Application contracts / Core API; they do not own persistence.

## Data flow / integration

- Modules read and mutate authoritative data via Core. In-process today this is mediated by Application interfaces implemented by Core's Infrastructure; the `InsuHub.Core.Client` project provides the HTTP client boundary for out-of-process deployment.
- Core exposes `/api/*` endpoints (the authoritative surface). Module UIs call Core endpoints (or module services that call Core).
- Tenant scoping flows with every request: tenant resolved from host/path/header by `TenantResolutionMiddleware`, enforced by Core query filters and authorization policies.

## Tenant scoping

- Resolution: `TenantResolutionMiddleware` + `ITenantContext`.
- Persistence: EF global/query filters and tenant_id columns on tenant-owned entities.
- Auth: staff/customer tokens include tenant claim; policies require tenant match.
- Provisioning: only Super Admin (`/admin/tenants/*`, platform-admin policy) can create tenants; creating a tenant creates its tenant admin identity through Core.

## Super Admin tenant provisioning

1. Super Admin authenticates as platform admin.
2. Creates tenant via Core (`/admin/tenants/create` -> `ITenantService.CreateAsync`).
3. Core persists tenant + default tenant admin membership atomically.
4. Tenant admin can then manage tenant users/issuers/customers within that tenant only.

## Boundary rule

Each module project owns its UI (Razor Pages + static assets) and its module-facing logic. Cross-module interaction happens only through defined relationships and Core contracts/APIs. No module duplicates authoritative data ownership.
