#!/usr/bin/env bash
# Runs on the staging VM as the deploy user. Usage: [STAGING_DB_ENABLED=true] deploy.sh <API_DIGEST> <WORKER_DIGEST>
# STAGING_DB_ENABLED says whether migrations ran for this deploy (the CI job passes the repository variable). Without
# it, a deploy whose api or worker would connect to the database is refused: new code must not meet an unmigrated
# schema.
# The GHCR login is done by the CI job right before this script and undone right after it;
# this script stores no registry credential.
#
# The new digests go to .env.images.new; only a deploy that passes the checks below replaces .env.images.
# A failed deploy is rolled back to the digests in .env.images (the last good deploy) and exits non-zero.
set -euo pipefail

if [ "$#" -ne 2 ]; then
  echo "usage: $0 <API_DIGEST> <WORKER_DIGEST>" >&2
  exit 2
fi

api_digest=$1
worker_digest=$2
digest_re='^sha256:[0-9a-f]{64}$'
if [[ ! $api_digest =~ $digest_re || ! $worker_digest =~ $digest_re ]]; then
  echo "digests must look like sha256:<64 hex>" >&2
  exit 2
fi

compose_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/../compose" && pwd)"
cd "$compose_dir"

# API_HOST lives in the VM-only .env.staging.
api_host=$(grep -E '^API_HOST=' .env.staging | head -1 | cut -d= -f2-)

STABLE_SECONDS=${STABLE_SECONDS:-45}
TIMEOUT_SECONDS=${TIMEOUT_SECONDS:-180}

# The database connections live in the VM-only .env.db, which Compose reads only to interpolate the compose file:
# each service gets its own role's connection and never the other's. The file is optional (no database yet).
db_env=()
if [ -f .env.db ]; then
  db_env=(--env-file .env.db)
fi
# The hook secret lives in the VM-only .env.auth, written by the deploy job over SSH and used, like .env.db, only to
# interpolate the compose file: it reaches the api container alone, as Auth__HookSecret. Optional: without the file
# the API starts and the before-user-created hook answers 503.
auth_env=()
if [ -f .env.auth ]; then
  auth_env=(--env-file .env.auth)
fi
# Older VMs kept the connections in .env.staging, whose keys reach both containers. They still work, with a warning.
if grep -qE '^[[:space:]]*(API|WORKER)_DB_CONNECTION=[^[:space:]]' .env.staging; then
  echo "WARNING: .env.staging sets API_DB_CONNECTION or WORKER_DB_CONNECTION, so api and worker each receive" \
    "both credentials; move them to .env.db (deploy/staging/README.md, section 3)" >&2
fi

compose_with() {
  docker compose -f compose.staging.yml --env-file .env.staging ${db_env[@]+"${db_env[@]}"} ${auth_env[@]+"${auth_env[@]}"} --env-file "$1" "${@:2}"
}

# One line per expected service: "<service> <state> <health> <restarts>", exited containers included.
service_states() {
  local env_file=$1 service id
  # Sorted: `config --services` does not keep one order between calls, and the stability check compares
  # consecutive snapshots as strings.
  for service in $(compose_with "$env_file" config --services | sort); do
    id=$(compose_with "$env_file" ps --all --quiet "$service" | head -1)
    if [ -z "$id" ]; then
      echo "$service missing - 0"
      continue
    fi
    docker inspect --format "$service {{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{else}}-{{end}} {{.RestartCount}}" "$id"
  done
}

# Every service must be running (and healthy when it has a healthcheck) with no restart for STABLE_SECONDS
# in a row: a crash-looping container flips between running and restarting and its restart count grows.
wait_until_stable() {
  local env_file=$1 deadline=$((SECONDS + TIMEOUT_SECONDS)) stable_since="" previous="" current
  while [ "$SECONDS" -lt "$deadline" ]; do
    current=$(service_states "$env_file")
    if echo "$current" | awk '$2 != "running" || ($3 != "-" && $3 != "healthy") { bad = 1 } END { exit !bad }'; then
      stable_since=""
    elif [ "$current" != "$previous" ] || [ -z "$stable_since" ]; then
      stable_since=$SECONDS
    elif [ $((SECONDS - stable_since)) -ge "$STABLE_SECONDS" ]; then
      echo "$current"
      return 0
    fi
    previous=$current
    sleep 3
  done
  echo "services did not become stable within ${TIMEOUT_SECONDS} s:" >&2
  echo "$current" >&2
  return 1
}

# The API answers through Caddy (TLS, routing, readiness including the issuer's keys); the worker proves its
# loop runs by logging a heartbeat after it started.
smoke() {
  local env_file=$1 started=$2
  curl -fsS --max-time 10 --resolve "${api_host}:443:127.0.0.1" -o /dev/null "https://${api_host}/health/ready" \
    || { echo "API readiness failed through Caddy" >&2; return 1; }
  grep -q 'Worker heartbeat' < <(compose_with "$env_file" logs --no-log-prefix --since "$started" worker) \
    || { echo "the worker logged no heartbeat since ${started}" >&2; return 1; }
}

# Compose does not recreate Caddy when only the Caddyfile changed, so it is reloaded every time (a no-op when
# unchanged). Retried because a freshly created container needs a moment before its admin endpoint listens.
reload_caddy() {
  local env_file=$1
  for _ in $(seq 1 10); do
    if compose_with "$env_file" exec -T caddy caddy reload --config /etc/caddy/Caddyfile --adapter caddyfile; then
      return 0
    fi
    sleep 2
  done
  echo "Caddy did not accept the Caddyfile" >&2
  return 1
}

# Commands inside an `if` condition do not trip `set -e`, so every step returns explicitly on failure.
deploy_with() {
  local env_file=$1 started
  started=$(date -u +%Y-%m-%dT%H:%M:%SZ)
  compose_with "$env_file" pull || return 1
  compose_with "$env_file" up -d --remove-orphans || return 1
  reload_caddy "$env_file" || return 1
  wait_until_stable "$env_file" || return 1
  smoke "$env_file" "$started"
}

printf 'API_DIGEST=%s\nWORKER_DIGEST=%s\n' "$api_digest" "$worker_digest" > .env.images.new

# Exit 0 when api or worker resolves a non-empty database connection, 1 when neither does, 2 when the compose file
# cannot be resolved. The resolved configuration holds secrets, so it is only searched, never printed.
db_connections_set() {
  local resolved
  resolved=$(compose_with "$1" config --format json api worker) || return 2
  grep -qE '"ConnectionStrings__genesis": *"[^"]' <<<"$resolved"
}

if [ "${STAGING_DB_ENABLED:-}" != "true" ]; then
  db_status=0
  db_connections_set .env.images.new || db_status=$?
  if [ "$db_status" -ne 1 ]; then
    if [ "$db_status" -eq 0 ]; then
      echo "api or worker has a database connection (.env.db or .env.staging), but STAGING_DB_ENABLED is not" \
        "true, so no migration ran for this deploy; refusing to deploy. Set the repository variable (or export" \
        "STAGING_DB_ENABLED=true for a manual run) or empty the connections." >&2
    else
      echo "could not resolve compose.staging.yml to check the database connections" >&2
    fi
    rm -f .env.images.new
    exit 1
  fi
fi

if deploy_with .env.images.new; then
  mv .env.images.new .env.images
  compose_with .env.images ps --format '{{.Service}} {{.Image}}'
  echo "deployed api ${api_digest} and worker ${worker_digest}"
  exit 0
fi

echo "deploy failed" >&2
compose_with .env.images.new ps --all >&2 || true
compose_with .env.images.new logs --tail 50 api worker >&2 || true
rm -f .env.images.new

if [ -f .env.images ]; then
  echo "rolling back to the last good digests:" >&2
  cat .env.images >&2
  if deploy_with .env.images; then
    echo "rollback succeeded" >&2
  else
    echo "rollback FAILED: staging needs attention" >&2
  fi
else
  echo "no previous deploy to roll back to" >&2
fi
exit 1
