# PostgreSQL Backup and Restore Drill

There are two ways. Production should have the first one:

| | [Automatic](#automatic-backups) | [By hand](#create-a-backup) |
| --- | --- | --- |
| Runs | By itself, every minute and every night | When you start it, also before every update |
| Goes back to | Any minute | The moment of the backup |
| Where | Encrypted, in S3 | A folder on this computer, not encrypted |

## Automatic Backups

The service `backup` saves every change of the database about once a minute, and a full copy of the database and the attachments every night.

1. Create a key on **your own computer**, not on the server. The server only gets the public part (`age1...`), so somebody who breaks into it cannot read the backups:

   ```bash
   docker run --rm alpine:3 sh -c 'apk add -q age && age-keygen' > leave-backup-key.txt
   ```

   **Keep this file in two safe places, such as a password manager. Without it nobody can read the backups, also not you.**
2. Create a bucket with another provider or at least on another computer. Its key should only be good for this bucket. Turn on versions or a lock for the objects if you can: the server has to delete old backups, so somebody who breaks into it could delete all of them.
3. Set `BACKUP_AGE_RECIPIENT` and `BACKUP_S3_*` in `.env`, and add `backup` to `COMPOSE_PROFILES`. `BACKUP_HOUR` (UTC, default `2`) and `BACKUP_RETENTION_DAYS` (default `14`) are optional.
4. Start it. The first full copy begins at once:

   ```bash
   docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d
   ```

   ```bash
   docker compose logs backup
   ```

The log says when a daily backup is complete. With `monitoring`, alerts tell you when the last one is older than a day, or the changes are late by 15 minutes. The service needs free space in Docker for one copy of everything.

While the service does not run, PostgreSQL keeps the changes for it, up to 4 GB. To turn it off for good, delete what PostgreSQL remembers about it:

```bash
docker compose exec postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT pg_drop_replication_slot('"'leave_backup'"')"'
```

### Go back to a minute

Give the key and the time, with its zone, or `latest` for the last change. This puts a database into a **new** volume and does not touch the running one:

```bash
export COMPOSE_FILE=docker-compose.yml:docker-compose.prod.yml
```

```bash
bash scripts/backup/restore-to-time.sh leave-backup-key.txt "2027-01-02 10:30:00+07" leave-restored
```

On a new server, check out the same version, and bring the old `.env` first. It is not in the backups, and without `TWO_FACTOR_KEY` the two-step sign-in and the webhooks do not work. When the bucket has several databases, the script uses the one with the newest backup; choose another by setting `BACKUP_DATABASE_ID` to the name of its folder.

To look at single rows, start a PostgreSQL with the volume, and delete it afterwards:

```bash
docker run --rm -it --network none -v leave-restored:/restore -e PGDATA=/restore/data postgres:16-alpine
```

To use it instead of the running database, which **replaces everything since then**:

1. Stop what writes, and make a [backup by hand](#create-a-backup) of how it is now: `docker compose stop backend backup`.
2. Stop the database: `docker compose stop postgres`.
3. Copy the files over the old ones:

   ```bash
   docker run --rm -v leave-restored:/from:ro -v leave-management-project_postgres_data:/to postgres:16-alpine sh -c 'find /to -mindepth 1 -delete && cp -a /from/data/. /to/'
   ```

4. Start everything again with `up -d`. The service `backup` notices the other database, and begins with a new full copy.
5. The attachments of the last night before that time are in `attachments.tar.gz` of the same volume. Files that are newer stay in the running volume, so you only need it when that one is lost.

`restore-to-time-drill.sh` tries all of this with a small database of its own, every night in GitHub Actions. It takes about a minute, and does not touch the running project:

```bash
bash scripts/backup/restore-to-time-drill.sh
```

## Backups by Hand

Scripts for logical backups (`pg_dump -Fc`) and isolated restore verification against PostgreSQL 16. GitHub Actions runs a backup and a drill every night (`.github/workflows/nightly-ops.yml`).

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
