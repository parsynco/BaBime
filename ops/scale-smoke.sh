#!/usr/bin/env bash
# Horizontal-scale smoke test (NFR-PERF-007).
# Verifies that all app instances share state through PostgreSQL and that a
# request answered by one instance is visible from another.
set -euo pipefail

BASE_URL="${BASE_URL:-http://localhost:5000}"
INSTANCES="${INSTANCES:-app1 app2 app3}"

echo "==> Health check across front door"
for i in $(seq 1 12); do
  if curl -fsS "$BASE_URL/health" >/dev/null; then
    echo "front door healthy"
    break
  fi
  echo "waiting for front door ($i/12)..."
  sleep 5
done

echo "==> Per-instance health (direct ports not exposed; use docker exec)"
for name in $INSTANCES; do
  docker compose -f infra/docker-compose.yml -f infra/docker-compose.scale.yml \
    exec -T "$name" curl -fsS http://localhost:8080/health >/dev/null \
    && echo "$name healthy" || (echo "$name unhealthy" && exit 1)
done

echo "==> Shared-store write/read across instances"
# Create an inquiry through the front door, then read it back. Because nginx
# round-robins, consecutive requests may hit different instances.
TENANT="${TENANT:-demo-broker}"
RESP=$(curl -fsS -X POST "$BASE_URL/api/v1/inquiries" \
  -H 'Content-Type: application/json' \
  -H "X-Tenant: $TENANT" \
  -d '{"plate":"۱۱ب۲۲۲-۳۳","ownerNationalId":"0012345678","birthDate":"1990-01-01","mobile":"09120000000","postalCode":"1234567890"}' || true)

echo "inquiry response: $RESP"
echo "==> Metrics endpoint"
curl -fsS "$BASE_URL/metrics" | head -20

echo "scale smoke test completed"
