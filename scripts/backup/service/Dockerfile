# The same version as the database, or pg_dump and pg_basebackup refuse to work
FROM postgres:16-alpine
RUN apk add --no-cache age coreutils rclone tar
COPY backup-service.sh restore.sh remotes.sh /usr/local/bin/
# The folders of the volumes belong to this user, who also runs the database
RUN chmod 755 /usr/local/bin/backup-service.sh /usr/local/bin/restore.sh \
    && install -d -o postgres -g postgres /backups /metrics /restore
USER postgres
ENTRYPOINT ["backup-service.sh"]
