# InsuHub — OWASP Top 10 (2021) Security Audit

**Scope:** Entire platform (Core, Customer/Issuer/Tenant/SuperAdmin hosts, Web.Auth, Infrastructure, Razor pages, client assets).  
**Method:** Static code review of authentication, authorization, data access, HTTP security, file upload, cryptography, configuration, and client-side rendering. Dynamic testing and automated SCA were not run.  
**Result:** No critical RCE/SQLi found. The main risks are **committed secrets**, **proxy/header trust configuration**, **SSRF in custom-domain verification**, **production Swagger/metrics exposure**, and **broad CSP/connect-src**.

## Summary of findings

| # | OWASP | Finding | Severity | Location |
|---|-------|---------|----------|----------|
| 1 | A02 | Real AES encryption key committed in `appsettings.json` | High | `src/InsuHub.Core/appsettings.json` |
| 2 | A02 | PQC private-key encryption falls back to hardcoded dev password | High | `src/InsuHub.Infrastructure/Security/PqcEncryptionService.cs` |
| 3 | A10 | Custom-domain verification fetches user-supplied host (SSRF) | Medium/High | `src/InsuHub.Infrastructure/Tenancy/TenantDomainService.cs` |
| 4 | A05 | `ForwardedHeaders` trusts all proxies (IP spoofing, rate-limit bypass) | Medium/High | `src/InsuHub.Web.Auth/Hosting/InsuHubPlatformExtensions.cs` |
| 5 | A05 | `AllowedHosts: "*"` enables host-header injection | Medium | `src/InsuHub.Core/appsettings.json` |
| 6 | A05 | Swagger/OpenAPI exposed in all environments | Medium | `src/InsuHub.Web.Auth/Hosting/InsuHubPlatformExtensions.cs` |
| 7 | A05 | `/metrics` endpoint is unauthenticated | Medium | `src/InsuHub.Web.Auth/Hosting/InsuHubPlatformExtensions.cs` |
| 8 | A05 | CSP `connect-src` allows any `ws:/wss:` destination | Medium | `src/InsuHub.Web.Auth/Hosting/InsuHubPlatformExtensions.cs` |
| 9 | A05 | CSP `style-src 'unsafe-inline'` | Low/Medium | `src/InsuHub.Web.Auth/Hosting/InsuHubPlatformExtensions.cs` |
| 10 | A04 | Auto-migrate enabled by default in secondary hosts | Medium | `src/InsuHub.*.Host/appsettings.json` |
| 11 | A07 | Customer OTP brute-force/account-enumeration not visibly throttled per account | Medium | `src/InsuHub.Application/.../CustomerOtpService` (review) |
| 12 | A01 | Guest inquiry creation/lookup is anonymous by design; ensure tenant scoping | Low/Medium | `src/InsuHub.Customer/Controllers/InquiryEndpoints.cs` |
| 13 | A04 | Staff refresh endpoint rotates tokens but MFA is re-checked; verify lockout parity | Low | `src/InsuHub.SuperAdmin/Controllers/StaffAuthEndpoints.cs` |
| 14 | A03 | `Html.Raw` renders server-generated SVG/JSON; verify generators are safe | Low | `src/InsuHub.SuperAdmin/Pages/Admin/Security.cshtml`, `Progress.cshtml` |
| 15 | A09 | Audit logging present; verify no secrets/PII in structured logs | Low | Global |

## Detailed findings

### A01 — Broken Access Control
**Positive controls**
- Razor folders `/Admin`, `/Issuer`, `/SuperAdmin`, `/TenantPanel` are authorized by role/policy.
- API groups consistently use `.RequireAuthorization(...)` and `TryReadCaller` tenant checks.
- Object access (`orders`, `payments`, `policies`, `vehicles`, `discount transfers`) is scoped by `tenantCode` + `customerId`.
- Policy document download uses `IDocumentTokenService.Validate(policyId, token)`.

**Findings**
- `MaintenanceEndpoints` (`/api/v1/admin/maintenance/*`) is PlatformAdmin-only, as intended. `/export/{tenantCode}` and `/reprocess` accept arbitrary tenant codes; this is acceptable for platform admins but should be audited and rate-limited.
- Custom domains (`TenantDomainService`) allow a tenant admin to trigger an HTTPS fetch to a host they control. Ensure only trusted tenant admins can call it and that host validation blocks internal targets (see A10).

### A02 — Cryptographic Failures
**Positive controls**
- Staff passwords use Argon2id with legacy PBKDF2 migration.
- Customer JWT uses HS256 with issuer/audience validation and 30s clock skew.
- Refresh tokens are 64 random bytes, hashed with SHA-256.
- Sensitive payloads use ML-KEM-768 hybrid encryption.
- Cookies are HttpOnly, SameSite=Lax, Secure in production.

**Findings**
1. **Committed AES key.** `src/InsuHub.Core/appsettings.json` contains a real base64 `Encryption:Key`. Any party with repository access can decrypt at-rest data.
   - Remediation: remove from source, inject via environment/secret manager, rotate key, re-encrypt data.
2. **PQC dev fallback.** `PqcEncryptionService.DeriveMasterKey` uses `"InsuHub-Pqc-Dev-Only-Change-Me"` when `MasterPassword` is empty. In production this makes the private-key wrapper predictable.
   - Remediation: fail fast outside Development/Testing if `Pqc:MasterPassword` (or `KeyPath` with proper ACLs) is unset, similar to `ValidateInsuHubConfiguration`.
3. **DataProtection keys.** `DataProtection:KeysPath` defaults to empty, so keys are stored in the ephemeral app base path. In multi-instance or container-restart scenarios this invalidates auth cookies/antiforgery tokens.
   - Remediation: require a shared, access-controlled key ring in production.

### A03 — Injection
**Positive controls**
- EF Core parameterized queries; only `ExecuteSqlInterpolatedAsync` is used (interpolated, parameterized) in `StaffSeeder`.
- Razor auto-encodes output; receipt HTML explicitly HTML-encodes values.
- File upload guard validates names, extensions, magic bytes, and dangerous content.

**Findings**
- `@Html.Raw` is used for JSON-serialized IDs (`Progress.cshtml`) and a server-generated QR SVG (`Security.cshtml`). Both are safe if the generators remain deterministic/non-user-controlled, but should be reviewed on changes.
- `ParametersJson`/`CoefficientVectorJson` in `InsuranceCompanyRule` should be parsed with strict schema validation and size limits to avoid JSON-based injection/DoS.

### A04 — Insecure Design
**Findings**
- Secondary hosts (`Customer`, `Issuer`, `SuperAdmin`) ship with `Database:AutoMigrate = true`. Applying migrations automatically in production is risky and can cause uncontrolled schema changes.
  - Remediation: default to `false` everywhere; enable only in controlled deployment jobs.
- Guest inquiry endpoints are intentionally anonymous; they create inquiries with `CustomerId = Guid.Empty`. Ensure rate limiting and tenant validation remain enforced to prevent spam/abuse.
- Payment callback is anonymous but correctly verifies the authority with the gateway before marking paid. Keep this verification mandatory for any new gateway.

### A05 — Security Misconfiguration
**Findings**
1. **Forwarded headers trust.** `UseForwardedHeaders` accepts `X-Forwarded-*` from any source, enabling IP spoofing and rate-limiter bypass.
   - Remediation: set `KnownProxies`/`KnownNetworks` to the reverse proxy.
2. **Host header.** `AllowedHosts: "*"` allows host-header injection. Restrict to real hostnames.
3. **Swagger.** `app.UseSwagger()` runs in all environments; only `UseSwaggerUI()` is dev-gated. Disable or protect Swagger in production.
4. **Metrics.** `/metrics` is public and exposes operational data. Restrict to internal network/auth.
5. **CSP.** `connect-src 'self' ws: wss:` permits WebSocket connections to any host. Tighten to required origins. `style-src 'self' 'unsafe-inline'` is needed for Tailwind but should be reviewed.
6. **Rate limiting.** Global 100 req/min per IP is coarse; auth/OTP endpoints should have stricter, account-aware limits.

### A06 — Vulnerable and Outdated Components
- .NET 9 / EF Core 9 / ASP.NET Core 9 stack is current.
- Third-party packages (BouncyCastle 2.6.2, Argon2 1.3.1, QuestPDF 2025.7.0, Swashbuckle 7.2.0) should be checked with an SCA tool; no known-vulnerable versions were manually identified.
- Recommend adding automated dependency scanning (Dependabot/Renovate + `dotnet list package --vulnerable`).

### A07 — Identification and Authentication Failures
**Positive controls**
- Staff login lockout: 5 failures / 15 minutes.
- Platform admins require TOTP enrollment when `RequirePlatformAdminTotp = true`.
- MFA enforcement middleware blocks access until enrollment/verification.
- Customer OTP + refresh-token rotation.

**Findings**
- Verify customer OTP has per-phone and per-IP throttling and does not reveal whether a phone is registered.
- JWT signing key default is `dev-only...`; `ValidateInsuHubConfiguration` enforces a strong key outside Development/Testing. Good.

### A08 — Software and Data Integrity Failures
- File upload guard is strong (size, extension, magic bytes, script tokens, malware scan fail-closed).
- Policy documents and uploads should continue to be stored outside web root with content-type validation.
- Auto-migrate in production (A04) also affects integrity of schema/data.

### A09 — Security Logging and Monitoring Failures
**Positive controls**
- `IAuditLog` records auth, payment, refund, maintenance actions with IP/actor.
- Trace ID middleware and metrics registry.
- Exception handler returns generic error page in production.

**Findings**
- Ensure audit logs and application logs do not include secrets, tokens, full national IDs, or raw request bodies.
- `/metrics` and Swagger exposure (A05) also affect monitoring surface.

### A10 — Server-Side Request Forgery
**Findings**
- `TenantDomainService.VerifyAsync` performs `GET https://{status.Host}/.well-known/insuhub-domain.txt` where `status.Host` comes from tenant input. `NormalizeHost` validates syntax but does not block private/loopback/link-local IPs or DNS rebinding.
  - Remediation: resolve host and reject private/reserved ranges; pin DNS resolution; restrict to public IPs; add request timeout (already 10s).
- `HttpVerificationAdapters` use admin-configured `BaseUrl`, not user input, so no user-driven SSRF there.

## Recommended priority
1. Remove committed encryption key and rotate (A02).
2. Make PQC master password mandatory in production (A02).
3. Restrict forwarded headers and AllowedHosts (A05).
4. Harden custom-domain verification against SSRF (A10).
5. Disable/protect Swagger and metrics in production (A05).
6. Default AutoMigrate to false in all hosts (A04).
7. Add SCA and account-aware rate limiting (A06/A07).

## Limitations
- Static review only; no penetration testing, fuzzing, or dependency CVE scan was executed.
- Runtime configuration and deployment (nginx, Docker, secrets) were reviewed only where present in repo.
