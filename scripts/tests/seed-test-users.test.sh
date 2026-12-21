#!/usr/bin/env bash
# Regression test of scripts/staging/seed-test-users.sh: runs it with curl replaced by a shim that records requests and
# answers from a list of "existing" addresses, so nothing reaches Supabase. Needs bash, jq and openssl only.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/bin" "$tmp/log"

secret_key="test_$(openssl rand -hex 12)"
cat > "$tmp/.env.local" <<ENV
SUPABASE_URL = https://abcdefghijklmnopqrst.supabase.co
SUPABASE_SECRET_KEY=$secret_key
ENV

cat > "$tmp/bin/curl" <<'SHIM'
#!/usr/bin/env bash
log="$STUB_LOG"
out="" body="" cfg=""
args=("$@")
for ((i = 0; i < ${#args[@]}; i++)); do
  case "${args[$i]}" in
    -o) out="${args[$((i + 1))]}" ;;
    --config) cfg="${args[$((i + 1))]}" ;;
    --data-binary) body="${args[$((i + 1))]#@}" ;;
  esac
done
printf '%s\n' "$*" >> "$log/argv.log"
[ -z "$cfg" ] || cat "$cfg" >> "$log/config-files.log"
email="$(jq -r .email "$body")"
printf '%s\n' "$email" >> "$log/emails.log"
if grep -qxF "$email" "$STUB_EXISTING" 2>/dev/null; then
  echo '{"code":422,"error_code":"email_exists","msg":"A user with this email address has already been registered"}' > "$out"
  printf '422'
else
  echo '{"id":"00000000-0000-0000-0000-000000000000"}' > "$out"
  printf '200'
fi
SHIM
chmod +x "$tmp/bin/curl"

fail() { echo "FAIL: $*" >&2; exit 1; }
run() { env -u CI PATH="$tmp/bin:$PATH" STUB_LOG="$tmp/log" STUB_EXISTING="$tmp/existing" bash "$here/scripts/staging/seed-test-users.sh" --env-local "$tmp/.env.local"; }
: > "$tmp/existing"

# 1. CI set: exit 3, no request.
set +e
env CI=true PATH="$tmp/bin:$PATH" STUB_LOG="$tmp/log" STUB_EXISTING="$tmp/existing" \
  bash "$here/scripts/staging/seed-test-users.sh" --env-local "$tmp/.env.local" > /dev/null 2>&1
code=$?
set -e
[ "$code" = 3 ] || fail "CI=true exited $code, expected 3"
[ ! -f "$tmp/log/argv.log" ] || fail "curl was called although CI is set"

# 2. A normal run creates every account, on fictional domains only, and keeps the key off the command line.
out="$(run)"
[ "$(wc -l < "$tmp/log/emails.log" | tr -d ' ')" -ge 7 ] || fail "fewer than 7 accounts were requested"
while read -r email; do
  [[ "$email" == *@ura.example || "$email" == *@stud.ura.example ]] || fail "not a fictional demo address: $email"
done < "$tmp/log/emails.log"
for want in admin@ura.example secretariat@ura.example sf.a@ura.example sf.b@ura.example decanat.a@ura.example prof.a@ura.example student.a@stud.ura.example; do
  grep -qxF "$want" "$tmp/log/emails.log" || fail "missing account $want"
done
if grep -qF -- "$secret_key" "$tmp/log/argv.log"; then fail "the secret key is on a curl command line"; fi
grep -qF -- "$secret_key" "$tmp/log/config-files.log" || fail "the secret key did not go through the curl config file"
[[ "$out" != *"$secret_key"* ]] || fail "the secret key was printed"
grep -q '^STAGING_TEST_ADMIN_EMAIL=admin@ura.example$' "$tmp/.env.local" || fail "the admin address was not recorded"
password="$(grep '^STAGING_TEST_ADMIN_PASSWORD=' "$tmp/.env.local" | cut -d= -f2-)"
[ "${#password}" -ge 12 ] || fail "the generated password is shorter than 12"
[[ "$password" =~ [a-z] && "$password" =~ [A-Z] && "$password" =~ [0-9] ]] || fail "the generated password misses a character class"
[[ "$out" != *"$password"* ]] || fail "a password was printed"
while read -r pw; do
  [[ "$out" != *"$pw"* ]] || fail "a password was printed"
done < <(grep '_PASSWORD=' "$tmp/.env.local" | cut -d= -f2-)

# 3. A second run: every account exists, none is duplicated in .env.local.
cp "$tmp/log/emails.log" "$tmp/existing"
before="$(wc -l < "$tmp/.env.local")"
out="$(run)"
[ "$(wc -l < "$tmp/.env.local")" = "$before" ] || fail "an existing user was recorded again"
[[ "$out" == *"0 created"* ]] || fail "an existing user was not skipped: $out"
[ "$(grep -c '^STAGING_TEST_ADMIN_EMAIL=' "$tmp/.env.local")" = 1 ] || fail "the admin account is duplicated in .env.local"

# 3b. A .env.local whose last line has no newline keeps that line intact; the new keys start on lines of their own.
printf 'SUPABASE_URL=https://abcdefghijklmnopqrst.supabase.co\nSUPABASE_SECRET_KEY=%s\nRESEND_FROM=no-reply@genesis-schedule.app' "$secret_key" \
  > "$tmp/.env.local"
: > "$tmp/existing"
run > /dev/null
grep -qx 'RESEND_FROM=no-reply@genesis-schedule.app' "$tmp/.env.local" || fail "the last line was glued to an appended key"
grep -q '^STAGING_TEST_ADMIN_EMAIL=admin@ura.example$' "$tmp/.env.local" || fail "the first appended key does not start a line"

# 4. The script holds the CI refusal and the workflows never mention the secret key.
grep -q 'CI' "$here/scripts/staging/seed-test-users.sh" || fail "no CI refusal in the script"
if grep -n 'SUPABASE_SECRET_KEY' "$here"/.github/workflows/*.yml; then fail "a workflow references SUPABASE_SECRET_KEY"; fi

echo "seed-test-users: ok"
