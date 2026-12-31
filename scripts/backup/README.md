# PostgreSQL Backup and Restore Drill

Scripts for automated logical backups (`pg_dump -Fc`) and isolated restore verification against PostgreSQL 16.

## Create a Backup

```bash
source .env
./scripts/backup/backup.sh
```

The database goes to `./backups/leave_<db>_<timestamp>.dump` and the attachments to `./backups/leave_attachments_<timestamp>.tar.gz`. The volume of the attachments is `leave-management-project_attachments_data`; set `ATTACHMENTS_VOLUME` when your folder or Compose project has another name (`docker volume ls`). Older backups beyond `BACKUP_RETENTION_DAYS` (default `14`) are pruned automatically.

## Restore the Attachments

```bash
docker run --rm -i -v leave-management-project_attachments_data:/data postgres:16-alpine sh -c 'tar -xzf - -C /data' < ./backups/leave_attachments_<timestamp>.tar.gz
```

## Run a Restore Verification Drill

```bash
./scripts/backup/restore-drill.sh ./backups/leave_<db>_<timestamp>.dump
```

This starts an isolated `postgres:16-alpine` container, restores the dump, verifies row counts across all four module schemas (`identity`, `leave`, `notifications`, `messaging`), and removes the throwaway container automatically.
