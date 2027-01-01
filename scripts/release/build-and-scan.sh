#!/usr/bin/env bash
# Builds the images of the API and the frontend, and refuses them when a known serious security problem has a fix.
#   bash scripts/release/build-and-scan.sh [version]
set -euo pipefail

version="${1:-local}"
prefix="${IMAGE_PREFIX:-ghcr.io/darklordemperor/leave-management-project}"
# Names of images have no capitals
prefix="$(echo "$prefix" | tr "[:upper:]" "[:lower:]")"
# With its digest, so nobody can put something else under the same version
scanner="anchore/grype:v0.124.0@sha256:4a04a5aa499cf7b31034a7a64adc098d642ab35b76535db878503dfacf8e9a77"

cd "$(dirname "$0")/../.."
folder="$(mktemp -d)"
trap 'rm -rf "$folder"' EXIT

build_and_scan() {
  local part="$1" image="$prefix/$1:$version"
  # --pull gets the newest base image, which has the newest fixes
  docker build --pull --label "org.opencontainers.image.version=$version" \
    --label "org.opencontainers.image.source=https://github.com/darklordemperor/leave-management-project" \
    --tag "$image" "$part" || return 1
  # The scanner only gets this file, and no access to Docker. It runs as another user
  docker save "$image" --output "$folder/$part.tar" && chmod 644 "$folder/$part.tar" || return 1
  echo "Scanning $image"
  MSYS_NO_PATHCONV=1 docker run --rm -v "$(cygpath -m "$folder" 2>/dev/null || echo "$folder"):/images:ro" "$scanner" \
    "docker-archive:/images/$part.tar" --only-fixed --fail-on high
}

# Both at the same time, each with its own log
chmod 755 "$folder"
build_and_scan backend > "$folder/backend.log" 2>&1 & backend=$!
build_and_scan frontend > "$folder/frontend.log" 2>&1 & frontend=$!

failed=0
wait "$backend" || failed=1
cat "$folder/backend.log"
wait "$frontend" || failed=1
cat "$folder/frontend.log"
exit "$failed"
