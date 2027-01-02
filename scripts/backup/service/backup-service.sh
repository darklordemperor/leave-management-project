#!/usr/bin/env bash
# Runs in the service "backup" of docker-compose.yml. Encrypts everything on this computer, and then copies it to S3:
#   <id of the database>/changes/   every change of PostgreSQL (WAL), within about a minute
#   <id of the database>/daily/     once a day a copy of the database, a dump, and the attachments
# How to get it back: scripts/backup/README.md
set -euo pipefail
source remotes.sh

SLOT=leave_backup
WAL=/backups/wal
RETENTION="${BACKUP_RETENTION_DAYS:-14}"

log() { echo "$(date -u +%FT%TZ) $*"; }
sql() { psql -qAtX -v ON_ERROR_STOP=1 -c "$1"; }
encrypt() { age -r "$BACKUP_AGE_RECIPIENT"; }
place() { echo "backup:${BACKUP_S3_BUCKET}/$(sql 'SELECT system_identifier FROM pg_control_system()')"; }

metric() {
  echo "$2" > "/backups/$1.metric"
  # Replaced at once, so nobody reads half a file
  for name in last_success_timestamp_seconds changes_saved_timestamp_seconds last_size_bytes; do
    echo "# TYPE leave_backup_$name gauge"
    # 0 says that there was never one
    echo "leave_backup_$name $(cat "/backups/$name.metric" 2>/dev/null || echo 0)"
  done > /metrics/leave_backup.prom.new
  mv /metrics/leave_backup.prom.new /metrics/leave_backup.prom
}

check_settings() {
  [ -n "${BACKUP_S3_BUCKET:-}" ] || { echo "Set BACKUP_S3_BUCKET in .env" >&2; exit 1; }
  echo test | encrypt > /dev/null || { echo "Set BACKUP_AGE_RECIPIENT in .env to the public key (age1...)" >&2; exit 1; }
  [[ "$RETENTION" =~ ^[1-9][0-9]*$ ]] || { echo "BACKUP_RETENTION_DAYS has to be 1 or more" >&2; exit 1; }
}

# PostgreSQL keeps the changes for this slot until they are here. When it had to give up, or when this is a new database,
# there is a gap, and only a new daily backup makes the next changes useful
prepare_slot() {
  local status
  status="$(sql "SELECT wal_status FROM pg_replication_slots WHERE slot_name = '$SLOT'")"
  if [ "$status" = lost ]; then
    log "Changes are missing, because this service was away for too long. Starting again with a new backup."
    sql "SELECT pg_drop_replication_slot('$SLOT')" > /dev/null
    status=""
  fi

  if [ -z "$status" ]; then
    sql "SELECT pg_create_physical_replication_slot('$SLOT', true)" > /dev/null
    rm -rf "$WAL" /backups/last-day
  fi

  mkdir -p "$WAL"
}

# Everything that was committed before this starts is in the other place when it ends
save_changes() {
  local now position target file
  now="$(date +%s)"
  target="$(place)/changes"
  # Ends the current file. Does nothing when nothing changed
  position="$(sql 'SELECT pg_switch_wal()')"
  for _ in $(seq 1 40); do
    [ "$(sql "SELECT restart_lsn >= '$position' FROM pg_replication_slots WHERE slot_name = '$SLOT'")" = t ] && break
    sleep 0.5
  done
  [ "$(sql "SELECT restart_lsn >= '$position' FROM pg_replication_slots WHERE slot_name = '$SLOT'")" = t ]

  # The ones with .partial are not complete. A .history file says where a restored database branched off
  for file in "$WAL"/*.gz "$WAL"/*.history; do
    [ -f "$file" ] || continue
    encrypt < "$file" > "/backups/$(basename "$file").age"
    rclone copyto "/backups/$(basename "$file").age" "$target/$(basename "$file").age"
    rm "/backups/$(basename "$file").age" "$file"
  done
  metric changes_saved_timestamp_seconds "$now"
  touch /backups/changes-saved
}

daily() {
  local stamp folder finished target cutoff old
  stamp="$(date -u +%Y%m%dT%H%M%SZ)"
  folder=/backups/daily
  target="$(place)/daily"
  rm -rf "$folder"
  mkdir -p "$folder/copy"
  log "Daily backup $stamp"

  # For going back to any minute, together with the changes
  pg_basebackup -D "$folder/copy" -Ft -z -X stream -c fast
  finished="$(date +%s)"
  tar -cf - -C "$folder/copy" . | encrypt > "$folder/copy.tar.age"
  rm -rf "$folder/copy"
  # For another version of PostgreSQL, or to look at single tables
  pg_dump -Fc | encrypt > "$folder/database.dump.age"

  # After the database, so every file that it knows is in here, unless it was deleted meanwhile
  if [ -n "${ATTACHMENTS_S3_BUCKET:-}" ]; then
    mkdir "$folder/files"
    rclone copy "files:${ATTACHMENTS_S3_BUCKET}/${ATTACHMENTS_S3_PREFIX:-}" "$folder/files"
    tar -czf - -C "$folder/files" . | encrypt > "$folder/attachments.tar.gz.age"
    rm -rf "$folder/files"
  else
    tar -czf - -C /attachments . | encrypt > "$folder/attachments.tar.gz.age"
  fi

  rclone copy "$folder" "$target/$stamp"
  # Last: a folder without it is not complete. Going back is possible to any time after the copy was finished
  echo "$finished" | rclone rcat "$target/$stamp/complete"
  metric last_size_bytes "$(du -sb "$folder" | cut -f1)"
  metric last_success_timestamp_seconds "$(date +%s)"
  date -u +%F > /backups/last-day
  rm -rf "$folder"
  log "Daily backup $stamp is complete"

  # Only after a good one, so that the last good ones stay when the backups start to fail
  cutoff="$(date -u -d "-$RETENTION days" +%Y%m%dT%H%M%SZ)"
  rclone lsf --dirs-only "$target/" | while read -r old; do
    old="${old%/}"
    if [[ "$old" =~ ^[0-9]{8}T[0-9]{6}Z$ && "$old" < "$cutoff" ]]; then
      log "Deleting the backup $old"
      rclone purge "$target/$old"
    fi
  done
  # Two more days than the copies that need them
  rclone delete --min-age "$((RETENTION + 2))d" --include "*.gz.age" "$(place)/changes"
}

is_day_due() {
  # After a failure not at once again
  [ ! -f /backups/last-try ] || [ -z "$(find /backups/last-try -mmin -15)" ] || return 1
  [ -f /backups/last-day ] || return 0
  [ "$(cat /backups/last-day)" != "$(date -u +%F)" ] && [ "$((10#$(date -u +%H)))" -ge "${BACKUP_HOUR:-2}" ]
}

run() {
  local receiver="" day=""
  check_settings
  metric started "$(date +%s)"
  rm -f /backups/last-try
  trap 'kill $receiver $day 2>/dev/null; exit 0' TERM INT
  while true; do
    if [ -z "$receiver" ] || ! kill -0 "$receiver" 2>/dev/null; then
      if "$0" prepare; then
        pg_receivewal -D "$WAL" --slot "$SLOT" --compress=gzip --no-loop --status-interval=1 &
        receiver=$!
      fi
    fi

    "$0" changes || log "ERROR: The changes could not be saved; trying again in a minute."
    if is_day_due && { [ -z "$day" ] || ! kill -0 "$day" 2>/dev/null; }; then
      touch /backups/last-try
      # Meanwhile the changes go on
      { "$0" daily || log "ERROR: The daily backup failed; trying again in 15 minutes."; } &
      day=$!
    fi

    # In the background, so that a signal ends it at once
    sleep "${BACKUP_INTERVAL_SECONDS:-60}" &
    wait $!
  done
}

# Each part is a process of its own, and ends at its first error
case "${1:-run}" in
  run) run ;;
  prepare) prepare_slot ;;
  changes) save_changes ;;
  daily) daily ;;
  *) echo "Unknown: $1" >&2; exit 1 ;;
esac
