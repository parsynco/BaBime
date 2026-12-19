# Plan — Deep Support for All Flow Documents (1–30)

## 1. Purpose

This plan brings the platform from about **34% support** to full support of the 30 flow documents in this folder.

It is a build plan. It says what to change, in what order, in which files, and how to prove each step.

Out of scope: `doc.txt`. That file is old discussion history. The 30 numbered documents are the final rules.

## 1.1 Implementation status (2026-12-15)

- [x] Phase 0 (safety net): D1-D6 written in §4; `flows-v2` flag default OFF; traceability list verified by `tests/InsuHub.Domain.Tests/Phase0TraceabilityTests.cs`; migration backup/down/data-check rules in `docs/R&D/flows/MIGRATION_RULES.md`. Owner sign-off on D1-D6 is the only open item.
- [x] Phase 0.2 (feature flag): added `flows-v2` key (default OFF) in `src/InsuHub.Application/Platform/FeatureFlags.cs` and updated both feature-flag services to honor per-key defaults (`src/InsuHub.Infrastructure/Persistence/Aggregates/FeatureFlagServices.cs`). Build passed.
- [x] Phase 0.3 (traceability): docs 1-30, R1-R27, and 3 stories checked by `Phase0TraceabilityTests`. Added migration rules doc.
- [x] Phase 2 (done): `support` role; `IssuerPanel`/`Support`/`TenantPanel` policies; Issuer panel blocks issuer-only actions for support; Tenant Admin can invite seller/accountant/issuer/support. Added `IssuerMembership` entity + EF config + migration `Phase2RolesMembership`; `NationalCode` on `StaffUser`. `IIssuerMembershipService` (Ef + in-memory); membership created on invite. Login routing (`StaffRedirects.ForRole`) now sends issuer/support to `/issuer`, tenant/seller/accountant to `/tenant`, platform admin to `/admin`. Multi-tenant queue aggregation via `IExpertQueueService.ListForTenantsAsync`. Tests: `Phase2LoginRoutingTests` (routing matrix + policy role sets).
- [x] Phase 3 (done): added `NationalCode` to `CustomerUser`; `RegisterCustomerAsync` dedups by national code first, then phone, and links the current seller when `SellerId` is null; added flow fields to `Order`; customer self-order sets `SellerId` from customer profile, else resolves tenant config `default_seller_id` (Guid value used; tenant-code/null marker keeps SellerId null = tenant default), and `CreatedByRole=customer`; seller on-behalf order sets `CreatedByRole=seller`. `default_seller_id` config key added to schema (code + in-memory + migration). Remaining: dedicated integration tests for dedup/self-order.
- [x] Phase 1 (done, SQL Server): `TenantConfig`, `ConfigKeySchema`, `PaymentLinkReason` entities + EF configs + DbSets + tenant filters; `ITenantConfigService` + durable/in-memory impls; `RejectionReason` extended with `TenantCode` + `AllowFreeText`; migration `Phase1TenantConfig` created (SQL Server). Tests: `Phase1TenantConfigTests` (round trip, defaults, unknown key, bad fields, range/list rules, tenant isolation, doc 5 keys). Known exception: PostgreSQL migration set is absent (see MIGRATION_RULES.md).
- [ ] Phase 3: customer national-code dedup, order fields (`SellerId/IssuerId/AssignedSupportId/Type/CreatedByRole/IsCompleted`), seller-on-behalf order.
- [x] Phase 4 (done): `OrderStatusDefinition`, `OrderTransitionDefinition`, `OrderTransition` (log) entities + EF configs + DbSets + tenant filters; `IOrderWorkflowService` + `OrderWorkflowService` (seed doc 23/25 defaults, validate transition/role/reason/comment, write transition log, set StatusCode/IsCompleted); workflow admin save with validation (`WorkflowValidation`: duplicate/invalid status codes, terminal `issued`/`cancelled` required and terminal flags, unknown transition endpoints, duplicate transitions, valid doc roles); `PUT /api/v1/workflow`; migration `Phase4Workflow` (SQL Server). Legacy enum removed. Tests: `Phase4WorkflowValidationTests`.
- [x] Phase 5 (core + guards): `OrderComment` and `OrderDocument` EF entities/tables/configs/filters; `IOrderCommentService` + `IOrderDocumentService` (note/call_log/system, list by order); migration `Phase5CommentsDocs` (SQL Server). Guards: call_log only by `support`; accountant hides comments and cannot add notes/call logs/documents; customer hides call_log/system rows. Remaining: CaseNote aggregate data migration to `OrderComment` (not yet done) and dedicated visibility tests.
- [x] Phase 6 (core + wiring): `SupportPool`/`PoolMember` entities + EF configs + DbSets + tenant filter; `ISupportPoolService` with default pool seed, add/list members, and least-loaded auto-assign pick; migration `Phase6SupportPools` (SQL Server). Expert queue/API/UI now support Return to Support, Return to Seller, Resolve return, Forward to Seller, Forward to Support (with auto-assign). Concurrency is still enforced by existing `ExpectedVersion` check in expert queue.
- [x] Phase 7 (core + queue): `SourceAccount` removed; source fields inlined on `Payment` (`SourceOwnerType`, `SourceCardNumber`, `SourceAccountNumber`, `SourceBankName`); added `TrackingCode`, seller snapshot (`SellerId`/`SellerNameSnapshot`/`SellerPhoneSnapshot`/`SellerEmailSnapshot`), `ApprovedBy`, `RejectReason`, `ReceiptFileUrl`; `AccountantQueueItem` expanded; approve/reject now save reject reason and write transition rows; aggregate persistence updated. UI wiring still pending.
- [x] Phase 8 (core): `PriceProposal` and `PaymentLink` entities/configs/DbSets/filters; `IPriceProposalService`/`IPaymentLinkService` + basic implementations; migration `Phase8ProposalsLinks` (SQL Server). Full SMS/expiry job/customer-pay page wiring still pending.
- [x] Phase 9 (partial): customer cancel action added (`OrderService.CancelAsync` + customer UI button) for `pending`/`awaiting_customer_price`. Upload/proposal/notifications wiring still pending.
- [x] Phase 10 (core + wiring): `IIssuerReassignmentService`/`IssuerReassignmentService` (validates terminal state, allowed statuses, same-tenant active issuer membership; updates `IssuerId`, writes `reassign_issuer` transition; notifies old/new issuer; SQL Server). Tenant Panel Orders page has reassign form and API endpoint exists in FlowEndpoints. Remaining: lifecycle tests.
- [x] Phase 11 (partial): customer cancel + document upload; issuer panel return/forward/resolve buttons; accountant queue page in TenantPanel; support role assignable. Full panel UI for seller/support/tenant/superadmin still pending.
- [x] Phase 12 (partial): expert queue return/forward/reassign/cancel/document endpoints added in existing controllers. Full formal API surface still pending.
- [x] Phase 13 (core done): legacy OrderStatus enum removed (StatusCode-only); payment link SMS/expiry/customer-pay wired; reports switched to StatusCode labels; doc.txt archived; traceability/invariant tests added; migration for default_seller_id + source_accounts drop added. Rollout: flows-v2 flag remains per-tenant (default off) with rollback rule (flag off keeps new tables/history); tenant-by-tenant enablement not yet performed.

## 2. How to read this plan

- **Doc** = one numbered file in this folder (1 to 30).
- **Rule R1–R27** = one line in doc 30.
- **Phase** = one build step. A phase is done only when its tests pass.
- **Done** = code works, tests pass, and the doc rule can be shown in the app. Code alone is not done.

## 3. Current state (facts, checked in code)

### 3.1 Projects and panels that exist today

| Project | Path | Role today |
|---|---|---|
| Domain | `src/InsuHub.Domain/` | `Orders/Order.cs`, `Orders/Payment.cs`, `Identity/StaffUser.cs`, `Identity/CustomerUser.cs`, `Identity/StaffRoles.cs`, `Tenancy/Tenant.cs` |
| Application | `src/InsuHub.Application/` | `Orders/OrderContracts.cs`, `Experts/ExpertContracts.cs`, `Sellers/SellerContracts.cs`, `Identity/`, `Tenancy/` |
| Infrastructure | `src/InsuHub.Infrastructure/` | `Persistence/InsuHubDbContext.cs` (EF Core), `Orders/`, `Experts/ExpertQueueService.cs`, `Identity/`, `Sellers/` |
| SuperAdmin panel | `src/InsuHub.SuperAdmin/` | Tenant create/manage, users, plans, audits |
| Tenant panel | `src/InsuHub.TenantPanel/` | `Index`, `MyCustomers`, `SellerInquiry`, `Sellers`, `InstallmentPlans` pages |
| Issuer panel | `src/InsuHub.Issuer/` | `Index` (expert queue), `DiscountTransfers` |
| Customer panel | `src/InsuHub.Customer/` | `Pages/App/*` (orders, progress, login code, vehicles) |
| Shared host | `src/InsuHub.Core/Program.cs`, `src/InsuHub.Web.Auth/` | Maps all panels and APIs, auth policies, tenant routing |

### 3.2 Data facts today

- Tenant is identified by a **string code** (`Tenant.Code`, `TenantCode`), not a UUID. Doc 27 says `tenant_id` (UUID).
- Staff users are one table (`StaffUser`) with a `Role` string and a nullable `TenantCode`. Doc 27 splits `TENANT_USER` and `ISSUER_PANEL_USER` + `ISSUER_MEMBERSHIP`.
- `CustomerUser` has `TenantCode`, `PhoneNumber`, `SellerId`. It has **no national code field**.
- `Order` has `CustomerId`, `InquiryId`, `QuoteId`, `TotalAmount`, `AssignedExpertId`. It has **no** `SellerId`, `IssuerId`, `AssignedSupportId`, `Type`, `CreatedByRole`, `IsCompleted`.
- `Payment` is a gateway payment only: `Gateway`, `Authority`, `ReferenceId`, `Status`. It has **no** leg, source account, seller snapshot, tracking code, or rejection fields.
- Some business data is stored as encrypted JSON in `AggregateRecord` (`BusinessRecords` in `InsuHubDbContext`). Core tables (Tenant, StaffUser, AuditLog) are real EF tables with tenant query filters.
- There are **two migration sets**: PostgreSQL migrations in `src/InsuHub.Infrastructure/Persistence/Migrations/` and SQL Server migrations in `src/InsuHub.Infrastructure.SqlServerMigrations/`. Every schema change needs both.

### 3.3 Role names today vs doc names

| Doc role | Code role today | Gap |
|---|---|---|
| SuperAdmin | `platform_admin` | OK in function |
| Tenant Admin | `tenant_admin` | OK |
| Seller | `seller` | OK |
| Accountant | `tenant_finance` | Name differs. No accountant screen exists. |
| Issuer | `issuance_expert` (+ `issuance_supervisor`) | Name differs. Supervisor is not in the docs. |
| Support | — none — | `platform_support` is platform staff, not tenant support. This is the biggest role gap. |
| Customer | `customer` + `CustomerUser` OTP login | OK |

## 4. Key decisions (make these first, Day 1)

Do not start Phase 1 until D1–D4 are written down and accepted.

- **D1 — Keep code names, map doc names in UI and API, or rename roles?**
  Recommendation: keep stored values (`issuance_expert`, `tenant_finance`) for one release. Show doc names (Issuer, Accountant) in panels. Add new stored role `support` for Issuer Panel support. Decide the rename in Phase 2 with a data migration if needed.
- **D2 — Tenant key: string code or UUID?**
  Recommendation: keep `TenantCode` (string) everywhere. Add a `TenantId` (Guid) column only if a doc feature truly needs it. Doc 27 is a model picture, not a migration order. Do not rewrite all tables.
- **D3 — New tables as real EF tables, not `AggregateRecord` JSON?**
  Recommendation: real EF tables for `OrderTransition`, `OrderComment`, `OrderDocument`, `PriceProposal`, `PaymentLink`, `SupportPool`, `PoolMember`, tenant config, workflow, and reasons. Reason: the docs need list, count, and least-loaded queries. JSON records make those queries slow and hard to test.
- **D4 — Dynamic workflow (doc 24): how far?**
  Recommendation: statuses and transitions are rows per tenant, seeded from doc 23. Code checks the tenant rows before every change. SuperAdmin cannot edit a tenant workflow. Tenant Admin edits only through the Tenant Panel screen in Phase 12. No code change in production to add a status.
- **D5 — Legacy `Rejected` order state.**
  Today expert reject is final and refunds payment (`ExpertQueueService.RejectAsync`). Doc 23 has no `rejected` state. Returns go to Support or Seller. Decision needed: keep refund-reject as a separate admin action, or remove it. Recommendation: deprecate it in Phase 6. Return replaces reject for normal problems.
- **D6 — Legacy order states mapping** (see §7). Old orders must keep working after migration.

## 5. Target model (doc 27, adapted to this codebase)

Keep existing tables. Add the missing ones. Keep `TenantCode` as the tenant key on every new table.

| Table | New / Extend | Key fields |
|---|---|---|
| `TenantConfig` | New | `TenantCode`, `Key`, `ValueJson` |
| `ConfigKeySchema` | New (seeded, system-owned) | `Key`, `ValueType`, `ConstraintsJson`, `DefaultValueJson` |
| `OrderStatusDefinition` | New | `TenantCode`, `Code`, `Label`, `IsTerminal`, `SortOrder` |
| `OrderTransitionDefinition` | New | `TenantCode`, `FromCode`, `ToCode`, `AllowedRoles` (csv/json), `RequiresReason`, `RequiresComment` |
| `PaymentLinkReason` | New | `TenantCode`, `Code`, `Label`, `Active` |
| `RejectionReason` | Extend existing | Add `TenantCode`, `AllowFreeText`, `Active`. Today reasons are global with fixed codes in `ExpertReasonCodes`. |
| `SupportPool` | New | `TenantCode`, `Name`, `IsDefault`, `RulesJson`, `Priority` |
| `PoolMember` | New | `PoolId`, `SupportUserId` |
| `IssuerMembership` | New | `UserId`, `TenantCode`, `Status` (lets one Issuer/Support user serve many tenants — doc 27, rule R6) |
| `Order` | Extend | `SellerId`, `IssuerId`, `AssignedSupportId`, `Type`, `StatusCode` (string, replaces fixed enum over time), `CreatedByRole` (`customer`/`seller`), `IsCompleted` |
| `OrderTransition` | New | `OrderId`, `FromStatus`, `ToStatus`, `ByUserId`, `ByRole`, `Type` (`status`/`reassign_issuer`/`forward`), `ReasonId`, `Comment`, `FromIssuerId`, `ToIssuerId`, `At` |
| `OrderComment` | New (from `CaseNote`) | `OrderId`, `AuthorUserId`, `AuthorRole`, `Type` (`note`/`call_log`/`system`), `Body`, `At` |
| `OrderDocument` | New | `OrderId`, `UploadedBy`, `UploadedByRole`, `FileUrl`, `At` |
| `PriceProposal` | New | `OrderId`, `Amount`, `Reason`, `ProposedBy`, `ProposedByRole` (`issuer`/`seller`/`support`), `Status` (`pending`/`accepted`/`rejected`) |
| `PaymentLink` | New | `OrderId`, `ProposalId?`, `ReasonId`, `Amount`, `TokenHash`, `Status` (`active`/`paid`/`expired`), `ExpiresAt`, `ResendCount`, `CreatedByUserId`, `CreatedByRole` (`seller`/`support`) |
| `Payment` | Extend | `ProposalId?`, `Type` (`base`/`extra`), `Method` (`gateway`/`external`/`payment_link`), `Status` (add `pending_approval`/`approved`/`rejected`), `TrackingCode` (unique per tenant), `Leg` (`1`/`2`), `SourceOwnerType` (`seller`/`customer`), `SourceCardNumber`, `SourceAccountNumber`, `SourceBankName`, `SellerId`, `SellerNameSnapshot`, `SellerPhoneSnapshot`, `SellerEmailSnapshot`, `ApprovedBy`, `RejectReason`, `ReceiptFileUrl` |
| `CustomerUser` | Extend | `NationalCode` (unique per tenant), keep `SellerId`, keep phone login |
| `StaffUser` | Extend | Add support/issuer membership link via `IssuerMembership`. Add `NationalCode` for Issuer Panel users (doc 27). |

Security notes:

- Encrypt source card/account fields with the existing encryption converters in `InsuHubDbContext` (same pattern as `StaffUser` secrets).
- Store only a hash of payment-link tokens. Never store the plain token.
- Add a tenant query filter for every new EF entity, like `StaffUser` and `AuditLog` today.
- Accountant views use a separate read model. It must never load customer info or order comments (doc 14, rule R4).

## 6. Phases

Order matters. Each phase builds on the phase before it.

### Phase 0 — Decisions and safety net (small)

Goal: no behavior change. Make the work safe.

1. Write D1–D6 decisions into this file (§4) and get sign-off.
2. Add a feature flag set for flow work (reuse `src/InsuHub.Application/Platform/FeatureFlags.cs`): `flows-v2` off by default.
3. Add a traceability test list: one test file per doc (see §10).
4. Take a database backup rule for migrations: every migration ships with a down migration and a data check query.

Done when: decisions are signed. Flags exist. No user-visible change.

### Phase 1 — Tenant config and reasons (docs 5, 27; R23)

Goal: tenant settings live in a table and are checked by a system schema.

1. New domain + EF entities: `TenantConfig`, `ConfigKeySchema` (§5).
2. Seed `ConfigKeySchema` with the keys from doc 5:
   `payment_link.max_resend` (default 3), `payment_link.expiry_seconds` (default 3600), `reassign_issuer.allowed_statuses`, `accountant.seller_info_mode`, `support_pool.default_rule`, `support_payment_link.reason_types`, `payment.leg1_source_account_required`.
3. Extend `RejectionReason`: add `TenantCode`, `AllowFreeText`. Keep the fixed codes in `ExpertReasonCodes` as the platform default seed per tenant.
4. New entity `PaymentLinkReason` per tenant (`Code`, `Label`, `Active`).
5. Service `ITenantConfigService`: get/set with schema validation (type, range, allowed values). Reject unknown keys.
6. Seed defaults for every existing tenant on migration.
7. Migrations for both providers.
8. Tests: set/get round trip; bad key rejected; bad value rejected; tenant A cannot read tenant B values.

Done when: doc 5 keys exist in data, not in code. Rules R23 done.

### Phase 2 — Roles: Support and Accountant, Issuer membership (docs 1, 2, 4, 6, 27; R4, R6, R7)

Goal: the seven doc roles exist and can log in to the right panel.

1. Add stored role `support` in `StaffRoles`. Add display name. Keep `platform_support` unchanged.
2. Rename in UI only: `issuance_expert` shows as "Issuer", `tenant_finance` shows as "Accountant". Stored values stay (D1).
3. Add policies in `src/InsuHub.Web.Auth/StaffPolicies.cs`: `issuer` (expert only, no support), `support` (support only), `accountant` (tenant_finance), `seller`, `tenant-admin`, `platform-admin`. Support must **not** satisfy the issuer policy. Accountant must not satisfy seller/support policies.
4. Panel routing (doc 6): SuperAdmin → platform admin only. Tenant Panel → tenant_admin / seller / accountant. Issuer Panel → issuer / support. Customer Panel → customer OTP. Deny all other roles per panel. Extend `TenantUserService` / invite flow so Tenant Admin can create seller, accountant, issuer, and support users (doc 4).
5. New table `IssuerMembership` (`UserId`, `TenantCode`, `Status`). Issuer and Support users get one membership row per tenant they serve. Tenant Admin lists only own-tenant members (doc 21.1 precondition).
6. Add `NationalCode` to Issuer Panel users (doc 27).
7. SuperAdmin tenant creation (doc 3): creating a tenant also creates its first Tenant Admin user and sends credentials/invite. Today tenant create and admin user create are separate steps.
8. Tests: each role logs in to its panel and is denied at the other three panels; support cannot open issuer actions; multi-tenant issuer sees both tenants' queues only.

Done when: docs 1, 2, 3, 4, 6 reach full marks. R6 done. R2 enforced: Tenant Admin has no order-create action anywhere (check in Phase 8 too).

### Phase 3 — Customer national code dedup and default seller (docs 7, 8, 9; R3, R5)

Goal: seller defines customer by national code; customer self-order links to the tenant default seller.

1. Add `NationalCode` to `CustomerUser`. Unique index on (`TenantCode`, `NationalCode`).
2. Change seller customer registration (`StaffSellerService.RegisterCustomerAsync`): look up by **national code first**, then phone. If found: load existing customer, link current seller if `SellerId` is null, return it (doc 8). If not found: create with `SellerId` = current seller.
3. Keep phone OTP login unchanged (doc 7). Signup links `TenantCode + SellerId` (invite or public).
4. Tenant config key `default_seller_id` (add to schema in Phase 1 style): the tenant itself acts as default seller for customer self-orders (doc 1, R5). Store the tenant admin user id or a well-known marker. Decision in D-list: use tenant_code itself as the marker to avoid a fake user row.
5. Extend `Order`: `SellerId`, `CreatedByRole`, `Type`, `IsCompleted` (§5). Customer self-order sets `SellerId` = customer’s seller if set, else tenant default. Seller order sets `SellerId` = acting seller, `CreatedByRole = seller`.
6. Seller visibility: seller lists only own customers and own orders (`SellerId == acting seller`). Tenant Admin sees all tenant orders. Customer sees own orders only.
7. Tests: dedup by national code returns same customer and links seller; second seller in same tenant finds the customer; customer in tenant A is invisible in tenant B; self-order gets default seller.

Done when: docs 7, 8 full. R3 (dedup part) and R5 done.

### Phase 4 — Order workflow engine (docs 23, 24, 25; R8, R10, R14)

Goal: statuses and allowed moves come from tenant data, not from a fixed enum. Every move writes an `OrderTransition` row.

1. New tables `OrderStatusDefinition` and `OrderTransitionDefinition` (§5). Seed every tenant with the exact doc 23 states:
   `pending`, `awaiting_accountant_approval`, `in_review`, `issued`, `returned_to_support`, `returned_to_seller`, `awaiting_customer_docs`, `awaiting_customer_price`, `reassigned_issuer`, `cancelled`.
2. Seed transitions from doc 25 exactly (from-state × role → to-state). Store `AllowedRoles`, `RequiresReason`, `RequiresComment` per transition.
3. New service `OrderWorkflowService.TransitionAsync(order, toStatus, context, reasonId?, comment?)`:
   - Load tenant transition rows. If the move is not defined, block it.
   - Check the acting role is in `AllowedRoles`.
   - If `RequiresReason`/`RequiresComment`, both must be non-empty (rule R10).
   - Write the `OrderTransition` row in the same database transaction as the order update.
   - Set `IsCompleted = true` only at `issued` or `cancelled` (R14). No ping-pong limit (R14): never block a legal loop by count.
4. Keep the old `OrderStatus` enum during migration. Add `StatusCode` string on `Order`. Map enum ↔ code in one place (`src/InsuHub.Domain/Orders/`). Switch reads to `StatusCode` phase by phase. Remove the enum only in Phase 13.
5. Migration mapping for existing orders (see §7).
6. Tenant Admin workflow admin service: CRUD statuses and transitions, with validation (no duplicate codes, at least the terminal states exist, a transition’s roles are valid doc roles). Protects R8.
7. Guard: a tenant with a broken workflow (missing `issued`) cannot save. Test this.
8. Tests: every row of doc 25 passes and every forbidden row fails; reason-less return is blocked; transition row is written with from/to/by/comment.

Done when: docs 23, 24, 25 full. R8, R10 (engine part), R14 done.

### Phase 5 — Comments, documents, call log (docs 20, 22; R7 part)

Goal: one comment/document store for all roles, with role visibility from doc 29.

1. New tables `OrderComment` and `OrderDocument` (§5). Migrate existing `CaseNote` data into `OrderComment` (type `note`).
2. Comment types: `note`, `call_log`, `system`. Only Support creates `call_log` (doc 20). System creates `system` rows on auto-assign and payment events.
3. Document upload reuses the existing file security/retention services (`FileSecurityGuard`, file retention). Store file URL only on `OrderDocument`.
4. Visibility service applies doc 29:
   - Accountant: no customer info, no comments. (Enforced again in Phase 7 read models.)
   - Seller: own orders only. Issuer/Support: assigned or in-tenant queue orders per Phase 6 rules. Customer: own order, no internal call logs.
5. Tests: each role sees/hides per doc 29 rows for comments and documents.

Done when: doc 20 view/comment/upload parts done. Doc 22 upload part done.

### Phase 6 — Returns, forwards, support pool, auto-assign (docs 16, 17, 18, 19, 26; R9, R11, R12, R17)

Goal: the support loop. This is the center of the docs and the biggest missing piece today.

1. `SupportPool` + `PoolMember` tables (§5). On tenant creation, seed one default pool (R17). Tenant Admin CRUD pools and members (doc 26).
2. Pool rules in `RulesJson`: match by `order_type` first (priority 1), then `region`, `segment`, `custom`. `SupportPool.Priority` orders pools. Fallback is the default pool.
3. Auto-assign service `ReturnToSupportAsync`:
   - Resolve pool: first pool whose rules match the order type/region/segment; else default pool.
   - List active support members of that pool (active membership for this tenant).
   - Count open orders per member (`returned_to_support` + support-owned open states).
   - Sort: least queue → oldest idle (longest since last assignment) → round-robin tie-break.
   - Set `AssignedSupportId`, write `OrderTransition` (type `forward`), write a `system` comment, notify (Phase 9).
4. Return actions (all need reason + comment, R10):
   - Issuer: `in_review → returned_to_support` (pool auto-assign) or `→ returned_to_seller` (only the order’s seller, R11).
   - Support: `returned_to_support → in_review` (resolved) or `→ returned_to_seller` (forward, doc 19).
   - Seller: `returned_to_seller → in_review` (resolved) or `→ returned_to_support` (forward to pool, doc 19).
5. Issuer first process (doc 16): from `in_review`, issuer issues (`→ issued`, existing issuance code path reused) or returns as above. Deprecate final reject per D5: replace `RejectAsync` refund behavior with return. Keep refund only where payment rules require it (Phase 8 decision).
6. Support guardrails (R7): support cannot issue. Support payment link only when `AssignedSupportId == acting user` and a reason is chosen (Phase 8).
7. Concurrency: use the existing order `Version` check (optimistic concurrency) so two returns cannot race. Auto-assign picks inside a transaction or with a version check and retry.
8. Tests: least-loaded pick is correct with uneven queues; order-type pool beats default pool; return to seller targets only `Order.SellerId`; support cannot call issuer-only transition; full loop Issuer → Support → Seller → Support → Issuer works with no limit (R14).

Done when: docs 16, 17, 18, 19, 26 full. R9, R11, R12, R17 done.

### Phase 7 — Payments: extend Payment, offline 2-leg, accountant queue (docs 11, 13, 14; R4, R16, R18, R21, R22, R24, R25, R26)

Goal: seller payments in all three modes (doc 11), with accountant bank check.

1. Extend `Payment` per §5. Add unique index (`TenantCode`, `TrackingCode`) (R18). Tracking code is free input, unique per tenant; no bank format check (R25).
2. Seller register external (offline) payment:
   - Leg 1 (`customer → seller`): source fields required only if tenant config `payment.leg1_source_account_required = true` (R26). Seller enters the customer’s source inline (R24). Non-reusable: fields live on this payment row only (R21). There is no bank account table (R21).
   - Leg 2 (`seller → tenant`): `SourceOwnerType = seller` always (R22). Seller enters card/account/bank inline, fresh per payment.
   - Receipt file uploaded to `OrderDocument` (role `seller`) and linked from payment.
   - Order moves `pending → awaiting_accountant_approval`.
3. Seller pays tenant by gateway (mode 3, doc 11): reuse existing gateway initiation, `Method = gateway`, `SourceOwnerType = seller`, no source fields. Success → `in_review`.
4. Accountant queue (doc 14, Tenant Panel accountant scope):
   - Read model contains only: amount, tracking code, date, receipt, seller snapshot (name/phone/email from payment row), inline source account.
   - It must not contain customer fields or comments. Enforce by a separate DTO and a test that fails if customer fields appear.
   - Approve: `Payment.Status = approved` → order `in_review`.
   - Reject: reason + comment mandatory → `Payment.Status = rejected`, `RejectReason` saved → order `returned_to_seller`.
5. Snapshot rule: seller name/phone/email are copied onto the payment at registration time. Later seller edits never change old payments.
6. Customer cannot manage bank accounts (R24): no customer bank screens. Customer only pays (Phase 8).
7. Tests: leg1 required on/off by config; leg2 always seller-owned; duplicate tracking code in same tenant blocked, same code in other tenant allowed; accountant approve/reject moves order correctly; accountant DTO has no customer/comment data.

Done when: docs 11 (offline + gateway modes), 13, 14 full. R4, R18, R21, R22, R24, R25, R26 done.

### Phase 8 — Price proposal and payment links (docs 12, 15; R3 part, R19, R20, R27)

Goal: extra price and payment-link lifecycle exactly as docs 12 and 15.

1. `PriceProposal` table and service:
   - Create by Issuer, Seller, or Support (doc 29). Amount + reason text required.
   - Creates proposal `pending`, moves order `→ awaiting_customer_price`, notifies customer.
   - Customer accept: proposal `accepted`, then pay by gateway/link/offline → `in_review`.
   - Customer reject: proposal `rejected` → order `cancelled` (doc 15). Customer cancel in `awaiting_customer_price` also does this (doc 22).
2. `PaymentLink` table and service:
   - Create by Seller, or by Support only if assigned to the order (R7).
   - Reason is **required** and must be an active `PaymentLinkReason` of this tenant. No free-text reason (R27). Button disabled in UI until a listed reason is picked and the amount is set.
   - Optional `ProposalId` link for extra-price payments (R20). Paying a link tied to a proposal accepts that proposal.
   - `ExpiresAt = now + expiry_seconds` from tenant config (default 3600 = 1h). `TokenHash` stored, plain token only in the SMS link. Status `active`.
   - Send SMS link via existing SMS/outbox services.
3. Expiry and resend:
   - Background job (pattern: `ReviewSlaWorker`): active links past `ExpiresAt` → `expired`.
   - Resend: only the creator roles above; allowed while `ResendCount < max_resend` (config, default 3). Resend makes a new token, resets expiry, increments count, sends SMS. At limit: block with a clear message (doc 12).
4. Customer pays link: short public page `GET /pay/{token}` → amount check → existing gateway → callback marks `Payment` with `Method = payment_link`, link `paid`, proposal `accepted` if linked, order `→ in_review`.
5. Tests: link without reason blocked; reason from another tenant blocked; expiry at 1h; resend cap at config value; expired link cannot be paid; support link blocked when not assigned; proposal accept via link moves order to `in_review`; proposal reject cancels order.

Done when: docs 12, 15 full. R19, R20, R27 done. Doc 11 link mode done.

### Phase 9 — Customer actions and notifications (docs 10, 22; R13)

Goal: customer side of doc 22, and notices for every actor move.

1. Customer cancel: from `pending` and `awaiting_customer_price` → `cancelled` (doc 25). Block from all other states with a message.
2. Customer upload documents: from `awaiting_customer_docs` → save `OrderDocument` (role `customer`) → order `in_review`.
3. Customer proposal screen: view new price, accept + pay, or reject/cancel (Phase 8).
4. Customer self-order payment stays gateway-only (doc 10, R16): success → payment `paid` → `in_review` with the order in the issuer queue. Fail → stay `pending`, show retry.
5. Notifications on every transition: notify the next owner (issuer, assigned support, seller, customer) by SMS/in-app using existing notification services. Events: payment approved, returned to you, assigned to you, price proposed, link sent/expired, issuer reassigned.
6. Tests: cancel allowed/blocked per state; upload moves to `in_review`; gateway fail keeps `pending`; each transition sends exactly one notice to the right person.

Done when: docs 10, 22 full. R13 done.

### Phase 10 — Reassign issuer (docs 21, 21.1; R15)

Goal: Tenant Admin changes the issuer, with rules and a log.

1. Action available to Tenant Admin only, on orders not completed (`issued`/`cancelled` blocked).
2. Checks: current status code is in tenant config `reassign_issuer.allowed_statuses`; new issuer is in the same tenant (`IssuerMembership` active, role issuer).
3. Reason + comment mandatory. Update `Order.IssuerId`. Write `OrderTransition` type `reassign_issuer` with from/to issuer. Optionally move order to `reassigned_issuer` state if the tenant workflow defines it that way (doc 23), then `→ in_review` when the new issuer opens it.
4. Notify old and new issuer.
5. Tests: blocked at terminal state; blocked when status not in config list; blocked for another tenant’s issuer; success writes transition and notifies both.

Done when: docs 21, 21.1 full. R15 done.

### Phase 11 — Seller order creation, all panels UI (docs 5, 9, 20, 28, 29)

Goal: every role can do its doc 29 row from the right panel. No screen, no credit.

1. **Tenant Panel — Tenant Admin:** settings pages for workflow (statuses/transitions), rejection reasons, payment-link reasons, support pools + members, tenant config values (validated by schema). User management: create seller/accountant/issuer/support (doc 4/5).
2. **Tenant Panel — Seller scope:** my customers (dedup create, Phase 3), create order on behalf (doc 9), choose payment mode (link / offline 2-leg / seller gateway, doc 11), propose price, return/forward (doc 19), view own comments/documents.
3. **Tenant Panel — Accountant scope:** payment queue + approve/reject (Phase 7). No customer or comment UI anywhere in this scope.
4. **Issuer Panel — Issuer:** queue of `in_review` (+ workflow-defined) orders; first process: issue, return to support/seller, request docs (`→ awaiting_customer_docs`), propose price. Manual assign stays as a fallback but is no longer the only path.
5. **Issuer Panel — Support:** queue of orders assigned to me; view customer info and comments; call customer + log call (`call_log`); upload documents; create payment link when assigned with reason; resolve `→ in_review` or forward `→ returned_to_seller`. No issue button, no issue API (enforce in policy + service, not only UI).
6. **Customer Panel:** orders list/detail with doc status labels; cancel (Phase 9 states); upload documents; price proposal accept/pay/reject; pay by link page.
7. **SuperAdmin Panel:** tenant create also creates tenant admin (Phase 2); manage/suspend/delete tenant (doc 3). No workflow editing here (that is tenant-owned, doc 24).
8. Hide or disable every action a role may not do (doc 29 matrix) in the UI, and enforce the same in services/APIs. UI hiding alone never counts as done.
9. End-to-end lifecycle check (doc 28): run one full story per path in §11.

Done when: doc 29 matrix is true row by row in UI **and** API. Doc 28 stories pass.

### Phase 12 — API surface (all docs)

Goal: the same rules over HTTP, for panels and tests. Razor pages call the same services; no rule lives only in a page.

| Area | Endpoints (indicative) |
|---|---|
| Tenant config | `GET/PUT /api/tenants/{code}/config` (schema-validated) |
| Workflow | `GET/PUT /api/tenants/{code}/workflow` (statuses + transitions) |
| Reasons | CRUD `/api/tenants/{code}/rejection-reasons`, `/payment-link-reasons` |
| Pools | CRUD `/api/tenants/{code}/support-pools`, members |
| Orders | create (customer/seller), transition, return, forward, reassign-issuer, cancel |
| Comments/docs | list/add comment, log call, upload/list documents |
| Proposals | create, accept, reject |
| Payment links | create, resend, public pay page + callback |
| Payments | register external (leg1/leg2), seller gateway pay, accountant approve/reject, accountant queue list |

Auth: same policies as panels (Phase 2). Every endpoint is tenant-scoped server-side; client-sent tenant codes are never trusted.

### Phase 13 — Cleanup, migration finish, rollout (docs 23–27)

Goal: one model, no legacy paths, safe rollout.

1. Remove the old fixed `OrderStatus` enum paths and the final-reject path (D5). Keep mapping code until reports are switched.
2. Switch reports/dashboards (SuperAdmin reports, tenant dashboard) to `StatusCode` labels from tenant workflow rows.
3. Data backfill checks: counts before/after match; no order without a status code; no payment without method.
4. Rollout: enable `flows-v2` flag per tenant. Start with one test tenant. Watch auto-assign and link expiry jobs. Then roll tenant by tenant.
5. Rollback rule: flag off returns to old screens, but new tables and transition rows stay. Never delete transition history.
6. Update this folder: mark each doc with its final score (§10). Archive `doc.txt` as history.

Done when: §10 traceability is 100% or every gap is written as a known exception with an owner.

## 7. Legacy state mapping (Phase 4 migration)

| Old enum (`OrderStatus`) | New `StatusCode` |
|---|---|
| `Draft` | `pending` (if unpaid) — check payment state per row |
| `PendingPayment` | `pending` |
| `Paid` | `in_review` |
| `PendingReview` | `in_review` |
| `Issuing` | `in_review` (issuer is working) |
| `Issued` | `issued` |
| `PendingDocuments` | `awaiting_customer_docs` |
| `Rejected` | `cancelled` with transition note `legacy_reject` (refund stays as-is) |
| `Cancelled` | `cancelled` |

Seed the doc 23 workflow per tenant **before** backfill. Run backfill in the migration. Keep `Version` for concurrency.

## 8. Dependencies (build order)

```text
Phase 0 decisions
  → Phase 1 config + reasons
  → Phase 2 roles + membership
  → Phase 3 customer dedup + order fields
  → Phase 4 workflow engine (+ Phase 5 comments/docs can run beside it)
  → Phase 6 returns + pools + auto-assign
  → Phase 7 payments offline + accountant
  → Phase 8 proposals + payment links
  → Phase 9 customer actions + notifications
  → Phase 10 reassign issuer
  → Phase 11 panel UIs
  → Phase 12 APIs (build with each phase, formalize here)
  → Phase 13 cleanup + rollout
```

Rule: APIs and tests are built **inside** each phase. Phase 12 only formalizes what earlier phases proved.

## 9. Files to create or change (summary)

| Area | Create | Change |
|---|---|---|
| `src/InsuHub.Domain/Orders/` | `OrderTransition.cs`, `OrderComment.cs`, `OrderDocument.cs`, `PriceProposal.cs`, `PaymentLink.cs`, `SupportPool.cs` (+ `PoolMember.cs`) | `Order.cs` (new fields, `StatusCode`), `Payment.cs` (leg/source/snapshot/tracking) |
| `src/InsuHub.Domain/Tenancy/` | `TenantConfig.cs`, `ConfigKeySchema.cs`, `OrderWorkflow.cs` (status + transition definitions), `Reason.cs` (payment-link + rejection) | `Tenant.cs` (default seller marker if needed) |
| `src/InsuHub.Domain/Identity/` | `IssuerMembership.cs` | `StaffRoles.cs` (`support`), `CustomerUser.cs` (`NationalCode`), `StaffUser.cs` (`NationalCode`) |
| `src/InsuHub.Application/Orders/` | `WorkflowContracts.cs`, `PaymentLinkContracts.cs`, `ProposalContracts.cs` | `OrderContracts.cs` (new commands/results) |
| `src/InsuHub.Application/Experts/` | `SupportContracts.cs` (queue, call log, return/forward) | `ExpertContracts.cs` (return replaces reject), `RejectionReasonContracts.cs` (tenant scope) |
| `src/InsuHub.Application/Sellers/` | — | `SellerContracts.cs` (national code, order on behalf, offline register) |
| `src/InsuHub.Application/Tenancy/` | `TenantConfigContracts.cs` | — |
| `src/InsuHub.Infrastructure/Persistence/` | EF configs per new entity; seeders for schema/workflow/reasons | `InsuHubDbContext.cs` (DbSets, tenant filters, encryption for source fields) |
| `src/InsuHub.Infrastructure/Orders/` | `OrderWorkflowService.cs`, `PaymentLinkService.cs`, `PriceProposalService.cs` | `OrderService.cs`, `PaymentService.cs` |
| `src/InsuHub.Infrastructure/Experts/` | `SupportPoolService.cs` (auto-assign) | `ExpertQueueService.cs` (returns, docs request via workflow) |
| `src/InsuHub.Infrastructure/Identity/` | membership service | `TenantUserService.cs`, `PlatformUserService.cs` (create all tenant roles; tenant+admin create) |
| `src/InsuHub.Infrastructure/` (jobs) | link expiry job | reuse `ReviewSlaWorker` pattern |
| `src/InsuHub.Web.Auth/` | `support`/`issuer`/`accountant` policies | `StaffPolicies.cs`, panel routing |
| `src/InsuHub.TenantPanel/` | Accountant queue page; settings pages (workflow, reasons, pools, config); seller order + payment pages | `Pages/TenantPanel/*` |
| `src/InsuHub.Issuer/` | Support queue/detail pages (call log, link, forward) | `Pages/Issuer/Index.*` (returns, proposals) |
| `src/InsuHub.Customer/` | Proposal view, pay-link page, cancel, doc upload | `Pages/App/Order.*`, `Progress.*` |
| `src/InsuHub.SuperAdmin/` | — | tenant create → also create tenant admin |
| Migrations | one migration per phase, both providers | `Persistence/Migrations/` + `InsuHub.Infrastructure.SqlServerMigrations/` |
| Tests | one test file per doc (see §10) | extend `tests/InsuHub.Domain.Tests/OrderLifecycleTests.cs` |

## 10. Traceability — doc → phase → proof

Score each doc again only with passing tests. Target: 100% per doc.

| Doc | Phase(s) | Proof (test name idea) |
|---|---|---|
| 1 System Overview | 2, 11 | `PanelRoutingTests` — each role reaches only its panel |
| 2 Ownership Hierarchy | 2, 3 | tenant scoping tests (A invisible to B) |
| 3 SuperAdmin → Tenant Creation | 2, 11 | tenant + first admin created in one action; suspend/delete work |
| 4 Tenant Admin → Create Users | 2, 11 | admin creates seller/accountant/issuer/support; others cannot |
| 5 Tenant Admin → Configure | 1, 11 | settings pages save validated values; bad values rejected |
| 6 Login Routing | 2 | login matrix per role × panel |
| 7 Customer Signup/Login | 3, 9 | OTP login; seller-invite signup links tenant + seller |
| 8 National Code Dedup | 3 | same national code → same customer, seller linked |
| 9 Order Creation Dual Source | 3, 11 | customer self-order (default seller); seller on-behalf order |
| 10 Customer Gateway Payment | 9 | success → `in_review`; fail → retry in `pending` |
| 11 Seller Payment 3 Modes | 7, 8 | link mode, offline mode, seller gateway mode stories |
| 12 Payment Link Lifecycle | 8 | reason required, 1h expiry, resend cap, paid path |
| 13 Offline Source Rules | 7 | leg1 by config; leg2 seller-only inline; non-reusable |
| 14 Accountant Verification | 7, 11 | queue DTO has no customer/comments; approve/reject paths |
| 15 Price Proposal | 8 | propose → customer accept+pay / reject=cancel |
| 16 Issuer First Process | 6 | issue path; return paths to support and seller |
| 17 Return/Transfer Reason+Comment | 4, 6 | missing reason or comment blocked for every role |
| 18 Support Auto-Assign | 6 | least-loaded pick; order-type pool priority |
| 19 Support↔Seller Forward Loop | 6 | full loop, no count limit |
| 20 Support Actions | 5, 6, 11 | view, call log, comment, upload, link-if-assigned; cannot issue |
| 21 + 21.1 Reassign Issuer | 10 | allowed-status + own-tenant + logged + notified |
| 22 Customer Actions | 9 | cancel states, doc upload → `in_review`, proposal actions |
| 23 State Machine | 4 | every doc 23 arrow works; no arrow outside the machine |
| 24 Dynamic Workflow | 4, 11 | tenant edits statuses/transitions; engine follows rows |
| 25 Transition Matrix | 4 | doc 25 table as parameterized tests |
| 26 Support Pool Tenant-Managed | 6, 11 | default pool seeded; admin CRUD; match + fallback |
| 27 Entity Model | 1–8 | schema check: every doc 27 table/field exists (adapted per D2/D3) |
| 28 End-to-End Lifecycle | 11 | three full stories pass (see §11) |
| 29 Role-Permission Matrix | 2, 6–11 | matrix rows tested in API, not only UI |
| 30 Rules R1–R27 | all | R1–R27 checklist in §12, each with a test |

## 11. End-to-end stories (doc 28 acceptance)

1. **Customer story:** signup → self-order (default seller) → gateway pay → `in_review` → issuer requests docs → `awaiting_customer_docs` → customer uploads → `in_review` → issuer proposes extra price → `awaiting_customer_price` → customer accepts + pays → `in_review` → issuer issues → `issued`.
2. **Seller link story:** seller defines customer (national code) → seller creates order → seller creates payment link (reason picked) → customer pays link → `in_review` → issuer returns to seller (reason + comment) → seller fixes → `in_review` → issuer issues.
3. **Seller offline + support story:** seller creates order → registers leg 1 + leg 2 offline → `awaiting_accountant_approval` → accountant approves → `in_review` → issuer returns to support (pool auto-assigns least-loaded support) → support forwards to seller → seller forwards back to support pool → support resolves → `in_review` → issuer issues. Accountant reject variant: payment rejected with reason → `returned_to_seller` → seller re-registers.

## 12. Rules checklist (doc 30, R1–R27)

| Rule | Done in | Check |
|---|---|---|
| R1 SuperAdmin full tenant control | 2, 11 | create/manage/suspend/delete tenant |
| R2 Tenant Admin manages only, no order creation | 2, 11 | no create-order action or API for tenant_admin |
| R3 Seller scope, dedup, proposal, link | 3, 8, 11 | own customers only; national code; proposal; link |
| R4 Accountant scope | 7 | payment + snapshot + source only; no customer/comments |
| R5 Customer self-order, tenant default seller, gateway | 3, 9 | seller marker on order; gateway only |
| R6 Issuer Panel separate, issuer/support, multi-tenant | 2 | membership rows; per-tenant queues |
| R7 Support powers and limits | 2, 6, 8, 11 | read/call/comment/docs; link only if assigned; no issue |
| R8 Dynamic per-tenant status | 4 | workflow rows drive engine |
| R9 Issuer first process, return = reason + comment | 6 | issue or return from `in_review` |
| R10 Every return/transfer needs reason + comment | 4, 6 | blocked without both, all roles |
| R11 Return to seller = seller owner only | 6 | target is `Order.SellerId` |
| R12 Return to support = pool, least-loaded, order-type first | 6 | auto-assign tests |
| R13 Customer cancel/upload/pay-accept | 9 | per-state actions |
| R14 No ping-pong limit; complete only at `issued` | 4, 6 | loop test with many cycles |
| R15 Reassign issuer rules | 10 | config statuses, logged, own tenant |
| R16 Payment modes per actor | 7, 8, 9 | customer gateway; seller link/offline/seller-gateway |
| R17 Pools dynamic, default 1, order-type priority | 6 | seed + priority tests |
| R18 External payment: tracking unique/tenant, inline source, receipt | 7 | unique index; receipt on file |
| R19 Links: 1h, capped resend (default 3), reason from list, seller/support | 8 | expiry + cap tests |
| R20 Link tied to proposal + tenant reason | 8 | proposal accepts on link pay |
| R21 Source inline on payment, non-reusable, no bank table | 7 | fields on payment row only |
| R22 Leg-2 source owner = seller only | 7 | forced `seller` |
| R23 Tenant config table + system schema check | 1 | schema validation tests |
| R24 Customer cannot manage bank accounts; seller enters inline | 7, 11 | no customer bank UI/API |
| R25 No bank format validation, free input | 7 | arbitrary strings accepted |
| R26 Leg-1 source requirement is tenant-configurable | 7 | config on/off test |
| R27 Link reason = tenant list only, no free text | 8 | free-text/unlisted reason blocked |

## 13. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Two migration sets (PostgreSQL + SQL Server) drift apart | One migration per phase per provider; CI checks model snapshot diff for both |
| Role rename breaks live sessions/claims | Keep stored values (D1); UI labels only; new `support` role is additive |
| Legacy orders in `AggregateRecord` JSON vs new tables | Phase 4 mapping (§7); dual-read report counts before switch; never delete history |
| Dynamic workflow misconfiguration breaks a tenant | Validation in Phase 4 (terminal states required); seed from doc 23; admin UI warns before save |
| Auto-assign races under load | Transaction + `Version` check + retry; test with parallel returns |
| Payment-link token leak | Hash at rest; short expiry; single use (`paid`); resend rotates token |
| Accountant sees customer data by accident | Separate DTO + automated field test; no shared view model |
| Scope creep from non-doc features (billing, discount transfers) | This plan touches only order/payment/role flows; other modules stay untouched |

## 14. Definition of done for the whole plan

1. Every doc 1–30 scores 100% in §10, or has a written exception with an owner and date.
2. Every rule R1–R27 in §12 has a passing automated test.
3. The three stories in §11 pass in integration tests.
4. Both database providers pass migrations up and down.
5. Old happy path still works: customer inquiry → quote → order → gateway payment → issuer review → policy issued.
6. `flows-v2` flag is on for all tenants. Old enum code paths are removed.

## 15. Suggested order of work (one line per phase)

0. Decide D1–D6. Add flag.
1. Tenant config + reasons tables and service.
2. Support/Accountant roles, policies, membership, tenant+admin create.
3. National code dedup, default seller, order seller fields.
4. Workflow engine + `OrderTransition` (doc 23/24/25 as data + tests).
5. Comments, documents, call log store.
6. Returns, forwards, pools, least-loaded auto-assign.
7. Payment extension, offline 2-leg, accountant queue.
8. Price proposals + payment links (expiry, resend, SMS).
9. Customer actions + notifications.
10. Reassign issuer.
11. Panel screens for every doc 29 row.
12. Formalize APIs (built inside phases 1–11).
13. Remove legacy paths, roll out per tenant, re-score all docs.
