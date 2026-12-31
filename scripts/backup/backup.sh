#!/usr/bin/env bash
set -euo pipefail

# Creates a compressed custom-format PostgreSQL dump from the running Docker container.
CONTAINER="${POSTGRES_CONTAINER:-leave-management-postgres}"
DB="${POSTGRES_DB:-leavedb}"
USER="${POSTGRES_USER:-admin}"
OUT_DIR="${BACKUP_DIR:-./backups}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-14}"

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

find "$OUT_DIR" -name "leave_${DB}_*.dump" -type f -mtime "+${RETENTION_DAYS}" -delete
echo "Backup completed: ${OUT_FILE} ($(wc -c < "$OUT_FILE") bytes)"
