#!/usr/bin/env bash
set -euo pipefail

# Verifies a backup dump by restoring it into an isolated throwaway PostgreSQL 16 container
# and checking all four module schemas plus core tables. With the archive of the attachments, it also checks that no
# file of the database is missing there.
DUMP_FILE="${1:?Usage: ./restore-drill.sh <path-to-dump-file> [path-to-attachments-archive]}"
ATTACHMENTS_FILE="${2:-}"
for file in "$DUMP_FILE" ${ATTACHMENTS_FILE:+"$ATTACHMENTS_FILE"}; do
  if [ ! -f "$file" ]; then
    echo "ERROR: File not found: $file" >&2
    exit 1
  fi
done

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

# Over TCP, because the server that only prepares the database does not listen there, and restarts afterwards
for _ in $(seq 1 30); do
  if docker exec "$DRILL_CONTAINER" pg_isready -h 127.0.0.1 -U postgres -d drill >/dev/null 2>&1; then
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
query() {
  docker exec "$DRILL_CONTAINER" psql -U postgres -d drill -Atc "$1" | tr -d '\r'
}

# The migrations create the first HR admin, so a database without users is not ours
if [ "$(query 'SELECT count(*) FROM identity."Users"')" -eq 0 ]; then
  echo "ERROR: The restored database has no users." >&2
  exit 1
fi

if [ -n "$ATTACHMENTS_FILE" ]; then
  MISSING="$(comm -23 \
    <(query 'SELECT "StorageKey" FROM leave."LeaveAttachments"' | sort) \
    <(tar -tzf - < "$ATTACHMENTS_FILE" | sed 's|^\./||' | sort))"
  if [ -n "$MISSING" ]; then
    echo "ERROR: These attachments are not in the archive:" >&2
    echo "$MISSING" >&2
    exit 1
  fi
  echo "All $(query 'SELECT count(*) FROM leave."LeaveAttachments"') attachments are in the archive."
fi
echo "Restore verification drill PASSED."
