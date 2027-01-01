#!/usr/bin/env bash
set -euo pipefail

# Copies the attachments from the Docker volume to S3, when you change the API from the one to the other. Changes and
# deletes nothing in the volume, and can run again: what S3 already has is skipped.
: "${ATTACHMENTS_S3_BUCKET:?Set ATTACHMENTS_S3_BUCKET, for example with: set -a; source .env; set +a}"
source "$(dirname "${BASH_SOURCE[0]}")/s3.sh"

# Otherwise Docker would create an empty one
docker volume inspect "$ATTACHMENTS_VOLUME" > /dev/null

TARGET="$(s3_path)"
echo "Copying the attachments of ${ATTACHMENTS_VOLUME} -> ${TARGET}"
rclone_s3 -v "${ATTACHMENTS_VOLUME}:/data:ro" -- copy /data "$TARGET" --stats-one-line -v
echo "Comparing every file..."
rclone_s3 -v "${ATTACHMENTS_VOLUME}:/data:ro" -- check /data "$TARGET" --one-way
echo "All attachments are in S3."
