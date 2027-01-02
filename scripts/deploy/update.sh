#!/usr/bin/env bash
# Brings a running production to another version, one instance of the API at a time, so that it always answers. Goes back
# by itself when the new version does not start. Check out the tag of the new version first:
#   git fetch --tags && git checkout v1.3.0
#   bash scripts/deploy/update.sh 1.3.0
# Options:  --no-backup  there is a backup from just now    --no-pull  the images are on this computer already
set -euo pipefail

version=""
backup=1
pull=1
for argument in "$@"; do
  case "$argument" in
    --no-backup) backup="" ;;
    --no-pull) pull="" ;;
    -*) echo "ERROR: Unknown option $argument" >&2; exit 1 ;;
    *) version="$argument" ;;
  esac
done
[ -n "$version" ] || { echo "Usage: update.sh <version, such as 1.3.0> [--no-backup] [--no-pull]" >&2; exit 1; }
# The tag has a v, and the images have none
version="${version#v}"

cd "$(dirname "$0")/../.."
[ -f .env ] || { echo "ERROR: There is no .env" >&2; exit 1; }
if [ -z "${COMPOSE_FILE:-}" ]; then
  # Windows has the colon in its paths already
  if command -v cygpath > /dev/null; then export COMPOSE_PATH_SEPARATOR=";"; fi
  export COMPOSE_FILE="docker-compose.yml${COMPOSE_PATH_SEPARATOR:-:}docker-compose.prod.yml"
fi
# Where the version in .env counts, and not one of this shell
unset LEAVE_VERSION
export MSYS_NO_PATHCONV=1

say() { echo "$(date +%T) $*"; }
instances() { docker compose ps -q backend; }
version_of() { docker inspect -f '{{.Config.Image}}' "$1" | sed 's/.*://'; }
set_version() {
  # Everything else of .env, such as its comments, stays
  if grep -q '^LEAVE_VERSION=' .env; then
    sed -i "s/^LEAVE_VERSION=.*/LEAVE_VERSION=$1/" .env
  else
    printf '\nLEAVE_VERSION=%s\n' "$1" >> .env
  fi
}

mapfile -t running < <(instances)
count="${#running[@]}"
[ "$count" -gt 0 ] || { echo "ERROR: The API does not run. Start it as docker-compose.prod.yml says." >&2; exit 1; }
before="$(version_of "${running[0]}")"
[ "$before" != "$version" ] || { echo "ERROR: $version runs already." >&2; exit 1; }

# One more instance with the version of .env. The others stay as they are
add_instance() {
  local known new
  known="$(instances)"
  docker compose up -d --no-deps --no-recreate --no-build --scale "backend=$(($(wc -l <<< "$known") + 1))" backend 2> /tmp/update-$$ \
    || { cat /tmp/update-$$ >&2; return 1; }
  new="$(instances | grep -vxF "$known")"
  for _ in $(seq 1 "${HEALTH_TIMEOUT_SECONDS:-120}"); do
    if docker exec "$new" curl -fs -o /dev/null http://localhost:8080/health 2> /dev/null; then
      # Nginx looks for new instances every 5 seconds
      sleep 7
      return 0
    fi
    sleep 1
  done
  echo "ERROR: The new instance is not healthy. Its last words:" >&2
  docker logs --tail 30 "$new" >&2
  return 1
}

# Lets it finish what it does
remove_instance() {
  docker stop -t 40 "$1" > /dev/null
  docker rm "$1" > /dev/null
}

# Until as many as before run, all of the version in .env. Removes an instance only after another one took its place
replace_all_but() {
  local wanted="$1" id
  for id in $(instances); do
    if [ "$(version_of "$id")" != "$wanted" ]; then
      if [ "$(instances | wc -l)" -le "$count" ]; then
        add_instance || return 1
      fi
      remove_instance "$id"
      say "An instance with $wanted replaced one with another version"
    fi
  done
}

changed=""
go_back() {
  local id
  trap - EXIT INT TERM
  rm -f /tmp/update-$$
  [ -n "$changed" ] || return 0
  say "Going back to $before"
  set_version "$before"
  # The newest one is the one that failed. Without it there is one less to wait for
  for id in $(instances); do
    if [ "$(version_of "$id")" = "$version" ] && ! docker exec "$id" curl -fs -o /dev/null http://localhost:8080/health 2> /dev/null; then
      docker rm -f "$id" > /dev/null
    fi
  done
  if ! replace_all_but "$before" || ! docker compose up -d --no-deps --no-build --wait frontend 2> /dev/null; then
    echo "ERROR: Going back did not work either. See: docker compose ps, and docker compose logs backend" >&2
    exit 1
  fi
  say "The version $before runs again. The database keeps its new migrations, which the old version does not mind."
  exit 1
}
trap go_back EXIT
trap 'exit 1' INT TERM

say "From $before to $version"
if [ -n "$pull" ]; then
  LEAVE_VERSION="$version" docker compose pull backend frontend
fi
if [ -n "$backup" ]; then
  env_value() { grep "^$1=" .env | tail -1 | cut -d= -f2- | tr -d '\r'; }
  for name in POSTGRES_DB POSTGRES_USER ATTACHMENTS_S3_BUCKET ATTACHMENTS_S3_ENDPOINT ATTACHMENTS_S3_REGION \
    ATTACHMENTS_S3_ACCESS_KEY ATTACHMENTS_S3_SECRET_KEY ATTACHMENTS_S3_PREFIX; do
    value="$(env_value "$name" || true)"
    [ -z "$value" ] || export "$name=$value"
  done
  ATTACHMENTS_VOLUME="$(docker volume ls -q --filter "label=com.docker.compose.volume=attachments_data" \
    --filter "label=com.docker.compose.project=$(docker inspect -f '{{index .Config.Labels "com.docker.compose.project"}}' "${running[0]}")")" \
    bash scripts/backup/backup.sh
fi

say "Changing the database"
LEAVE_VERSION="$version" docker compose run --rm --no-deps -T backend --migrate
docker compose run --rm --no-deps -T attachments-owner

changed=1
set_version "$version"
replace_all_but "$version"
# Only one Nginx can have the port, so this takes a second or two in which nobody gets an answer
docker compose up -d --no-deps --no-build --wait frontend 2> /dev/null
# Files that an old version saved in the meantime
docker compose run --rm --no-deps -T attachments-owner

trap - EXIT
rm -f /tmp/update-$$
say "The version $version runs, with $count instances of the API"
