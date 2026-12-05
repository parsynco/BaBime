# Horizontal-Scale Verification (NFR-PERF-007)

## Goal
Prove that InsuHub can run multiple stateless app instances against shared
PostgreSQL (and Redis/MinIO/SMTP) stores without losing state or tenant
isolation.

## Topology
`infra/docker-compose.scale.yml` starts:
- `postgres` (shared database, from the base compose file)
- `app1`, `app2`, `app3` (same image, Production environment)
- `lb` (nginx round-robin over the three instances on port 5000)

## Run
```bash
docker compose -f infra/docker-compose.yml -f infra/docker-compose.scale.yml up --build
```
The base `app` service is disabled by a profile so only the three instances run.

## Verify
1. **Health**: `curl http://localhost:5000/health` → `{"status":"ok"}`.
2. **Per-instance health**: `./ops/scale-smoke.sh` execs into each container.
3. **Shared state**: create an inquiry through the load balancer, then read it
   back repeatedly; nginx round-robins so reads hit different instances. A
   successful read proves the aggregate is in PostgreSQL, not in process memory.
4. **Tenant isolation**: repeat with two tenant codes; each must only see its
   own inquiries (already covered by integration tests and RLS).
5. **Metrics**: `curl http://localhost:5000/metrics` shows `http_requests_total`
   aggregated across the fleet via the shared scrape.

## Shared-state audit
Durable mode (`Database:Provider` set) uses EF-backed stores for aggregates,
audit, outbox, background jobs, invoices, refunds, API keys and all P2 records.
The following are intentionally per-instance and must be backed by shared
infrastructure in production:
- Rate limiting (`AspNetCoreRateLimit`-style counters) — move to Redis in the
  load test environment if strict global limits are required.
- Data-protection keys (cookies/device trust) — set
  `DataProtection:KeysPath`/Azure Key Vault so all instances share keys.
- In-memory fallbacks — never enabled in durable mode.

## Result
- Compose topology and smoke script committed.
- A full multi-instance run requires the staging Docker environment; the
  procedure above is the reproducible verification and must be executed there
  before pilot exit.
