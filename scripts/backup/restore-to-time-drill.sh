#!/usr/bin/env bash
# Proves that the database can go back to any minute: starts PostgreSQL, an S3 server, and the service "backup" as a
# project of their own, makes changes before and after a time, and restores that time. Takes about a minute and deletes
# everything again. The running project is not touched.
set -euo pipefail
cd "$(dirname "$0")/../.."
export MSYS_NO_PATHCONV=1

folder="$(mktemp -d)"
# Docker on Windows needs a path of Windows
if command -v cygpath > /dev/null; then
  folder="$(cygpath -m "$folder")"
  export COMPOSE_PATH_SEPARATOR=";"
fi
project="leave-drill-$$"
volume="$project-restored"
compose() { docker compose -p "$project" --env-file "$folder/env" "$@"; }
cleanup() {
  compose --profile backup --profile s3 down -v --rmi local > /dev/null 2>&1 || true
  docker volume rm "$volume" > /dev/null 2>&1 || true
  rm -rf "$folder"
}
trap cleanup EXIT

# Other names than the running project, and no ports on this computer
cat > "$folder/env" <<'ENV'
POSTGRES_DB=drill
POSTGRES_USER=drill
POSTGRES_PASSWORD=drill-only
POSTGRES_PORT=0
FRONTEND_PORT=0
ATTACHMENTS_S3_ACCESS_KEY=drill
ATTACHMENTS_S3_SECRET_KEY=drill-only-secret
BACKUP_S3_BUCKET=drill-backups
BACKUP_S3_ENDPOINT=http://s3:7070
BACKUP_S3_ACCESS_KEY=drill
BACKUP_S3_SECRET_KEY=drill-only-secret
ENV
cat > "$folder/names.yml" <<YML
services:
  postgres:
    container_name: $project-postgres
    ports: !reset []
  s3:
    container_name: $project-s3
    environment:
      BUCKET: drill-backups
  backup:
    container_name: $project-backup
    environment:
      # The attachments come from the volume
      ATTACHMENTS_S3_BUCKET: ""
      BACKUP_INTERVAL_SECONDS: 2
YML
export COMPOSE_FILE="docker-compose.yml${COMPOSE_PATH_SEPARATOR:-:}$folder/names.yml"
export COMPOSE_PROJECT_NAME="$project" COMPOSE_ENV_FILES="$folder/env"

compose --profile backup build -q backup
# A new key for every drill. Nobody keeps it
docker run --rm --entrypoint age-keygen "$project-backup" > "$folder/key" 2> /dev/null
echo "BACKUP_AGE_RECIPIENT=$(grep -o 'age1.*' "$folder/key")" >> "$folder/env"
compose up -d --wait postgres > /dev/null 2>&1
sql() { compose exec -T -u postgres postgres psql -qAtX -v ON_ERROR_STOP=1 -U drill -d drill -c "$1" | tr -d '\r'; }
sql 'CREATE SCHEMA identity; CREATE SCHEMA leave;
     CREATE TABLE identity."Users" ("Name" text); CREATE TABLE leave."LeaveRequests" ("Id" int);'
compose --profile backup --profile s3 up -d --wait s3 backup > /dev/null 2>&1

echo "Waiting for the daily backup..."
for _ in $(seq 1 60); do
  [[ "$(compose logs backup 2> /dev/null)" == *"is complete"* ]] && break
  sleep 1
done
compose logs backup | grep "is complete"

sql "INSERT INTO identity.\"Users\" VALUES ('before')"
sleep 2
wanted="$(sql 'SELECT now()')"
sleep 2
# The mistake that nobody wanted
sql "DELETE FROM identity.\"Users\"; INSERT INTO leave.\"LeaveRequests\" VALUES (1)"
saved="$(date +%s)"
for _ in $(seq 1 30); do
  [ "$(compose exec -T backup cat /backups/changes_saved_timestamp_seconds.metric | tr -d '\r')" -gt "$saved" ] && break
  sleep 1
done

# Nobody can read the backups without the key
start="$(compose exec -T s3 sh -c 'f=$(find /data/drill-backups -name database.dump.age) && head -c 21 "$f"')"
[ "$start" = "age-encryption.org/v1" ] || { echo "ERROR: The backup is not encrypted" >&2; exit 1; }

result="$(bash scripts/backup/restore-to-time.sh "$folder/key" "$wanted" "$volume" | tee /dev/stderr)"
grep -q "^1 users, 0 leave requests" <<< "$result" || { echo "ERROR: This is not the database of $wanted" >&2; exit 1; }
docker volume rm "$volume" > /dev/null
result="$(bash scripts/backup/restore-to-time.sh "$folder/key" latest "$volume" | tee /dev/stderr)"
grep -q "^0 users, 1 leave requests" <<< "$result" || { echo "ERROR: The last change is missing" >&2; exit 1; }
echo "Restore drill to a point in time PASSED."
