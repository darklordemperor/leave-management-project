# PostgreSQL Backup and Restore Drill

Scripts for automated logical backups (`pg_dump -Fc`) and isolated restore verification against PostgreSQL 16. GitHub Actions runs a backup and a drill every night (`.github/workflows/nightly-ops.yml`).

## Create a Backup

```bash
set -a; source .env; set +a
./scripts/backup/backup.sh
```

`set -a` matters: without it the script does not see the settings of `.env`, and looks for another database.

The database goes to `./backups/leave_<db>_<timestamp>.dump` and the attachments to `./backups/leave_attachments_<timestamp>.tar.gz`. Git ignores this folder. Older backups beyond `BACKUP_RETENTION_DAYS` (default `14`) are pruned automatically.

The attachments come from S3 when `ATTACHMENTS_S3_BUCKET` is set, and otherwise from the volume `leave-management-project_attachments_data`. When your folder or Compose project has another name, set `ATTACHMENTS_VOLUME` (`docker volume ls`) and, for S3, `DOCKER_NETWORK` (`docker network ls`). A backup from S3 needs free space in Docker for all files.

## Restore the Attachments

```bash
docker run --rm -i -v leave-management-project_attachments_data:/data postgres:16-alpine sh -c 'tar -xzf - -C /data' < ./backups/leave_attachments_<timestamp>.tar.gz
```

For S3, run `copy-attachments-to-s3.sh` afterwards.

## Move the Attachments to S3

1. Stop the API, so nobody adds a file meanwhile: `docker compose stop backend`.
2. Set `ATTACHMENTS_S3_*` in `.env`. For the S3 server of this project, start it: `docker compose --profile s3 up -d s3`.
3. Copy the files. This changes nothing in the volume, and can run again:

   ```bash
   set -a; source .env; set +a
   ./scripts/backup/copy-attachments-to-s3.sh
   ```

4. Start the API again: `docker compose --profile s3 up -d`.

## Run a Restore Verification Drill

```bash
./scripts/backup/restore-drill.sh ./backups/leave_<db>_<timestamp>.dump ./backups/leave_attachments_<timestamp>.tar.gz
```

This starts an isolated `postgres:16-alpine` container, restores the dump, shows row counts of all four module schemas (`identity`, `leave`, `notifications`, `messaging`), and removes the throwaway container automatically. It fails when the database has no users or a file of the database is not in the archive. Without the second argument it only checks the database.
