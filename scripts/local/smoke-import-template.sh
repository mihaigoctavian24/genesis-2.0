#!/usr/bin/env bash
# Proves that the workbook library works in the production image: publishes the API container (the same chiseled base image as
# CI), runs it beside a throwaway PostgreSQL and the local Supabase stack, signs in as a fictional general-secretariat account
# and downloads the rooms import template, which must be an .xlsx (it starts with the bytes PK) that ClosedXML can open. The same
# run sends an 11 MB upload, which Kestrel must answer with 413.
#
# Usage: bash scripts/local/smoke-import-template.sh
#
# Needs: Docker, `supabase start` already running, and `bash scripts/local/setup-auth-secrets.sh` run once (the stack and the
# container share the sign-up hook secret in supabase/.env). Nothing paid is started; every container, network and temporary file
# this script creates is removed when it ends. Secrets stay in a mode 600 file of a temporary directory and are never printed.
# Environment: GENESIS_TEST_PG_IMAGE (PostgreSQL image, default postgres:17), GENESIS_SMOKE_BIND (address the API port is published
# on, default 127.0.0.1; use 0.0.0.0 on Linux, where the stack reaches the host through the Docker bridge).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"

run="$(openssl rand -hex 5)"
network="genesis-smoke-$run"
database_container="genesis-smoke-pg-$run"
api_container="genesis-smoke-api-$run"
image="genesis-api:smoke-local"
pg_image="${GENESIS_TEST_PG_IMAGE:-postgres:17}"
bind="${GENESIS_SMOKE_BIND:-127.0.0.1}"
api_port=5080
scratch="$(mktemp -d)"

# shellcheck disable=SC2329  # invoked by the EXIT trap
cleanup() {
  docker rm -f "$api_container" "$database_container" >/dev/null 2>&1 || true
  docker network rm "$network" >/dev/null 2>&1 || true
  rm -rf "$scratch"
}
trap cleanup EXIT

fail() {
  echo "smoke-import-template: $*" >&2
  exit 1
}

docker info >/dev/null 2>&1 || fail "Docker is not running."
supabase status >/dev/null 2>&1 || fail "the local Supabase stack is not running: run 'supabase start' (and 'bash scripts/local/setup-auth-secrets.sh' once) first."
[ -f supabase/.env ] || fail "supabase/.env is missing: run 'bash scripts/local/setup-auth-secrets.sh' and restart the stack."
if (exec 3<>"/dev/tcp/127.0.0.1/$api_port") 2>/dev/null; then
  fail "something already listens on port $api_port, where the stack calls its sign-up hook."
fi

# The hook secret, as the Supabase CLI reads it: without surrounding quotes.
hook_secret="$(sed -n 's/^GENESIS_AUTH_HOOK_SECRET=//p' supabase/.env | head -n 1 | tr -d '\r' | sed -e "s/^[\"']//" -e "s/[\"']\$//")"
[ -n "$hook_secret" ] || fail "GENESIS_AUTH_HOOK_SECRET is empty in supabase/.env: run 'bash scripts/local/setup-auth-secrets.sh'."

echo "Publishing the API image ($image)..."
dotnet publish src/Genesis.Api -c Release -t:PublishContainer -p:ContainerImageTags=smoke-local -nologo -v:q

echo "Starting a throwaway PostgreSQL..."
superuser_password="$(openssl rand -hex 16)"
migrator_password="$(openssl rand -hex 16)"
api_password="$(openssl rand -hex 16)"
worker_password="$(openssl rand -hex 16)"
umask 077
printf 'POSTGRES_PASSWORD=%s\nPOSTGRES_DB=genesis\n' "$superuser_password" >"$scratch/postgres.env"
docker network create "$network" >/dev/null
docker run -d --name "$database_container" --network "$network" --env-file "$scratch/postgres.env" -p 127.0.0.1::5432 "$pg_image" >/dev/null
for _ in $(seq 1 60); do
  docker exec "$database_container" pg_isready -U postgres -d genesis >/dev/null 2>&1 && break
  sleep 1
done
docker exec "$database_container" pg_isready -U postgres -d genesis >/dev/null 2>&1 || fail "PostgreSQL did not become ready."
# The server restarts once after its first start-up script; wait until a second check holds too.
sleep 2
docker exec "$database_container" pg_isready -U postgres -d genesis >/dev/null 2>&1 || fail "PostgreSQL did not stay ready."
db_port="$(docker port "$database_container" 5432/tcp | head -n 1 | sed 's/.*://')"

# An init file of this run: the fictional demo institution with run-specific addresses, so a run never meets the account of an earlier one.
account="smoke-sg-$run@ura.example"
sed -e "s/\"admin@ura.example\"/\"smoke-admin-$run@ura.example\"/" -e "s/\"secretariat@ura.example\"/\"$account\"/" deploy/init/development.json >"$scratch/init.json"

migrator() {
  # The connection travels in the environment, not in the arguments, so it is not in the process list.
  GENESIS_DB_CONNECTION="$1" \
    GENESIS_MIGRATOR_PASSWORD="$migrator_password" GENESIS_API_PASSWORD="$api_password" GENESIS_WORKER_PASSWORD="$worker_password" \
    dotnet run --project src/Genesis.Migrator -c Release --no-launch-profile -- "${@:2}"
}
echo "Migrating and initialising the database..."
migrator "Host=127.0.0.1;Port=$db_port;Database=genesis;Username=postgres;Password=$superuser_password" bootstrap
migrator "Host=127.0.0.1;Port=$db_port;Database=genesis;Username=genesis_migrator;Password=$migrator_password" migrate
migrator "Host=127.0.0.1;Port=$db_port;Database=genesis;Username=genesis_migrator;Password=$migrator_password" init --file "$scratch/init.json"

echo "Starting the API container..."
cat >"$scratch/api.env" <<ENV
ASPNETCORE_ENVIRONMENT=Development
ConnectionStrings__genesis=Host=$database_container;Port=5432;Database=genesis;Username=genesis_api;Password=$api_password
Auth__Issuer=http://127.0.0.1:54321/auth/v1
Auth__JwksUrl=http://host.docker.internal:54321/auth/v1/.well-known/jwks.json
Auth__Audience=authenticated
Auth__HookSecret=$hook_secret
Cors__AllowedOrigins__0=http://localhost:3000
ENV
docker run -d --name "$api_container" --network "$network" --add-host=host.docker.internal:host-gateway \
  --env-file "$scratch/api.env" -p "$bind:$api_port:8080" "$image" >/dev/null

ready=""
for _ in $(seq 1 60); do
  if [ "$(curl -s -o /dev/null -w '%{http_code}' "http://127.0.0.1:$api_port/health/ready" || true)" = "200" ]; then
    ready="yes"
    break
  fi
  sleep 1
done
if [ -z "$ready" ]; then
  docker logs --tail 40 "$api_container" >&2 || true
  fail "the API container was not ready within 60 s."
fi

echo "Running the smoke test as $account..."
status=0
GENESIS_SUPABASE_LOCAL=1 \
  GENESIS_API_CONTAINER_URL="http://127.0.0.1:$api_port" \
  GENESIS_SMOKE_ACCOUNT_EMAIL="$account" \
  dotnet test --project tests/Genesis.Auth.Tests -c Release --filter-class "*SRS_INT_SW_09_ContainerTemplateSmoke*" || status=$?
if [ "$status" -ne 0 ]; then
  docker logs --tail 40 "$api_container" >&2 || true
fi
exit "$status"
