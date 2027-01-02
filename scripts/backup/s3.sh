# shellcheck shell=bash
# For the other scripts: runs rclone with the ATTACHMENTS_S3_* settings of the API. The remote is called "s3".
# Usage: rclone_s3 [docker options] -- [rclone arguments]

ATTACHMENTS_VOLUME="${ATTACHMENTS_VOLUME:-leave-management-project_attachments_data}"
# An endpoint like http://s3:7070 only exists in the network of Docker Compose
DOCKER_NETWORK="${DOCKER_NETWORK:-leave-management-project_default}"

s3_path() {
  local prefix="${ATTACHMENTS_S3_PREFIX:-}"
  prefix="${prefix#/}"
  echo "s3:${ATTACHMENTS_S3_BUCKET}/${prefix%/}"
}

rclone_s3() {
  local options=()
  while [ "$1" != "--" ]; do
    options+=("$1")
    shift
  done
  shift

  # Without values on the command line, where other users of the computer could read them. Without keys rclone looks for
  # the role of the machine, like the API does
  export RCLONE_CONFIG_S3_TYPE=s3 \
    RCLONE_CONFIG_S3_PROVIDER="$([ -n "${ATTACHMENTS_S3_ENDPOINT:-}" ] && echo Other || echo AWS)" \
    RCLONE_CONFIG_S3_ENDPOINT="${ATTACHMENTS_S3_ENDPOINT:-}" \
    RCLONE_CONFIG_S3_REGION="${ATTACHMENTS_S3_REGION:-us-east-1}" \
    RCLONE_CONFIG_S3_ACCESS_KEY_ID="${ATTACHMENTS_S3_ACCESS_KEY:-}" \
    RCLONE_CONFIG_S3_SECRET_ACCESS_KEY="${ATTACHMENTS_S3_SECRET_KEY:-}" \
    RCLONE_CONFIG_S3_FORCE_PATH_STYLE="${ATTACHMENTS_S3_FORCE_PATH_STYLE:-true}" \
    RCLONE_CONFIG_S3_ENV_AUTH="$([ -n "${ATTACHMENTS_S3_ACCESS_KEY:-}" ] && echo false || echo true)" \
    RCLONE_CONFIG_S3_NO_CHECK_BUCKET=true

  docker run --rm --network "$DOCKER_NETWORK" \
    -e RCLONE_CONFIG_S3_TYPE -e RCLONE_CONFIG_S3_PROVIDER -e RCLONE_CONFIG_S3_ENDPOINT -e RCLONE_CONFIG_S3_REGION \
    -e RCLONE_CONFIG_S3_ACCESS_KEY_ID -e RCLONE_CONFIG_S3_SECRET_ACCESS_KEY -e RCLONE_CONFIG_S3_FORCE_PATH_STYLE \
    -e RCLONE_CONFIG_S3_ENV_AUTH -e RCLONE_CONFIG_S3_NO_CHECK_BUCKET \
    ${options[@]+"${options[@]}"} \
    rclone/rclone:1.71.0 "$@"
}
