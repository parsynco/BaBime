# Migration safety rules (Phase 0)

Every schema migration must follow these rules.

1. **Backup first.** Take a database backup before running any migration in a shared environment.
2. **Down migration required.** Every migration must have a working `Down` method.
3. **Data check query.** Every migration ships with a data check query. Run it before and after the migration. The counts must match or the change must explain the difference.
4. **Test up and down.** Run the migration up, then down, then up again on a test database.
5. **SQL Server only in this repo.** The PostgreSQL migration set does not exist here. Add it only when a PostgreSQL provider is added.

## Light data check queries

```sql
-- No order without a status code
SELECT COUNT(*) FROM orders WHERE status_code IS NULL OR status_code = '';

-- No payment without a method
SELECT COUNT(*) FROM payments WHERE method IS NULL OR method = '';

-- Tracking code unique per tenant (must return zero rows)
SELECT tenant_code, tracking_code, COUNT(*) AS c
FROM payments
WHERE tracking_code IS NOT NULL AND tracking_code <> ''
GROUP BY tenant_code, tracking_code
HAVING COUNT(*) > 1;

-- Every tenant has a workflow seed (must return zero rows)
SELECT t.code
FROM tenants t
WHERE NOT EXISTS (
    SELECT 1 FROM order_status_definitions s WHERE s.tenant_code = t.code
);
```

## Checks for the new migrations

- `PhaseDefaultSellerId`: `default_seller_id` row exists in `config_key_schemas`; `source_accounts` table is gone.
- `Phase7SourceAccounts`: source fields exist on `payments`; `source_accounts` drop is covered by `PhaseDefaultSellerId`.

## Known exceptions

- PostgreSQL migration set is absent. Owner: platform team. Add when PostgreSQL support is required.
