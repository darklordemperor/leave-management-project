#!/usr/bin/env bash
# Runs in a container of the image of "backup": puts the files of a database into /restore/data, which PostgreSQL then
# brings to the wanted time. Started by scripts/backup/restore-to-time.sh, with the private key as its input.
#   restore.sh "2027-01-02 10:30:00+00" | latest
set -euo pipefail
source remotes.sh

WANTED="${1:?Usage: restore.sh <time> | latest}"
umask 077
cat > /tmp/key
decrypt() { age -d -i /tmp/key "$@"; }
[ -z "$(ls -A /restore)" ] || { echo "ERROR: /restore is not empty" >&2; exit 1; }

if [ "$WANTED" = latest ]; then
  limit="$(date +%s)"
else
  limit="$(date -u -d "$WANTED" +%s)"
fi

# The newest copy that was finished before the wanted time, of this database or of the one that was backed up last
best=""
best_finished=0
while read -r file; do
  [[ "$file" =~ ^${BACKUP_DATABASE_ID:-[0-9]+}/daily/[0-9TZ]+/complete$ ]] || continue
  finished="$(rclone cat "backup:$BACKUP_S3_BUCKET/$file")"
  if [ "$finished" -le "$limit" ] && [ "$finished" -gt "$best_finished" ]; then
    best="${file%/complete}"
    best_finished="$finished"
  fi
done < <(rclone lsf -R --files-only --include "/*/daily/*/complete" "backup:$BACKUP_S3_BUCKET")
[ -n "$best" ] || { echo "ERROR: There is no backup from before $WANTED" >&2; exit 1; }
database="${best%%/*}"
stamp="${best##*/}"
echo "Starting with the backup $stamp of the database $database"

mkdir -p /restore/data/pg_wal /restore/changes /restore/copy
rclone cat "backup:$BACKUP_S3_BUCKET/$best/copy.tar.age" | decrypt | tar -xf - -C /restore/copy
tar -xzf /restore/copy/base.tar.gz -C /restore/data
tar -xzf /restore/copy/pg_wal.tar.gz -C /restore/data/pg_wal
rm -rf /restore/copy
rclone cat "backup:$BACKUP_S3_BUCKET/$best/attachments.tar.gz.age" | decrypt > /restore/attachments.tar.gz

# An hour more, because the clocks may differ. PostgreSQL takes only what it needs
since="$(date -u -d "${stamp:0:8} ${stamp:9:2}:${stamp:11:2}:${stamp:13:2}Z - 1 hour" +%FT%TZ)"
rclone copy --max-age "$since" --include "*.gz.age" "backup:$BACKUP_S3_BUCKET/$database/changes" /restore/changes
rclone copy --include "*.history.age" "backup:$BACKUP_S3_BUCKET/$database/changes" /restore/changes
for file in /restore/changes/*.age; do
  [ -f "$file" ] || continue
  decrypt "$file" > "${file%.age}"
  rm "$file"
done
echo "Found $(find /restore/changes -name '*.gz' | wc -l) files with later changes"

{
  echo "restore_command = 'if [ -f /restore/changes/%f.gz ]; then gunzip -c /restore/changes/%f.gz > %p; else cp /restore/changes/%f %p; fi'"
  echo "recovery_target_action = 'promote'"
  [ "$WANTED" = latest ] || echo "recovery_target_time = '$(date -u -d "$WANTED" '+%F %T.%6N+00')'"
} >> /restore/data/postgresql.auto.conf
touch /restore/data/recovery.signal
# For the script that started this
echo "$PGUSER" > /restore/user
echo "$PGDATABASE" > /restore/database
chmod 700 /restore/data
