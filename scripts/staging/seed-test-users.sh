#!/usr/bin/env bash
# Creates fictional, already confirmed test accounts on the hosted Supabase project through the Auth admin API.
#
# Usage: seed-test-users.sh [--env-local <file>]
#
# Local use only: refuses to run when CI is set. The Supabase secret key is read from .env.local (parsed, never
# sourced), sent to curl through a file made under umask 077 and never printed or put on a command line. The generated
# passwords are appended to .env.local as STAGING_TEST_<ROLE>_EMAIL / STAGING_TEST_<ROLE>_PASSWORD and appear nowhere
# else. Accounts that already exist are skipped. Users created through the admin API do not pass the
# before-user-created hook, which is fine for seeding: the addresses are fictional demo domains.
set -euo pipefail

if [ -n "${CI:-}" ]; then
  echo "seed-test-users: refusing to run in CI; the Supabase secret key never leaves the local machine" >&2
  exit 3
fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
env_local="$here/../../../.env.local"

while [ "$#" -gt 0 ]; do
  case "$1" in
    --env-local) env_local="${2:?--env-local needs a file}"; shift 2 ;;
    -h|--help) sed -n '2,11p' "${BASH_SOURCE[0]}"; exit 0 ;;
    *) echo "seed-test-users: unknown option: $1" >&2; exit 2 ;;
  esac
done

umask 077
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

env_get() {
  [ -f "$env_local" ] || return 0
  awk -v k="$1" '
    { line = $0; sub(/^[ \t]*export[ \t]+/, "", line) }
    line ~ /^[ \t]*#/ { next }
    {
      i = index(line, "="); if (i == 0) next
      key = substr(line, 1, i - 1); gsub(/^[ \t]+|[ \t]+$/, "", key)
      if (key != k) next
      v = substr(line, i + 1); gsub(/^[ \t]+|[ \t\r]+$/, "", v)
      if (v ~ /^".*"$/ || v ~ /^\x27.*\x27$/) v = substr(v, 2, length(v) - 2)
      print v; exit
    }' "$env_local"
}

supabase_url="$(env_get SUPABASE_URL)"
secret_key="$(env_get SUPABASE_SECRET_KEY)"
[ -n "$supabase_url" ] && [ -n "$secret_key" ] || { echo "seed-test-users: SUPABASE_URL and SUPABASE_SECRET_KEY must be set in .env.local" >&2; exit 2; }
supabase_url="${supabase_url%/}"

cfg="$work/curl.cfg"
printf 'header = "apikey: %s"\nheader = "Content-Type: application/json"\n' "$secret_key" > "$cfg"

# role-key <TAB> address; the first two are the invitations of the init data, the rest cover the other personas.
accounts=$'ADMIN\tadmin@ura.example
SECRETARIAT\tsecretariat@ura.example
SF_A\tsf.a@ura.example
SF_B\tsf.b@ura.example
DEAN_A\tdecanat.a@ura.example
TEACHER_A\tprof.a@ura.example
STUDENT_A\tstudent.a@stud.ura.example'

# 20 random characters plus fixed lower, upper and digit characters so that the 12-character policy always holds.
new_password() { printf '%sxQ7' "$(openssl rand -base64 24 | tr -d '/+=\n' | cut -c1-20)"; }

# The new lines are appended; a last line without its newline (a value pasted at the end) would be glued to the first
# appended key, breaking that secret and losing the generated password, so the newline is added first.
if [ -s "$env_local" ] && [ -n "$(tail -c1 "$env_local")" ]; then
  printf '\n' >> "$env_local"
fi

created=0
skipped=0
while IFS=$'\t' read -r role email; do
  [ -n "$role" ] || continue
  password="$(new_password)"
  jq -n --arg email "$email" --arg password "$password" \
    '{email: $email, password: $password, email_confirm: true}' > "$work/body.json"
  status="$(curl -sS --config "$cfg" -X POST --data-binary @"$work/body.json" -o "$work/response.json" -w '%{http_code}' \
    "$supabase_url/auth/v1/admin/users")" || { echo "seed-test-users: the Auth API could not be reached" >&2; exit 1; }
  case "$status" in
    200|201)
      {
        printf 'STAGING_TEST_%s_EMAIL=%s\n' "$role" "$email"
        printf 'STAGING_TEST_%s_PASSWORD=%s\n' "$role" "$password"
      } >> "$env_local"
      echo "created $email"
      created=$((created + 1))
      ;;
    422|409)
      if jq -e '(.error_code // .code // "") == "email_exists" or ((.msg // .message // "") | test("already"; "i"))' "$work/response.json" > /dev/null; then
        echo "exists  $email (skipped)"
        skipped=$((skipped + 1))
      else
        echo "seed-test-users: $email refused with $status: $(jq -r '.msg // .message // empty' "$work/response.json")" >&2
        exit 1
      fi
      ;;
    *)
      echo "seed-test-users: $email answered $status: $(jq -r '.msg // .message // empty' "$work/response.json" 2>/dev/null)" >&2
      exit 1
      ;;
  esac
done <<<"$accounts"

echo "done: $created created, $skipped skipped"
