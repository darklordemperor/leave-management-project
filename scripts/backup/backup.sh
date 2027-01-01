#!/usr/bin/env bash
set -euo pipefail

# Saves the database (compressed custom-format dump) and the attachments from the running Docker containers.
CONTAINER="${POSTGRES_CONTAINER:-leave-management-postgres}"
DB="${POSTGRES_DB:-leavedb}"
USER="${POSTGRES_USER:-admin}"
OUT_DIR="${BACKUP_DIR:-./backups}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-14}"
source "$(dirname "${BASH_SOURCE[0]}")/s3.sh"

mkdir -p "$OUT_DIR"
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
OUT_FILE="${OUT_DIR}/leave_${DB}_${STAMP}.dump"

echo "Backing up ${DB} from container ${CONTAINER} -> ${OUT_FILE}"
docker exec "$CONTAINER" pg_dump -U "$USER" -d "$DB" -Fc > "$OUT_FILE"

if [ ! -s "$OUT_FILE" ]; then
  echo "ERROR: Backup file is empty." >&2
  rm -f "$OUT_FILE"
  exit 1
fi

# After the database, so every file that the dump knows is in here, unless it was deleted meanwhile
FILES="${OUT_DIR}/leave_attachments_${STAMP}.tar.gz"
if [ -n "${ATTACHMENTS_S3_BUCKET:-}" ]; then
  rclone_s3 --entrypoint sh -- -c \
    'mkdir /tmp/files && rclone copy "$1" /tmp/files && tar -czf - -C /tmp/files .' sh "$(s3_path)" > "$FILES"
  echo "Attachments saved from S3: ${FILES} ($(wc -c < "$FILES") bytes)"
elif docker volume inspect "$ATTACHMENTS_VOLUME" > /dev/null 2>&1; then
  docker run --rm -v "${ATTACHMENTS_VOLUME}:/data:ro" postgres:16-alpine sh -c 'tar -czf - -C /data .' > "$FILES"
  echo "Attachments saved: ${FILES} ($(wc -c < "$FILES") bytes)"
else
  echo "WARNING: volume ${ATTACHMENTS_VOLUME} not found, attachments are NOT saved. Set ATTACHMENTS_VOLUME." >&2
fi

find "$OUT_DIR" -name "leave_attachments_*.tar.gz" -type f -mtime "+${RETENTION_DAYS}" -delete
find "$OUT_DIR" -name "leave_${DB}_*.dump" -type f -mtime "+${RETENTION_DAYS}" -delete
echo "Backup completed: ${OUT_FILE} ($(wc -c < "$OUT_FILE") bytes)"
