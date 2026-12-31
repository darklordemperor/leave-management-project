# PostgreSQL Backup and Restore Drill

Scripts for automated logical backups (`pg_dump -Fc`) and isolated restore verification against PostgreSQL 16.

## Create a Backup

```bash
source .env
./scripts/backup/backup.sh
```

Backups are written to `./backups/leave_<db>_<timestamp>.dump` and older dumps beyond `BACKUP_RETENTION_DAYS` (default `14`) are pruned automatically.

## Run a Restore Verification Drill

```bash
./scripts/backup/restore-drill.sh ./backups/leave_<db>_<timestamp>.dump
```

This starts an isolated `postgres:16-alpine` container, restores the dump, verifies row counts across all four module schemas (`identity`, `leave`, `notifications`, `messaging`), and removes the throwaway container automatically.
