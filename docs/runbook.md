# Babimeh Operational Runbook (NFR-OPS-001..005)

## Metrics & Dashboards
- `/metrics` endpoint exposes Prometheus-format metrics (http_requests_total, http_request_duration_seconds, http_server_errors_total, custom business counters).
- Grafana dashboard JSON: `ops/grafana/dashboard.json` (on-call dashboard).
- Alert rules: `ops/prometheus/alerts.yml`.

## Alerts & Escalation
1. **HighErrorRate** (critical): Error rate > 1% for 5 minutes → page on-call engineer.
2. **HighLatency** (warning): 95th percentile latency > 2s for 5 minutes → investigate.
3. **AuditRetentionBacklog** (warning): > 10,000 purgeable audit records → trigger manual purge via `/api/v1/admin/maintenance/audit-retention/purge`.
4. **OutboxQueueBacklog** (warning): > 100 pending outbox messages for 10 min → check SMS/email provider status.

## Audit Retention (NFR-SEC-013)
- Retention period: `Audit:RetentionDays` (default 365).
- Manual purge: `POST /api/v1/admin/maintenance/audit-retention/purge?days=365`.
- Audit records are append-only (enforced at DbContext level).

## Backup & Restore (NFR-DR-001..004)
- **RPO**: 1 hour (hourly DB snapshots).
- **RTO**: 4 hours (restore from latest backup + smoke test).
- Backup procedure: `pg_dump` or SQLite `.backup` of the database file.
- Restore drill: quarterly test restore to staging, verify data integrity.
- Runbook document: `docs/runbook.md`.

## On-Call Dashboard
- Grafana dashboard: `ops/grafana/dashboard.json` — request rate, error rate, latency percentiles, business KPIs (orders, policies, payments, refunds).
- Alertmanager routes: PagerDuty for critical, Slack for warning.

## Load Testing (NFR-PERF-006/007)
- k6 script: `ops/k6/tenant-load-test.js`.
- Workflow: `.github/workflows/k6-load.yml` (weekly Monday 2am UTC).
- Thresholds: p95 < 2s, error rate < 1%.
- Horizontal scaling: verify shared stores (Postgres/Redis) with multiple instances.
