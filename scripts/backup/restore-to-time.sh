#!/usr/bin/env bash
# Brings the database of any minute back from the backups of the service "backup", into a new volume of Docker. The
# running database stays as it is. README.md says how to use the result.
#   bash scripts/backup/restore-to-time.sh ~/leave-backup-key.txt "2027-01-02 10:30:00+00" [name of the new volume]
#   bash scripts/backup/restore-to-time.sh ~/leave-backup-key.txt latest
# When the bucket has the backups of several databases, set BACKUP_DATABASE_ID to the folder of the wanted one.
# Set COMPOSE_FILE for the production files: export COMPOSE_FILE=docker-compose.yml:docker-compose.prod.yml
set -euo pipefail

KEY="${1:?Usage: restore-to-time.sh <file with the private key> <time> | latest [volume]}"
WANTED="${2:?Usage: restore-to-time.sh <file with the private key> <time> | latest [volume]}"
VOLUME="${3:-leave-restored}"
CONTAINER="leave-restore-$$"
cd "$(dirname "$0")/../.."
# Git Bash on Windows would change the paths inside of the containers
export MSYS_NO_PATHCONV=1

[ -f "$KEY" ] || { echo "ERROR: File not found: $KEY" >&2; exit 1; }
if docker volume inspect "$VOLUME" > /dev/null 2>&1; then
  echo "ERROR: The volume $VOLUME exists already. Delete it, or give another name." >&2
  exit 1
fi

good=""
cleanup() {
  docker rm -f "$CONTAINER" > /dev/null 2>&1 || true
  [ -n "$good" ] || docker volume rm "$VOLUME" > /dev/null 2>&1 || true
}
trap cleanup EXIT

docker volume create "$VOLUME" > /dev/null
docker run --rm -v "$VOLUME:/restore" postgres:16-alpine chown 70:70 /restore
docker compose --profile backup run --rm --no-deps -T -e "BACKUP_DATABASE_ID=${BACKUP_DATABASE_ID:-}" -v "$VOLUME:/restore" --entrypoint restore.sh backup "$WANTED" < "$KEY"

echo "PostgreSQL repeats the changes..."
# Without a network, so nothing can use it by mistake
docker run -d --name "$CONTAINER" --network none -v "$VOLUME:/restore" -e PGDATA=/restore/data postgres:16-alpine > /dev/null
query() {
  docker exec -u postgres "$CONTAINER" \
    sh -c 'psql -qAtX -U "$(cat /restore/user)" -d "$(cat /restore/database)" -c "$1"' sh "$1" | tr -d '\r'
}
ready=""
for _ in $(seq 1 "${RESTORE_TIMEOUT_SECONDS:-3600}"); do
  if [ "$(query 'SELECT pg_is_in_recovery()' 2>/dev/null)" = f ]; then
    ready=1
    break
  fi
  if [ "$(docker inspect -f '{{.State.Running}}' "$CONTAINER")" != true ]; then
    break
  fi
  sleep 1
done
if [ -z "$ready" ]; then
  docker logs --tail 20 "$CONTAINER" >&2
  echo "ERROR: The database did not get to $WANTED. When the log says \"before configured recovery target was reached\", there is no change as late as that: use latest." >&2
  exit 1
fi

# Only for this recovery
for setting in restore_command recovery_target_action recovery_target_time; do
  query "ALTER SYSTEM RESET $setting"
done
query 'SELECT (SELECT count(*) FROM identity."Users") || $$ users, $$ || (SELECT count(*) FROM leave."LeaveRequests") || $$ leave requests$$'
docker stop -t 60 "$CONTAINER" > /dev/null
good=1
echo "The database is in the volume $VOLUME, in the folder data. The attachments of the last daily backup before are in attachments.tar.gz next to it."
