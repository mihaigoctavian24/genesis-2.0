#!/usr/bin/env bash
# Shares the sign-up hook secret between the local Supabase stack and the Aspire AppHost, so the identity provider's
# signed call to the API verifies.
#
# Usage: bash scripts/local/setup-auth-secrets.sh [--check]
#
# Without arguments: if supabase/.env has no GENESIS_AUTH_HOOK_SECRET, a new value (v1,whsec_<base64>) is generated
# into it (mode 600); then the same value is stored as the AppHost user secret Parameters:auth-hook-secret. Safe to run
# again: an existing value is kept and only copied.
# It also stores the stack's publishable key (public by design) as Parameters:supabase-publishable-key for the web
# application when the stack is running (`supabase status`); set GENESIS_SECRETS_SKIP_PUBLISHABLE_KEY=1 to skip that.
# With --check: exits 0 when both places hold the same value, 1 otherwise. Nothing is written.
#
# The value is never printed. supabase/.env is git-ignored; restart the stack (supabase stop && supabase start) after the
# first run so it reads the value. Set GENESIS_SECRETS_DOTNET to use another dotnet executable (tests).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
env_file="$root/supabase/.env"
app_host="src/Genesis.AppHost"
key="Parameters:auth-hook-secret"
dotnet_cmd="${GENESIS_SECRETS_DOTNET:-dotnet}"
name="GENESIS_AUTH_HOOK_SECRET"

mode="apply"
case "${1:-}" in
  "") ;;
  --check) mode="check" ;;
  *) echo "usage: $0 [--check]" >&2; exit 2 ;;
esac

# The value with surrounding quotes removed, as the Supabase CLI reads it (KEY="v" and KEY='v' mean v).
read_env_value() {
  [ -f "$env_file" ] || return 0
  awk -v k="$name" '
    index($0, k "=") == 1 {
      v = substr($0, length(k) + 2); sub(/[ \t\r]+$/, "", v)
      if (v ~ /^".*"$/ || v ~ /^\x27.*\x27$/) v = substr(v, 2, length(v) - 2)
      print v; exit
    }' "$env_file"
}

read_user_secret() {
  # `dotnet user-secrets list` prints "key = value"; keep the value only.
  (cd "$root" && "$dotnet_cmd" user-secrets list --project "$app_host" 2>/dev/null) \
    | grep -E "^${key} = " | head -1 | sed -E "s/^${key} = //" || true
}

if [ "$mode" = "check" ]; then
  file_value="$(read_env_value)"
  secret_value="$(read_user_secret)"
  if [ -z "$file_value" ] || [ -z "$secret_value" ]; then
    echo "missing: the hook secret is not set in both supabase/.env and the AppHost user secrets" >&2
    exit 1
  fi
  if [ "$file_value" != "$secret_value" ]; then
    echo "mismatch: supabase/.env and the AppHost user secret hold different hook secrets" >&2
    exit 1
  fi
  echo "ok: the hook secret is the same in supabase/.env and the AppHost user secrets"
  exit 0
fi

value="$(read_env_value)"
if [ -z "$value" ]; then
  value="v1,whsec_$(openssl rand -base64 32)"
  umask 077
  touch "$env_file"
  chmod 600 "$env_file"
  # Replace an empty entry or append; never echo the value.
  grep -vE "^${name}=" "$env_file" > "$env_file.tmp" || true
  printf '%s=%s\n' "$name" "$value" >> "$env_file.tmp"
  mv "$env_file.tmp" "$env_file"
  chmod 600 "$env_file"
  echo "generated a new hook secret into supabase/.env (restart the Supabase stack to load it)"
else
  chmod 600 "$env_file"
fi

# The value reaches dotnet through stdin as JSON built by jq (escaped, never spliced into the text), never through argv.
(cd "$root" && SECRET_VALUE="$value" jq -cn --arg k "$key" '{($k): $ENV.SECRET_VALUE}' | "$dotnet_cmd" user-secrets set --project "$app_host" >/dev/null)
echo "stored the AppHost user secret $key"

if [ "${GENESIS_SECRETS_SKIP_PUBLISHABLE_KEY:-0}" != "1" ] && command -v supabase >/dev/null 2>&1; then
  publishable="$(cd "$root" && supabase status -o env 2>/dev/null | sed -n 's/^PUBLISHABLE_KEY="\(.*\)"$/\1/p' | head -1 || true)"
  if [ -n "$publishable" ]; then
    (cd "$root" && jq -cn --arg v "$publishable" '{"Parameters:supabase-publishable-key": $v}' | "$dotnet_cmd" user-secrets set --project "$app_host" >/dev/null)
    echo "stored the AppHost user secret Parameters:supabase-publishable-key"
  else
    echo "the Supabase stack is not running: run it, then run this script again to store the publishable key" >&2
  fi
fi
