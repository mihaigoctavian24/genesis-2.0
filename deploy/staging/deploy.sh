#!/usr/bin/env bash
# Runs on the staging VM as the deploy user. Usage: deploy.sh <API_DIGEST> <WORKER_DIGEST>
# The GHCR login is done by the CI job right before this script and undone right after it;
# this script stores no registry credential.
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

printf 'API_DIGEST=%s\nWORKER_DIGEST=%s\n' "$api_digest" "$worker_digest" > .env.images

compose=(docker compose -f compose.staging.yml --env-file .env.staging --env-file .env.images)

"${compose[@]}" pull
"${compose[@]}" up -d --remove-orphans

for _ in $(seq 1 30); do
  not_running=$("${compose[@]}" ps --format '{{.Service}} {{.State}}' | grep -vc ' running$' || true)
  if [ "$not_running" -eq 0 ]; then
    break
  fi
  sleep 2
done

"${compose[@]}" ps --format '{{.Service}} {{.Image}}'

if [ "$not_running" -ne 0 ]; then
  echo "some services are not running" >&2
  "${compose[@]}" ps >&2
  exit 1
fi
