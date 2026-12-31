#!/usr/bin/env bash
set -euo pipefail

# Verifies a backup dump by restoring it into an isolated throwaway PostgreSQL 16 container
# and checking all four module schemas plus core tables.
DUMP_FILE="${1:?Usage: ./restore-drill.sh <path-to-dump-file>}"
if [ ! -f "$DUMP_FILE" ]; then
  echo "ERROR: Dump file not found: $DUMP_FILE" >&2
  exit 1
fi

DRILL_CONTAINER="leave-restore-drill-$$"
cleanup() {
  docker rm -f "$DRILL_CONTAINER" >/dev/null 2>&1 || true
}
trap cleanup EXIT

echo "Starting throwaway PostgreSQL 16 container (${DRILL_CONTAINER})..."
docker run -d --rm --name "$DRILL_CONTAINER" \
  -e POSTGRES_USER=postgres \
  -e POSTGRES_PASSWORD=drill \
  -e POSTGRES_DB=drill \
  postgres:16-alpine >/dev/null

for _ in $(seq 1 30); do
  if docker exec "$DRILL_CONTAINER" pg_isready -U postgres -d drill >/dev/null 2>&1; then
    break
  fi
  sleep 1
done

echo "Restoring ${DUMP_FILE}..."
docker exec -i "$DRILL_CONTAINER" pg_restore -U postgres -d drill --no-owner --role=postgres < "$DUMP_FILE"

echo "Verifying schemas and row counts..."
docker exec "$DRILL_CONTAINER" psql -U postgres -d drill -c '
  SELECT
    (SELECT count(*) FROM identity."Users") AS users,
    (SELECT count(*) FROM leave."LeaveRequests") AS leave_requests,
    (SELECT count(*) FROM notifications."Notifications") AS notifications,
    (SELECT count(*) FROM messaging."OutboxEvents") AS outbox_events;
'
echo "Restore verification drill PASSED."
