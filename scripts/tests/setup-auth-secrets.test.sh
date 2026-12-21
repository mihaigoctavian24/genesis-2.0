#!/usr/bin/env bash
# Regression test of scripts/local/setup-auth-secrets.sh: runs it in a throwaway copy with a stubbed dotnet and checks
# that the secret is generated once, kept on a second run, written with mode 600, handed to dotnet without appearing on
# the command line, and that --check notices a mismatch. Needs bash, jq and openssl only.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

mkdir -p "$work/scripts/local" "$work/supabase" "$work/src/Genesis.AppHost" "$work/store"
cp "$here/scripts/local/setup-auth-secrets.sh" "$work/scripts/local/"

# Stub: `user-secrets set` reads piped JSON and keeps the value; `user-secrets list` prints "key = value"; every
# argument vector is logged, so the test can prove the value never travelled on the command line.
cat > "$work/dotnet-stub" <<'STUB'
#!/usr/bin/env bash
store="$(dirname "$0")/store"
printf '%s\n' "$*" >> "$store/argv.log"
case "$2" in
  set)
    json="$(cat)"
    printf '%s' "$json" | sed -E 's/^\{"([^"]+)":"(.*)"\}$/\1 = \2/' > "$store/secrets.txt"
    ;;
  list)
    cat "$store/secrets.txt" 2>/dev/null || true
    ;;
esac
STUB
chmod +x "$work/dotnet-stub"

run() { GENESIS_SECRETS_SKIP_PUBLISHABLE_KEY=1 GENESIS_SECRETS_DOTNET="$work/dotnet-stub" bash "$work/scripts/local/setup-auth-secrets.sh" "$@"; }
fail() { echo "FAIL: $*" >&2; exit 1; }

env_file="$work/supabase/.env"

out="$(run)"
[ -f "$env_file" ] || fail "supabase/.env was not created"
first="$(grep -E '^GENESIS_AUTH_HOOK_SECRET=' "$env_file" | cut -d= -f2-)"
[[ "$first" == v1,whsec_* ]] || fail "the secret does not have the v1,whsec_ shape"
[ "${#first}" -ge 40 ] || fail "the secret is too short"
perm="$(stat -c '%a' "$env_file" 2>/dev/null || stat -f '%Lp' "$env_file")"
[ "$perm" = "600" ] || fail "supabase/.env mode is $perm, expected 600"
[[ "$out" != *"$first"* ]] || fail "the script printed the secret"

run >/dev/null
second="$(grep -E '^GENESIS_AUTH_HOOK_SECRET=' "$env_file" | cut -d= -f2-)"
[ "$first" = "$second" ] || fail "a second run changed the secret (not idempotent)"
[ "$(grep -c '^GENESIS_AUTH_HOOK_SECRET=' "$env_file")" = "1" ] || fail "the key is duplicated"

if grep -qF -- "$first" "$work/store/argv.log"; then fail "the secret appeared on a dotnet command line"; fi

run --check >/dev/null || fail "--check failed although both places hold the same value"

printf 'Parameters:auth-hook-secret = v1,whsec_other\n' > "$work/store/secrets.txt"
if run --check >/dev/null 2>&1; then fail "--check passed with different values"; fi

if run --bogus >/dev/null 2>&1; then fail "an unknown option was accepted"; fi

# A quoted value in supabase/.env means the value without its quotes, as the Supabase CLI reads it.
quoted="v1,whsec_$(openssl rand -base64 24)"
printf 'OTHER=1\nGENESIS_AUTH_HOOK_SECRET="%s"\n' "$quoted" > "$env_file"
run >/dev/null
[ "$(cat "$work/store/secrets.txt")" = "Parameters:auth-hook-secret = $quoted" ] || fail "the quotes reached the user secret"
run --check >/dev/null || fail "--check reported a mismatch for a quoted value"

echo "setup-auth-secrets: ok"
