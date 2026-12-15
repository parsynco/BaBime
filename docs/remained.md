# InsuHub — Remaining Work (Gap Analysis 0 → 100)



> This file is the single source of truth for the gap between the technical specification

> (`docs/01` … `docs/16`) and the current implementation. It is updated as work lands.

> Status legend: `[x]` done and verified, `[~]` partial, `[ ]` not implemented.

>

> Last verified baseline (2026-12-15): `dotnet build` (Debug and Release) 0 warnings / 0 errors, 337 tests (120 domain + 217 integration);

> All 120 domain + 217 integration tests pass (0 failed) in the 2026-12-15 run;

> the previously date-dependent ReportServiceTests failure is fixed in this run.

> no pending EF model changes, Dana ExtraLight embedded in the policy PDF.

> Customer SPA production build passes.



## 0. How to read the IDs



- `BO-*`, `FR-*`, `NFR-*`, `VER-*`, `S*`, `ADR-*`, `O*`, `P*` are the stable identifiers from the

  specification. Never renumber them; append new requirements instead.

- “P0” = MVP blocker, “P1” = first commercial release, “P2” = after MVP.



---



## 1. Critical architecture gaps (block every other feature)



- [x] **Durable core aggregates.** Inquiries, quotes, orders, payments, policies, discount

      transfers, and their documents are persisted as tenant-scoped aggregate snapshots in

      `business_records`; every store has `SaveAsync` and every mutation persists explicitly.

      - [x] EF Core persistence for inquiries.

      - [x] EF Core persistence for quote sets and quotes.

      - [x] EF Core persistence for orders and order events.

      - [x] EF Core persistence for payments (idempotency + authority lookups).

      - [x] EF Core persistence for policies (unique `tenant + company + policy number`,

            unique `tenant + order`, enforced by unique natural-key index).

      - [x] EF Core persistence for discount transfer requests (atomic active-request rule).

      - [x] EF Core persistence for discount documents metadata.

      - [x] Sequence allocation (order number, transfer request number) via `business_counters`.

      - [x] Tenant isolation on `tenant_code` for every lookup and listing.

      - [~] Database-level RLS/query filter for `business_records` (repository scoping is

            enforced; add RLS when the production engine is fixed).

      - [x] Integration test: data survives a new DbContext and a new host.

      - [x] Migration `DurableBusinessRecords` + `OutboxMessages` applied.

- [x] **Customer identity persistence.** OTP challenges, refresh tokens and rate-limit

      windows are stored as aggregates; restarts keep sessions and limits.

      - [x] `customer_otp_*`, `staff_device_otp_*`, `customer_refresh_token` aggregates.

      - [x] Refresh-token rotation with reuse detection and revocation on suspension.

- [x] **Staff device OTP persistence** (multi-instance login).

- [x] **Policy document storage.** PDFs are written to `Policies:DocumentStorageRoot` with

      path-escape protection; metadata keeps the HMAC download token.

- [x] **Notification outbox.** Durable `outbox_messages` with retry/backoff, dead-letter state,

      SMS + SMTP email channels and per-message delivery attempts.

      - [x] Outbox table and enqueue with the business change.

      - [x] Background dispatcher with exponential backoff and dead-letter state.

      - [x] SMS + email channels, per-message delivery records.

      - [x] Idempotent policy-issued notification (dedupe key + outbox state).

- [x] **Payment reconciliation.** Redirected payments are reconciled against the gateway.

      - [x] Gateway status API (`Mock`, ZarinPal `/status.json`).

      - [x] Scheduled worker + `POST /api/v1/admin/payments/reconcile`; success marks the

            payment verified, the order paid and triggers issuance.

- [~] **Secrets and keys.** Production startup fails when `Policies:DocumentTokenKey` or

      `Jwt:SigningKey` is missing, left at a dev value, or shorter than 32 characters.

      - [x] Startup guard in non-development environments.

      - [x] Document token key rotation: new tokens carry a key id; previous keys stay accepted

            during the rotation window, and the startup guard validates each previous secret.

- [x] **Stable single source of plan/quota data** — plans, subscriptions and consumption are

      EF-backed; SMS/OCR quotas are enforced before the side effect (FR-BIZ-002).

- [x] **FarazSMS shared service** (`IFarazSmsService`) — typed client for the IranPayamak Open API

- [x] **Shared encryption service** (`IEncryptionService`) — AES-256-GCM authenticated encryption for

      sensitive data at rest and in transit. Key/Passphrase from `Encryption:*` config (secrets guard in

      non-dev), key rotation via `PreviousKeys`, plus `EncryptedStringConverter` for EF Core columns.

- [x] **Shared file-security guard** (`IFileSecurityGuard` + `FileUploadSecurityMiddleware`) —

      high-security upload protection platform-wide (filename hardening, dangerous/blocked extensions,

      double extensions, magic-byte verification, embedded script/active-content detection, malware

      scan fail-closed). Config in `FileSecurity:*`.

      (`https://api.iranpayamak.com`): pattern/simple/keyword/peer-to-peer send, sample, balance,

      profile and line queries. Retries transient failures with backoff, returns typed results and

      adapts to `ISmsSender` (`Sms:Provider=farazsms`). Configure `Sms:ApiKey`, `Sms:Sender` and the

      optional `Sms:OtpPatternCode` / `Sms:OtpPatternVariable` for the OTP pattern path.



---



## 2. Functional requirements — P0 remaining



### 2.1 Authentication and access



- [x] **FR-AUTH-003** staff refresh-token rotation: rotating, cookie-bound tokens with a token

      family, replay detection that revokes the family, and revoke-all on suspend/delete.

- [x] **FR-AUTH-008** staff lockout: five failures in fifteen minutes lock the email for

      fifteen minutes (durable EF implementation, configurable under `StaffLogin`).

- [x] **FR-RBAC-001 / FR-EXP-001..006** expert and discount-review APIs accept

      `issuance_expert`, `issuance_supervisor`, `tenant_admin`, `platform_admin`; finance and

      support policies are defined for future pages.

- [x] **FR-RBAC-008** platform support read-only access (`/admin/support`): tenant/order view

      only, no mutation handlers, `support.tenant_view` and `support.order_view` audit entries.

- [x] Password policy: NFR-SEC-002 ≥10 characters is enforced by the service and shown in the

      invitation/reset UI.



### 2.2 Verification, quotes, issuance (external provider blockers)



- [ ] **FR-VER-01/02/03** real Shahkar/Postal/Insurance-history providers (HTTP adapters exist,

      configuration pending O1/O2/O5).

- [ ] **FR-DT-001/002** real transferor discount + relationship providers (mock only).

- [ ] **FR-QUOTE-001** real insurer pricing adapters (mock sources only).

- [~] **FR-POL-001** real insurer issuance adapter: `HttpInsurerIssuer` (`src/InsuHub.Infrastructure/Policies/HttpInsurerIssuer.cs`) POSTs to `{InsurerIssuance:BaseUrl}{InsurerIssuance:IssuePath}` with `X-Api-Key` and maps 5xx/network to `ISSUER_UNAVAILABLE`, other non-2xx to `ISSUER_REJECTED`, bad/missing policy number to `ISSUER_INVALID_RESPONSE`; registered per company code beside the mock fallback (config disabled by default). Exact insurer endpoint shape/auth/credentials remain external (O5).

- [x] **FR-EXP-010** policy-number uniqueness is enforced in the database by

      `ux_business_records_natural_key` on `(TenantCode, RecordType, Scope, NaturalKey)` (in

      addition to the in-memory check).

- [ ] **FR-DT-013** real OCR provider (mock).



### 2.3 Payments, policies, notifications



- [x] **FR-PAY-003** reconciliation of pending/unknown payments.

- [x] **FR-POL-003** durable filesystem storage for the policy PDF.

- [x] **FR-POL-004** email delivery of the issued policy + per-channel delivery tracking.

- [x] **FR-NOTIF-001** OTP, issuance SMS/email, successful-payment, document-request and

      discount-transfer (pending-review/approved/rejected/expired) notifications are queued to

      the outbox and the in-app inbox; referral credit notifies both tenant admins.

- [x] **FR-NOTIF-004** retry/backoff + dead-letter state in the outbox.

- [x] **FR-BIZ-002** SMS and OCR calls are rejected with `PLAN_SMS_QUOTA_EXCEEDED` /

      `PLAN_OCR_QUOTA_EXCEEDED` once the monthly plan quota is exhausted.

- [ ] **FR-BIZ-006** Moadian-compatible invoice (blocked by O6).

- [x] **FR-ADM-007** platform user/support account management (`/admin/platform-users`):

      invitation via the single-use staff invitation flow, suspend/activate/delete, self-action

      and last-platform-admin guards, session revocation and audit.

- [x] **FR-FILE-001** presigned/direct upload: `POST /api/v1/discount-transfers/{id}/documents/presign`

      issues a 15-minute HMAC ticket bound to tenant, customer, request, document type, file name,

      content type and declared size; `PUT /api/v1/discount-transfers/documents/upload/{token}`

      streams the body through the same magic-byte, size, malware, quota and OCR pipeline. The

      token never grants another customer access, and tampering/expiry returns 404.



---



## 3. Functional requirements — P1 remaining



| Area | Requirement | State |

| --- | --- | --- |

| Auth | FR-AUTH-004 password reset via email link | `[x]` |

| Auth | FR-AUTH-005 immediate session revocation | `[x]` |

| Auth | FR-AUTH-006 TOTP for platform roles (SHA-256, enrollment, single-use recovery codes, login challenge, disable flow); platform admins are MFA-gated until enrollment and cannot disable TOTP | `[x]` |

| Customers | FR-CUST-004 resume case with tracking code | `[x]` |

| Customers | FR-CUST-007 legal page links inside SPA (`/about`, `/terms`, `/privacy`) | `[x]` |

| Quotes | FR-QUOTE-005 body-liability product (product-aware quotes, admin company toggle, SPA body selection, combined issuance) | `[x]` |

| Quotes | FR-QUOTE-007 sorting/filtering (`price_asc\|price_desc\|company\|discount_desc` + company filter); API and SPA | `[x]` |

| Discount transfer | FR-DT-008 owner-death flow | `[x]` |

| Experts | FR-EXP-007 order event history endpoint (`GET /api/v1/expert/cases/{id}` returns `events`) | `[x]` |

| Experts | FR-EXP-009 escalation to supervisor (`POST /api/v1/expert/cases/{id}/escalate`) | `[x]` |

| Payments | FR-PAY-005 downloadable receipt (`GET /me/orders/{id}/receipt`) | `[x]` |

| Payments | FR-PAY-006 combined payment (one order/payment for third-party + body) | `[x]` |

| Policies | FR-POL-006 endorsement/cancellation | `[x]` |

| Policies | FR-POL-009 annual archive/export | `[x]` |

| Tenant | FR-TNT-004 custom domain (token verification, host resolution, `/admin/domain`; TLS remains O9) | `[x]` |

| Tenant | FR-TNT-005 tenant invoice view (`/admin/invoices`) | `[x]` |

| Tenant | FR-TNT-007 quota/expiry warnings at 80/100 % (users/cases/OCR/SMS + trial/suspension/expiry) | `[x]` |

| Admin | FR-ADM-009 platform dashboard (active tenants, monthly subscription revenue, integration errors) | `[x]` |

| Admin | FR-ADM-010 feature flags (per-tenant, enforced for discount transfer; `/admin/flags`) | `[x]` |

| Admin | FR-ADM-013 circuit-breaker dashboard | `[x]` |

| Files | FR-FILE-005 retention/deletion policy | `[x]` |

| Notifications | FR-NOTIF-002 email | `[x]` |

| Notifications | FR-NOTIF-003 in-app notifications (`/api/v1/me/notifications`) | `[x]` |

| Notifications | FR-NOTIF-005 SMS blocklist (`/admin/sms-blocklist`, enforced by the outbox worker) | `[x]` |

| Billing | FR-BIZ-004 plan usage alerts (dashboard users/cases/OCR/SMS at 80 %) | `[x]` |

| Billing | FR-BIZ-008 configurable period discount per plan (`quarterly_discount_percent`, `yearly_discount_percent`, admin UI, invoice calculator) | `[x]` |

| Billing | FR-BIZ-010 referral credit (one free month for both tenants after the referred tenant's first paid invoice) | `[x]` |

| Billing | FR-BIZ-011 contractual discount (0–30 % cap, audited) | `[x]` |

| Billing | FR-BIZ-013 auto-renewal | `[x]` |

| Billing | FR-BIZ-014 expiry reminders (30/14/7-day stages, once per stage) | `[x]` |

| Billing | FR-BIZ-016 automatic trial (expired trial converts to a billable period) | `[x]` |

| Billing | FR-BIZ-017 suspension after 3 failed invoices | `[x]` |

| Billing | FR-BIZ-023 immediate plan upgrade | `[x]` |



Platform MFA migration: `PlatformTotpMfa`. Billing lifecycle migrations:

`SubscriptionLifecycleAndContractDiscounts` and `ReferralCreditsAndReminderStages`. A suspended tenant keeps all data but receives

`403 TENANT_SUSPENDED` from the API and is redirected to `/suspended` from Razor pages; platform

roles are exempt. Combined orders issue both policies through the same insurer adapter; if the

second (body) issuance fails after the main policy, the failure is audited as

`policy.body_issue_failed` for expert follow-up rather than rolling back the paid main policy.



---



## 4. Functional requirements — P2 (post-MVP)



- [~] FR-AUTH-007 SSO: configurable OIDC for platform admins/support (`StaffSso:*`), verified-email account linking, allowed-domain option, and MFA gate still enforced after SSO. Requires an external IdP/client configuration; no production IdP is wired in this repo.

- [ ] FR-AUTH-008 (P1 in spec, already implemented) — see section 2.1.

- [x] FR-CUST-009 saved vehicles (API + durable store + integration coverage); guest inquiries filed with a mobile number are linked to the customer on successful OTP login (EF + in-memory), covered by `GuestInquiryLinksToCustomerAfterOtpLogin`.

- [x] FR-DT-010 discount-preservation certificate (PDF + code + verification query).

- [x] FR-AUTH-007 login history: staff login attempts persisted and exposed via `/api/v1/me/login-history` (last 20).

- [x] FR-EXP-008 internal notes (API + durable store + integration coverage).

- [x] FR-PAY-008 gateway settlement/fee reconciliation report: `/api/v1/admin/settlement/report` runs the live reconciliation sweep, then reports invoice totals, verified gateway totals, optional fee estimate from `Payments:ZarinPal:FeeRateBps` (basis points, 0 = not configured), and discrepancies: `payment_without_order`, `amount_mismatch`, `gateway_not_paid`, `gateway_status_failed`, `gateway_unreachable`, `unreconciled_payment`, `overdue_invoice`. Real gateway fee data still depends on the chosen provider contract. The report now lists all tenant payments via `IPaymentStore.ListForTenantAsync` (EF + in-memory), so `payment_without_order` is reachable for orphan payments.

- [x] FR-POL-007 insurer policy status inquiry/sync: `GET /api/v1/admin/insurer-status/query` resolves the local policy (tenant + insurer + number), persists a non-unknown insurer status onto the local policy (`InsurerStatus`/`InsurerStatusCheckedAt`), saves and audits `policy.insurer_status_synced` on change, and returns `matchedPolicyId`/`synced`. `unknown` never overwrites local data. Real HTTP adapter `HttpInsurerPolicyStatusSync` now exists (`InsurerStatus:Enabled/BaseUrl/ApiKey/StatusPath/TimeoutSeconds`); stub returns `unknown` when disabled/not configured. The exact insurer endpoint shape/auth is still external.

- [x] FR-POL-008 preservation-certificate generation (same artifact as FR-DT-010).

- [x] FR-ADM-011 reprocess case / rerun issuance: `/api/v1/admin/maintenance/reprocess` reruns issuance + reconciliation, optional `rebuildDocument` regenerates the policy PDF (executor identity from staff claims, audited). Relaxed inquiry re-run stays with the inquiry worker.

- [x] FR-ADM-012 tenant data export: `/api/v1/admin/maintenance/export/{tenantCode}` dumps all aggregate record types; `?encrypted=true` stores the AES-256-GCM ciphertext as a tenant export record and returns a 15-minute HMAC-signed download link (`GET /api/v1/admin/maintenance/export-download/{exportId}`, PlatformAdmin group, token + expiry + tenant validated; tampered/expired/missing token returns 404).

- [x] FR-ADM-014 rejection-reason catalog (admin API + durable store).

- [x] FR-NOTIF-006 per-user channel preferences (API + enforcement in customer notifications) and platform template management: versioned templates with `{{variable}}` preview under `/api/v1/admin/notification-templates` (durable + in-memory stores), covered by `NotificationTemplatePreviewAndVersioningWorks`.

- [x] FR-BIZ-009 pro-rata mid-period change: pending credit is stored on the subscription at plan-change time (`TenantSubscription.PendingProRataCredit`) and applied (clamped to the taxable base) on the next invoice; SQL Server migration `P2BillingLoyaltyAndProRata`.

- [x] FR-BIZ-012 loyalty discount (5% after 12 months): `IsLoyaltyEligible` (>= 12 months from `StartedAt`) wired in `InvoiceService`; discount capped at 30% combined (period + contract + loyalty) in the calculator; persisted as `loyalty_discount`/`prorata_credit` lines.

- [x] FR-BIZ-018 financial reconciliation report: `/api/v1/admin/settlement/report` includes the discrepancy list and gateway block (see FR-PAY-008). Per-transaction gateway amounts still depend on the real gateway adapter.

- [x] FR-BIZ-019 refund request workflow: request/approve/reject endpoints + store (in-memory + EF), claims-based tenant/actor resolution in `RefundEndpoints`; only paid invoices can be refunded, one pending request per invoice, approve/reject require a pending request and return 404 `REFUND_NOT_FOUND` for a missing request (409 for a wrong state).

- [x] FR-BIZ-020 corrective invoice issuance: `/api/v1/admin/refunds/corrective-invoice` (void + reissue) requires an existing refund request (404 `REFUND_REQUEST_NOT_FOUND` otherwise) and links the corrective invoice id onto that refund request.

- [x] FR-BIZ-021 one-time setup fee per plan (first invoice only, wired in calculator; migration added).



---



## 5. Non-functional requirements



- [x] **NFR-SEC-002** staff passwords require ≥10 characters; hashing uses Argon2id

      (`Konscious.Security.Cryptography.Argon2`, OWASP m=19MiB/t=2/p=1); legacy PBKDF2 `v1`

      hashes still verify and are re-hashed to Argon2id on next successful login.

- [~] **NFR-SEC-005** `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`,

      `Permissions-Policy` and a CSP are sent; script-src now uses a per-request nonce and no

      longer allows 'unsafe-inline' (inline `<script>` in Razor pages carries the nonce);

      style-src keeps 'unsafe-inline' for inline style attributes until they are refactored.

- [x] **NFR-SEC-008** global 100 req/min per IP limiter (disabled in `Testing`); OTP and

      payment limits exist. Per-national-ID inquiry limit (20 inquiries/hour per national ID,

      in-memory fixed window; multi-instance needs a shared store) added to `InquiryService`

      and enforced by `IInquiryRateLimiter` / `InMemoryInquiryRateLimiter` (429 on exceed).

- [x] **NFR-SEC-011** dependency/SCA scanning in CI (`dotnet list package --vulnerable --include-transitive` and `pnpm audit --audit-level high`). Transitive SQLite native package pinned to a non-vulnerable version.

- [~] **NFR-SEC-013 / §6.5** append-only guarantee enforced at DbContext level; retention service + admin purge endpoints (`/api/v1/admin/maintenance/audit-retention/*`) and runbook. Background worker removed (cron-triggered via API).

- [x] **NFR-COMP-002/004** append-only consent capture (`/api/v1/me/consents`); data-access /

      deletion request workflow added (`/api/v1/me/data-requests/{access,deletion}`, list, plus

      `/api/v1/admin/data-subject-requests` approve/reject) with durable store and audit.

      Actual deletion remains subject to legal retention (10 years for policy/financial records).

- [~] **NFR-OPS-001..005** `X-Trace-Id` propagated; `/metrics` Prometheus endpoint added;

      alert rules (`ops/prometheus/alerts.yml`), runbook (`docs/runbook.md`), Grafana dashboard

      (`ops/grafana/dashboard.json`). Metrics middleware records request counts, durations, errors.

- [x] **NFR-MNT-005** OpenAPI document available at `/swagger/v1/swagger.json` (Swashbuckle); Swagger UI enabled in development. Integration smoke test covers the document.

- [x] **NFR-MNT-001/004** CI gates: `dotnet format whitespace --verify-no-changes`, Release build with warnings-as-errors, tests with XPlat coverage, ReportGenerator line-coverage floor (45%), vulnerable-package scan, `pnpm audit`, web build, and EF migration checks.

- [~] **NFR-UX-002/006** WCAG audit documented (`docs/accessibility-audit.md`); skip links,

      landmarks, ARIA, focus rings added to both SPAs; inquiry form drafts persisted to

      localStorage (`insuhub.customer.inquiry.draft`). Automated axe run pending CI wiring.

- [~] **NFR-PERF-006** k6 load test script (`ops/k6/tenant-load-test.js`) + CI workflow

      (`.github/workflows/k6-load.yml`); horizontal-scale verification pending shared-store setup.

- [x] **NFR-AVL-007** durable outbox queue (`EfOutboxStore` + `OutboxWorker`) with retry/backoff;

      backpressure via bounded batch size (max 200).

- [~] **NFR-DR-001..004** documented RPO 1h / RTO 4h in `docs/runbook.md`; drill procedure

      documented; actual drill execution pending staging environment.

- [ ] **RPO/RTO** evidence collection for the pilot exit criteria.



---



## 6. Open external decisions (block code or launch)



| ID | Decision | Owner | State |

| --- | --- | --- | --- |

| O1 | Heda (identity) contract | product | open |

| O2 | Sanhab (insurance history) contract | product | open |

| O3 | ZarinPal merchant | product | chosen, sandbox |

| O4 | SMS provider production contract | ops | open |

| O5 | Insurer pricing contracts | product | open |

| O6 | Moadian invoice integration | finance | open |

| O7 | Plan prices in seed (currently 0) | finance | open |

| O9 | Custom domain / TLS strategy | ops | open |

| O10 | Retention durations | legal | open |

| O13 | Dana / FontAwesome licenses | legal | Dana files added, license pending |

| P1 | Production database | ops | SQL Server only (PostgreSQL removed) |

| P2 | Dana license | legal | open |

| P3 | SMS sender lines | ops | open |

| P4 | OCR provider | product | open |

| P5 | ZarinPal MerchantId | finance | open |

| P6 | Plan price + VAT | finance | open |

| P7 | Domain + TLS | ops | open |



---



## 7. Documentation drift and quality debt



- [x] `README.md` / `docs/15-roadmap.md` / `docs/16-pilot-readiness.md` describe Dana ExtraLight

      with the Vazirmatn fallback; license remains O13/P2.

- [ ] `docs/16-pilot-readiness.md` §16.7 items (real integrations, monitoring) remain open; the

      Dana-PDF item is technically done, license pending.

- [x] `docs/15-roadmap.md` S10/S12 tenant-consumption drift corrected.

- [x] `docs/08-api-design.md` endpoint list corrected to match implementation: removed

      `/me/customers`, `/me/orders/{id}/resume`, `/discount-transfers/{id}/cancel`,

      `/payments/{id}/refund`, `/orders/{id}/notes`, `/orders/{id}/events`,

      `/orders/{id}/reprocess`; added receipt, presign/direct-upload, expert case endpoints,

      maintenance reprocess/export, payment reconcile, and discount-transfer review paths.

- [x] 71 empty/garbled comments in 57 files from the Persian→English comment migration

      removed (automated, build verified).

- [ ] `docs/05` counts vs implementation should be regenerated after this work.



---



## 8. Implementation order used for this pass



1. Persistence foundation (section 1) — every later item depends on it.

2. Outbox, email, retries, reconciliation, quota enforcement (section 2.3).

3. Auth/RBAC/admin (section 2.1 + FR-ADM-007).

4. P1 product gaps (section 3) that do not need external contracts.

5. Hardening (section 5) and documentation/comment cleanup (section 7).

6. Full verification: build, migrations check, tests, web build.



## 10. Landed in the 2026-12-01 P2 pass



- P2 store fixes: `EfNotificationPreferenceStore.FindAsync` scope mismatch corrected (was querying

  with `null` scope while `ToRecord` persisted `Scope = OwnerType`); `InMemoryCaseNoteStore` now

  keys by note id and filters by tenant code.

- Repository list methods now sort in-memory (LINQ to Objects) instead of translating

  `DateTimeOffset` ordering to SQL, fixing SQLite durability for all aggregate listings.

- Admin API for rejection-reason catalog (FR-ADM-014): list/get/create/update under

  `/api/v1/admin/rejection-reasons` (platform-admin gated).

- Per-user notification channel preferences (FR-NOTIF-006) enforced in `CustomerNotificationService`:

  in-app, SMS and email are each skipped when the corresponding preference is disabled.

- `DurableP2StoreTests` (4 integration tests): saved vehicle, case note, notification preference,

  and rejection reason survive a provider restart on SQLite.

- `docs/remained.md` P2 section updated: FR-CUST-009, FR-EXP-008, FR-ADM-014, FR-NOTIF-006

  marked `[x]`.

- **Next phase (same day):** preservation-certificate store/service/admin endpoints + PDF

  (`FR-DT-010/FR-POL-008`); staff login history contract/service + `/api/v1/me/login-history`

  (`FR-AUTH-007` history); audit-recorded reprocess and tenant invoice-export endpoints

  (`FR-ADM-011/012` partial); invoice calculator pro-rata credit + loyalty-discount lines

  (`FR-BIZ-009/012` partial); setup fee on first invoice + migration (`FR-BIZ-021`).

  Still open/blocked: full tenant data export, FR-BIZ-018 reconciliation report, full SSO IdP

  wiring, real insurer status adapter, production IdP for SSO.

- **Next phase (same day, continued):** refund request workflow (request/approve/reject,

  store + endpoints), corrective invoice issuance (void + reissue), gateway settlement report

  endpoint, insurer status sync adapter (stub) + endpoint, reprocess endpoint now reruns issuance

  + reconciliation. Build passes (0 warnings / 0 errors); integration suite `172 passed / 1 failed`

  (same pre-existing `ReportServiceTests.UsageBillingReportsPlanLimitsAndIssuedInvoices`).

- **Also completed this phase:** API key management (create/list/revoke), full tenant data export

  via `/api/v1/admin/maintenance/export` (aggregate all record types), platform financial

  reconciliation overview (`FR-BIZ-018` merged report).

- Verification: `dotnet build` 0 warnings / 0 errors, integration suite `172 passed / 1 failed`

  (same pre-existing `ReportServiceTests.UsageBillingReportsPlanLimitsAndIssuedInvoices`).



---



## 9. Landed in the 2026-11-30 pass



- `business_records`, `background_jobs`, `business_counters`, `outbox_messages` migrations.

- EF stores for inquiry, quote, order, payment, policy, discount transfer/document.

- Durable OTP/refresh/device-OTP/rate-limit and filesystem policy PDFs.

- Durable inquiry jobs, notification outbox (SMS + SMTP, retry/backoff, dead-letter).

- Payment status API, scheduled reconciliation and admin reconcile endpoint.

- Staff login lockout, expert/finance/support RBAC policies, plan SMS/OCR quota guard.

- Printable payment receipt, trace-id and baseline security headers, 10-char password policy.

- `DurableStoreTests` (3 integration tests): restart, sequence and PDF-on-disk.

- Staff password reset by one-time email link (`/admin/forgot`, `/admin/reset`), single use,

  expiry and hashed token storage; in-memory fallback for demo/test hosts.

- Per-tenant feature flags with admin page and enforcement in discount-transfer precheck.

- Custom tenant domains: one-time token at `/.well-known/insuhub-domain.txt`, HTTPS verification,

  admin page and host-to-tenant resolution in `TenantSurfaceMiddleware` (DNS/TLS operations stay O9).

- Tenant invoice page, in-app notification inbox, quote sorting/filtering, consent capture,

  per-tenant SMS blocklist, expert escalation and a global per-IP rate limiter (skipped under

  the `Testing` environment).

- Durable-mode DI is now validated with `ValidateScopes`/`ValidateOnBuild` in `DurableStoreTests`;

  scoped outbox stores and notifiers no longer sit behind singleton hosted services.

- Staff refresh-token rotation (FR-AUTH-003), production secret fail-fast, ≥10-character password

  policy, platform support read-only browser (FR-RBAC-008) and platform account management

  (FR-ADM-007).

- Customer notifications now cover successful payment and discount-transfer/document-request

  states through the outbox and in-app inbox; non-durable hosts use an in-memory outbox.

- Tests: `StaffRefreshTokenTests` (rotation/replay/revoke) and `PlatformSupportTests`

  (read-only support access + audit, platform support invitation).

- Signed direct-upload tickets (FR-FILE-001): presign endpoint, owner-bound PUT endpoint,

  shared metadata/byte validation, and an integration test for owner-only access and size limits.

- Document-token key rotation: key id in new tokens, previous-key acceptance, startup validation,

  and a rotation test.

- P1 start: configurable quarterly/yearly plan discounts (domain, EF migration, admin UI, invoice

  calculator), customer SPA legal links, quote sorting/company filtering, and rebuilt SPA assets.

- FR-AUTH-006: TOTP MFA for platform roles at `/admin/security`, SHA-256 RFC 6238 verification,

  eight single-use recovery codes, login challenge before sign-in, audited enable/disable, and

  migration `PlatformTotpMfa`. Login coverage includes RFC vectors, enrollment, TOTP login, and

  recovery-code replay rejection.

- Billing lifecycle integration coverage: auto-renewal idempotency, expired-trial conversion,

  once-only 30/14/7-day reminders, and suspension after the third failed invoice. This exposed

  and fixed a threshold-selection bug that previously sent only the 30-day reminder.

- Platform admin TOTP enforcement: unenrolled platform admins are redirected to `/admin/security`,

  all other admin pages/APIs return MFA redirect/403 until enrollment, and enforced admins cannot

  disable TOTP. `StaffMfa:RequirePlatformAdminTotp` defaults to true.

- FR-AUTH-007 platform SSO: configurable OIDC (`StaffSso:*`) with PKCE, verified-email account

  linking, optional allowed-email-domain list, and MFA challenge/enrollment after SSO. Disabled

  by default; no production IdP credentials are committed.

- CI gates: whitespace format verification, Release build, coverage collection with 45% line floor,

  .NET vulnerable-package scan, `pnpm audit --audit-level high`, SPA build, EF migration checks,

  and Swagger/OpenAPI smoke coverage.

- Verification: `dotnet build` 0 warnings/0 errors, 274 tests green, no pending model changes.

- **NFR hardening pass:** Argon2id password hashing (`NFR-SEC-002`, legacy PBKDF2 re-hashed on

  login); audit append-only guard + retention service and admin endpoints (`NFR-SEC-013`);

  `/metrics` Prometheus endpoint, alert rules, runbook, Grafana dashboard (`NFR-OPS-001..005`);

  k6 load-test script + workflow (`NFR-PERF-006`); horizontal-scale compose override, nginx

  round-robin, smoke script and audit (`NFR-PERF-007`, `docs/horizontal-scale.md`); WCAG audit

  doc + skip links/landmarks/ARIA and inquiry form drafts (`NFR-UX-002/006`,

  `docs/accessibility-audit.md`). Verification: `dotnet build` 0 warnings/0 errors; integration

  suite 172 passed / 1 pre-existing failure; SPA typecheck green.


---

## 11. Landed in the 2026-12-02 pass (limitations sweep)

- **SQLite LINQ translation fix:** `EfBackgroundJobStore.LeaseAsync` and `EfOutboxStore.LeaseAsync` now sort
  in-memory (LINQ to Objects) instead of translating `DateTimeOffset` ordering to SQL, matching the
  earlier aggregate-listing fix; durable worker leases no longer throw on SQLite.
- **Customer OTP login ported to Razor Pages:** `/app/login` (phone) + `/app/login/code` (OTP verify)
  with customer JWT stored in an `insuhub.customer.access` HttpOnly cookie and refresh cookie;
  JwtBearer now reads the access token from the cookie so Razor pages authenticate customers.
  Logout at `/app/logout`.
- **Resume-case flow ported to Razor:** `/app/resume` (requires customer auth) looks up an order by
  number within the 72-hour window and offers online payment + simulate; links added to `/app`.
- **Motorcycle handoff display:** `/app/details` now shows the plate (including motorcycle
  handoff) so the details step is no longer plate-less.
- **Build/test verification:** `dotnet build InsuHub.sln` 0/0; domain 105 passed; integration 198
  passed; `pnpm build` succeeded.
- **Still open/blocked:** real provider adapters (Shahkar/Postal/insurance history, insurer
  pricing/issuance, OCR, transferor discount/relationship) and Moadian invoicing depend on
  O1/O2/O5/O6; issuer discount-review SPA remains React (expert tooling, auth-integrated via
  `/admin/login`); authenticated resume flow is functional but the full authenticated inquiry
  submission still uses the guest endpoints in Razor (customer token not yet wired to inquiry
  submission in Razor).


---

## 12. Landed in the 2026-12-15 deep P2 pass

- FR-ADM-012: encrypted tenant export is stored (`tenant_export` aggregate, EF + in-memory) and served through a 15-minute HMAC-signed link; tampered/expired/missing token returns 404. FR-ADM-011 reprocess accepts `PolicyId` for rebuild-only requests (`ReprocessRequest.OrderId` nullable); audit purge uses the real claims actor.
- FR-PAY-008/FR-BIZ-018: settlement report runs `ReconcileAsync` first, then live gateway status checks per verified payment (`gateway_not_paid`, `gateway_status_failed`, `gateway_unreachable`), `amount_mismatch`, and a `gateway` block with an optional fee estimate (`Payments:ZarinPal:FeeRateBps`). The `ZarinPalOptions` parameter carries `[FromServices]` so the host does not treat it as a request body.
- FR-POL-007: insurer status is persisted on the local policy (`Policy.InsurerStatus`/`InsurerStatusCheckedAt`, `PolicyState`, aggregate mappings); `unknown` leaves the policy unchanged; the endpoint saves and audits `policy.insurer_status_synced` on change.
- FR-BIZ-019/FR-BIZ-020: refund guards in both services (paid invoice only, one pending request, approve/reject require pending and return a not-found error for a missing request, mapped to 404/409 in `RefundEndpoints`); corrective-invoice requires an existing refund request and links `CorrectiveInvoiceId` onto it.
- Tests: `P2DeepGapClosureTests` (4 tests, names without underscores): insurer-status sync with the unknown stub, encrypted export + signed download + tampered token 404, refund approve/reject unknown id 404, corrective-invoice without a refund request 404.
- CI EF gate: `.github/workflows/ci.yml` runs the pending-model check and idempotent script for both migration assemblies with `Database__Provider=SqlServer`. Verified locally: exit 0 for both assemblies (default, `Database__Provider=SqlServer`). SQLite does not support idempotent scripts.
- SQL Server only (2026-12-15): PostgreSQL removed everywhere. `DependencyInjection.cs` defaults to SqlServer when `Database:Provider` is empty, throws for `Postgres`, `InsuHubDbContextFactory.cs` defaults to `UseSqlServer`, `Npgsql.EntityFrameworkCore.PostgreSQL` package removed, old Postgres migrations under `InsuHub.Infrastructure/Persistence/Migrations` deleted (SQL Server migrations in `InsuHub.Infrastructure.SqlServerMigrations` are now the single migration set), `TenantRlsInterceptor` rewritten to `sp_set_session_context` on SqlConnection, `src/InsuHub.Core/appsettings.json` provider now `SqlServer`. EF drift fixed: SqlServer pending-model check exits 0 for both assemblies.
- Real insurer adapter: `HttpInsurerPolicyStatusSync` (`src/InsuHub.Infrastructure/Policies/HttpInsurerPolicyStatusSync.cs`) POSTs `{insurerCode, policyNumber}` to `{InsurerStatus:BaseUrl}{StatusPath}` with `X-Api-Key`, parses `{success,data:{status,checkedAt,policyNumber},error}`, returns `unknown` on network/5xx/parse failure and `null` on 404; `StubInsurerPolicyStatusSync` stays when not configured. Registered in both EF and in-memory DI branches; `InsurerStatus` section added to `src/InsuHub.Core/appsettings.json` (disabled). Exact insurer endpoint shape/auth/credentials remain external.
- `ZarinPalOptions` is now also registered for the mock gateway, so the settlement report endpoint no longer 500s on the mock path.
- Tests: `P2MoreTests` (6 tests, names without underscores): HTTP insurer adapter success/503-unknown/404-null, rebuild-only reprocess by PolicyId, settlement report discrepancy + gateway block, insurer status sync via HTTP adapter persists `cancelled`. P2 filtered total now 12/12; full suite 120 domain + 214 integration passed.
- Still external: real insurer pricing/issuance endpoints, the exact insurer status endpoint shape/auth, real gateway fee contract, Shahkar/Postal/history, OCR, Moadian, production IdP for SSO, production RLS/TLS/DNS. Postgres is removed, not remaining.
- Verification (2026-12-15): Release build 0 warnings / 0 errors; tests 120 domain + 217 integration passed, 0 failed.
- Real insurer issuance adapter (FR-POL-001 partial): `HttpInsurerIssuer` + `InsurerIssuanceOptions` (`InsurerIssuance:Enabled/BaseUrl/ApiKey/CompanyCode/IssuePath/TimeoutSeconds`), wired via `RegisterInsurerIssuers` in `DependencyInjection.cs` (one HTTP issuer per company code when configured, mock issuers otherwise); settlement `payment_without_order` fix via `IPaymentStore.ListForTenantAsync` in contract + EF/in-memory stores. Tests: `P2InsurerIssuanceTests` (3 tests) + extended settlement orphan-payment assertion. EF SqlServer pending check exits 0.
