# shellcheck shell=bash
# For the other scripts: tells rclone about the place of the backups ("backup:") and of the attachments ("files:"), with
# environment variables, because others can see a command line

remote() {
  local name="RCLONE_CONFIG_$1" endpoint="$2_ENDPOINT" region="$2_REGION" key="$2_ACCESS_KEY" secret="$2_SECRET_KEY"
  export "${name}_TYPE=s3" \
    "${name}_PROVIDER=$([ -n "${!endpoint:-}" ] && echo Other || echo AWS)" \
    "${name}_ENDPOINT=${!endpoint:-}" \
    "${name}_REGION=${!region:-us-east-1}" \
    "${name}_ACCESS_KEY_ID=${!key:-}" \
    "${name}_SECRET_ACCESS_KEY=${!secret:-}" \
    "${name}_ENV_AUTH=$([ -n "${!key:-}" ] && echo false || echo true)" \
    "${name}_FORCE_PATH_STYLE=true" \
    "${name}_NO_CHECK_BUCKET=true"
}

remote BACKUP BACKUP_S3
remote FILES ATTACHMENTS_S3
export RCLONE_CONFIG=/dev/null RCLONE_CACHE_DIR=/tmp/rclone
