#!/usr/bin/env bash
# Regression test of deploy/supabase/configure-auth.sh: runs it in a throwaway copy with curl replaced by a shim that
# records every request and answers from canned files, so nothing reaches the Management API. Real jq is used.
# Needs bash, jq and coreutils only.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

# $tmp/repo is a stand-in private repository (it has .planning); $tmp/repo/pub is the public checkout.
repo="$tmp/repo"
pub="$repo/pub"
mkdir -p "$repo/.planning" "$pub/deploy/supabase" "$pub/supabase/templates" "$tmp/bin" "$tmp/log" "$tmp/backups"
cp "$here/deploy/supabase/configure-auth.sh" "$here/deploy/supabase/auth-config.template.json" "$pub/deploy/supabase/"
cp "$here"/supabase/templates/*.html "$pub/supabase/templates/"

token="tok_$(openssl rand -hex 12)"
smtp_key="smtp_$(openssl rand -hex 12)"
hook_secret="v1,whsec_$(openssl rand -base64 24)"
cat > "$repo/.env.local" <<ENV
# a comment
SUPABASE_ACCESS_TOKEN = $token
SUPABASE_URL="https://abcdefghijklmnopqrst.supabase.co"
DOMAIN_NAME=genesis-schedule.app
RESEND_SMTP_KEY=$smtp_key
RESEND_FROM=no-reply@genesis-schedule.app
GENESIS_AUTH_HOOK_SECRET_STAGING=$hook_secret
ENV

# The shim logs the method, URL and arguments; the --config file and the request body are copied aside, because the
# token and the secrets must be in those files and nowhere in the arguments.
cat > "$tmp/bin/curl" <<'SHIM'
#!/usr/bin/env bash
log="$STUB_LOG"
method=GET out="" cfg="" body="" url=""
args=("$@")
for ((i = 0; i < ${#args[@]}; i++)); do
  case "${args[$i]}" in
    -X) method="${args[$((i + 1))]}" ;;
    -o) out="${args[$((i + 1))]}" ;;
    --config) cfg="${args[$((i + 1))]}" ;;
    --data-binary) body="${args[$((i + 1))]#@}" ;;
    http*) url="${args[$i]}" ;;
  esac
done
n=$(($(cat "$log/count" 2>/dev/null || echo 0) + 1))
echo "$n" > "$log/count"
printf '%s %s\n' "$method" "$url" >> "$log/requests.log"
printf '%s\n' "$*" >> "$log/argv.log"
[ -z "$cfg" ] || cat "$cfg" >> "$log/config-files.log"
[ -z "$body" ] || cp "$body" "$log/body-$method-$n.json"
# STUB_STATUS answers every request; STUB_PATCH_STATUS only the PATCHes (the GET then succeeds); STUB_GET_FAILS makes
# that many first GETs answer 503, as a transient error would; STUB_PATCH_FAIL_AFTER lets that many PATCHes pass and
# fails the next ones with 400.
if [ "$method" = GET ]; then
  gets=$(($(cat "$log/gets" 2>/dev/null || echo 0) + 1))
  echo "$gets" > "$log/gets"
  if [ "$gets" -le "${STUB_GET_FAILS:-0}" ]; then echo '{"message":"busy"}' > "$out"; printf '503'; exit 0; fi
  cp "$STUB_GET" "$out"
  printf '%s' "${STUB_STATUS:-200}"
else
  patches=$(($(cat "$log/patches" 2>/dev/null || echo 0) + 1))
  echo "$patches" > "$log/patches"
  echo '{"message":"bad"}' > "$out"
  if [ -n "${STUB_PATCH_FAIL_AFTER:-}" ] && [ "$patches" -gt "$STUB_PATCH_FAIL_AFTER" ]; then printf '400'; exit 0; fi
  printf '%s' "${STUB_PATCH_STATUS:-${STUB_STATUS:-200}}"
fi
SHIM
chmod +x "$tmp/bin/curl"

fail() { echo "FAIL: $*" >&2; exit 1; }
reset_log() { rm -rf "$tmp/log"; mkdir -p "$tmp/log"; }
run() {
  CHECK_ATTEMPTS=1 PATH="$tmp/bin:$PATH" STUB_LOG="$tmp/log" STUB_GET="${STUB_GET:-$tmp/current.json}" \
    bash "$pub/deploy/supabase/configure-auth.sh" --env-local "$repo/.env.local" --backup-dir "$tmp/backups" "$@"
}

cat > "$tmp/current.json" <<'JSON'
{"site_url":"http://localhost:3000","uri_allow_list":"","mailer_autoconfirm":false,"mailer_allow_unverified_email_sign_ins":false,
 "sms_autoconfirm":false,"external_anonymous_users_enabled":false,"password_min_length":6,"mfa_totp_enroll_enabled":true,
 "mailer_otp_length":8,"smtp_host":null,"smtp_pass":null,"hook_before_user_created_enabled":false,
 "hook_before_user_created_uri":null,"hook_before_user_created_secrets":null,"external_google_enabled":false,
 "mailer_templates_recovery_content":"old","password_hibp_enabled":false}
JSON

# 1. The token is missing: exit 2 with the signal message, and no request was made.
mkdir -p "$tmp/empty"
: > "$tmp/empty/.env.local"
set +e
out="$(PATH="$tmp/bin:$PATH" STUB_LOG="$tmp/log" STUB_GET="$tmp/current.json" bash "$pub/deploy/supabase/configure-auth.sh" --env-local "$tmp/empty/.env.local" --backup-dir "$tmp/backups" 2>&1)"
code=$?
set -e
[ "$code" = 2 ] || fail "missing token exited $code, expected 2"
[[ "$out" == *"SUPABASE_ACCESS_TOKEN missing in .env.local"* ]] || fail "missing-token message not shown: $out"
[ ! -f "$tmp/log/requests.log" ] || fail "a request was made without a token"

# 2. Default mode: GET, then PATCH; the backup is private and outside both repositories.
reset_log
out="$(run)"
[ "$(sed -n 1p "$tmp/log/requests.log" | cut -d' ' -f1)" = GET ] || fail "the first request is not a GET"
[ "$(sed -n 2p "$tmp/log/requests.log" | cut -d' ' -f1)" = PATCH ] || fail "the second request is not a PATCH"
[ "$(wc -l < "$tmp/log/requests.log" | tr -d ' ')" = 2 ] || fail "unexpected number of requests"
grep -q 'https://api.supabase.com/v1/projects/abcdefghijklmnopqrst/config/auth' "$tmp/log/requests.log" || fail "wrong endpoint"
backup="$(ls "$tmp/backups"/auth-config-*.json)"
perm="$(stat -c '%a' "$backup" 2>/dev/null || stat -f '%Lp' "$backup")"
[ "$perm" = 600 ] || fail "backup mode is $perm, expected 600"
cmp -s "$backup" "$tmp/current.json" || fail "the backup is not the GET response"
patch="$(ls "$tmp/log"/body-PATCH-*.json)"
jq -e '.mailer_autoconfirm == false and .mailer_allow_unverified_email_sign_ins == false and .sms_autoconfirm == false
  and .password_min_length == 12 and .mailer_otp_length == 6 and .smtp_max_frequency == 60
  and .mfa_totp_enroll_enabled == true and .external_anonymous_users_enabled == false' "$patch" > /dev/null \
  || fail "the PATCH body misses a managed setting"
jq -e '.site_url == "https://genesis-schedule.app"
  and (.uri_allow_list | split(",") | sort) == (["https://genesis-schedule.app/**","https://www.genesis-schedule.app/**","https://genesis-2-0-chi.vercel.app/**"] | sort)' "$patch" > /dev/null \
  || fail "site_url or the redirect list is wrong"
jq -e '.hook_before_user_created_enabled == true
  and .hook_before_user_created_uri == "https://api.genesis-schedule.app/api/v1/auth/hooks/before-user-created"
  and .hook_before_user_created_secrets == "'"$hook_secret"'"' "$patch" > /dev/null || fail "the hook fields are wrong"
jq -e '.smtp_host == "smtp.resend.com" and .smtp_port == "465" and .smtp_user == "resend" and .smtp_pass == "'"$smtp_key"'"
  and .smtp_admin_email == "no-reply@genesis-schedule.app" and .smtp_sender_name == "GENESIS" and .rate_limit_email_sent >= 30' "$patch" > /dev/null \
  || fail "the SMTP fields are wrong"
jq -e --rawfile html "$pub/supabase/templates/recovery.html" '.mailer_templates_recovery_content == $html' "$patch" > /dev/null \
  || fail "the recovery template was not sent inline"
for k in password_hibp_enabled sessions_timebox sessions_inactivity_timeout sessions_single_per_user; do
  jq -e --arg k "$k" 'has($k) | not' "$patch" > /dev/null || fail "$k is a Pro setting and was sent"
done
# Nothing outside the managed keys.
jq -e 'has("external_google_enabled") | not' "$patch" > /dev/null || fail "an unmanaged key was sent"

# The token and secrets never travel on a command line, and they do reach curl through its config file.
for secret in "$token" "$smtp_key" "$hook_secret"; do
  if grep -qF -- "$secret" "$tmp/log/argv.log"; then fail "a secret appeared in curl arguments"; fi
  if [[ "$out" == *"$secret"* ]]; then fail "a secret was printed"; fi
done
grep -qF -- "$token" "$tmp/log/config-files.log" || fail "the token did not go through the curl config file"
if grep -qF -- 'Bearer' "$tmp/log/argv.log"; then fail "an Authorization header is on the command line"; fi

# 3. --without-hook leaves the hook keys out.
reset_log
run --without-hook > /dev/null
patch="$(ls "$tmp/log"/body-PATCH-*.json)"
jq -e 'keys | map(select(startswith("hook_"))) | length == 0' "$patch" > /dev/null || fail "--without-hook still sent hook keys"

# 4. A backup directory inside a repository is refused, and nothing is patched.
for bad in "$pub/backups" "$repo/backups"; do
  reset_log
  set +e
  PATH="$tmp/bin:$PATH" STUB_LOG="$tmp/log" STUB_GET="$tmp/current.json" \
    bash "$pub/deploy/supabase/configure-auth.sh" --env-local "$repo/.env.local" --backup-dir "$bad" > /dev/null 2>&1
  code=$?
  set -e
  [ "$code" != 0 ] || fail "a backup directory inside a repository was accepted: $bad"
  if grep -q '^PATCH' "$tmp/log/requests.log"; then fail "PATCH ran although the backup was refused"; fi
  [ -z "$(ls "$bad" 2>/dev/null)" ] || fail "a backup file was written inside a repository"
done

# 5. A failing PATCH exits non-zero and names the way back: the backup was written before the PATCH and the message
# points at it.
reset_log
mkdir -p "$tmp/backups-failed"
set +e
out="$(STUB_PATCH_STATUS=400 run --backup-dir "$tmp/backups-failed" 2>&1)"
code=$?
set -e
[ "$code" != 0 ] || fail "a failed PATCH exited 0"
grep -q '^PATCH' "$tmp/log/requests.log" || fail "no PATCH was attempted"
failed_backup="$(ls "$tmp/backups-failed"/auth-config-*.json 2>/dev/null || true)"
[ -n "$failed_backup" ] || fail "no backup was written before the failed PATCH"
[[ "$out" == *"--restore "*"/$(basename "$failed_backup")"* ]] || fail "the failed PATCH does not name the backup: $out"

# 6. --dry-run changes nothing and prints no secret.
reset_log
out="$(run --dry-run)"
if grep -q '^PATCH' "$tmp/log/requests.log"; then fail "--dry-run sent a PATCH"; fi
for secret in "$token" "$smtp_key" "$hook_secret"; do
  [[ "$out" != *"$secret"* ]] || fail "--dry-run printed a secret"
done
[[ "$out" == *"smtp_pass: <redacted>"* ]] || fail "--dry-run does not mark the SMTP password as redacted"

# 7. --restore sends back only managed keys from the backup, never a null secret; with custom SMTP off in the backup the
# SMTP keys go in a second PATCH as nulls and mail templates are not sent.
reset_log
run --restore "$backup" > /dev/null
[ "$(wc -l < "$tmp/log/requests.log" | tr -d ' ')" = 2 ] || fail "--restore should make two PATCH requests"
patches=("$tmp/log"/body-PATCH-*.json)
main="${patches[0]}"
smtp="${patches[1]}"
jq -e '.site_url == "http://localhost:3000" and .password_min_length == 6 and .mailer_otp_length == 8' "$main" > /dev/null \
  || fail "--restore did not send the saved values"
jq -e 'has("external_google_enabled") or has("password_hibp_enabled") or has("smtp_pass") or has("hook_before_user_created_secrets") | not' "$main" > /dev/null \
  || fail "--restore sent a key that is not managed or a null secret"
jq -e 'keys | map(select(startswith("mailer_templates_") or startswith("smtp_"))) | length == 0' "$main" > /dev/null \
  || fail "--restore sent SMTP or template keys in the main PATCH"
jq -e '.smtp_host == null and .smtp_pass == null and (has("rate_limit_email_sent") | not)' "$smtp" > /dev/null \
  || fail "--restore did not switch custom SMTP off in its second PATCH"

# 7b. --restore never sends back a secret the GET answered as a digest, and keeps SMTP as it is when it was on; a
# failing second PATCH names what the first one already restored.
# The GET answers each secret as a 64-hex digest, as the hosted project does.
jq --arg pass_digest "$(openssl rand -hex 32)" --arg hook_digest "$(openssl rand -hex 32)" \
  '. + {smtp_host:"smtp.resend.com", smtp_port:"465", smtp_user:"resend", smtp_admin_email:"no-reply@genesis-schedule.app",
  smtp_sender_name:"GENESIS", rate_limit_email_sent:30, smtp_pass:$pass_digest, hook_before_user_created_secrets:$hook_digest}' \
  "$tmp/current.json" > "$tmp/masked.json"
reset_log
run --restore "$tmp/masked.json" > /dev/null
for body in "$tmp/log"/body-PATCH-*.json; do
  jq -e 'has("smtp_pass") or has("hook_before_user_created_secrets") | not' "$body" > /dev/null \
    || fail "--restore sent back a secret digest as the secret"
done
jq -e '.smtp_host == "smtp.resend.com"' "$(ls "$tmp/log"/body-PATCH-*.json | tail -1)" > /dev/null || fail "--restore did not keep SMTP on"
jq '. + {hook_before_user_created_secrets:"'"$hook_secret"'"}' "$tmp/masked.json" > "$tmp/real-secret.json"
reset_log
run --restore "$tmp/real-secret.json" > /dev/null
jq -e '.hook_before_user_created_secrets == "'"$hook_secret"'"' "$(ls "$tmp/log"/body-PATCH-*.json | head -1)" > /dev/null \
  || fail "--restore dropped a real hook secret"
reset_log
set +e
out="$(STUB_PATCH_FAIL_AFTER=1 run --restore "$tmp/masked.json" 2>&1)"
code=$?
set -e
[ "$code" != 0 ] || fail "a failed second restore PATCH exited 0"
[[ "$out" == *"already restored: "*"site_url"* ]] || fail "a failed second restore PATCH does not name what was restored: $out"

# 8. --check passes on a good config and fails on each weakened invariant.
good="$tmp/good.json"
jq '. + {mailer_autoconfirm:false, password_min_length:12, mailer_otp_length:6, site_url:"https://genesis-schedule.app",
  smtp_host:"smtp.resend.com", hook_before_user_created_enabled:true, mailer_secure_email_change_enabled:true,
  external_email_enabled:true, external_phone_enabled:false, security_manual_linking_enabled:false, saml_enabled:false,
  security_update_password_require_reauthentication:true,
  hook_before_user_created_uri:"https://api.genesis-schedule.app/api/v1/auth/hooks/before-user-created"}' "$tmp/current.json" > "$good"
STUB_GET="$good" run --check > /dev/null || fail "--check failed on a good config"
for weakened in '.mailer_autoconfirm = true' '.mailer_secure_email_change_enabled = false' '.external_phone_enabled = true' \
  '.external_google_enabled = true' '.external_anonymous_users_enabled = true' '.saml_enabled = true' \
  '.security_manual_linking_enabled = true' '.security_update_password_require_reauthentication = false' \
  '.external_email_enabled = false'; do
  jq "$weakened" "$good" > "$tmp/bad.json"
  set +e
  STUB_GET="$tmp/bad.json" run --check > /dev/null 2>&1
  code=$?
  set -e
  [ "$code" = 1 ] || fail "--check exited $code on $weakened, expected 1"
done

# 8b. A transient error of the first GET fails that attempt only; the next attempt is judged.
reset_log
CHECK_ATTEMPTS=2 CHECK_INTERVAL=0 STUB_GET_FAILS=1 STUB_GET="$good" PATH="$tmp/bin:$PATH" STUB_LOG="$tmp/log" \
  bash "$pub/deploy/supabase/configure-auth.sh" --env-local "$repo/.env.local" --check > /dev/null \
  || fail "--check gave up on a transient error instead of retrying"
[ "$(grep -c '^GET' "$tmp/log/requests.log")" = 2 ] || fail "--check did not retry the GET"

# 8c. Values reach jq as arguments, so a quote in the web address cannot break or change a check.
jq '.site_url = "https://a\"b.example" | .hook_before_user_created_uri = "https://api.a\"b.example/api/v1/auth/hooks/before-user-created"' \
  "$good" > "$tmp/quoted.json"
STAGING_WEB_URL='https://a"b.example' STUB_GET="$tmp/quoted.json" run --check > /dev/null \
  || fail "--check broke on a quote in the web address"
jq '.hook_before_user_created_enabled = false' "$good" > "$tmp/nohook.json"
set +e
STUB_GET="$tmp/nohook.json" run --check > /dev/null 2>&1
code=$?
set -e
[ "$code" = 1 ] || fail "--check passed with the hook disabled"
STUB_GET="$tmp/nohook.json" run --check --without-hook > /dev/null || fail "--check --without-hook failed with the hook disabled"

# 9. The subjects match the local reference; no Pro setting in the template; no CLI login.
for subject in "Cod de confirmare GENESIS" "Cod de autentificare GENESIS" "Resetare parolă GENESIS" \
  "Cod de schimbare a adresei GENESIS" "Invitație GENESIS" "Cod de confirmare a identității GENESIS"; do
  grep -qF "\"subject\": \"$subject\"" "$here/supabase/config.jsonc" || fail "subject not in supabase/config.jsonc: $subject"
  grep -qF "\"$subject\"" "$here/deploy/supabase/auth-config.template.json" || fail "subject not in the template: $subject"
done
if grep -nE 'password_hibp_enabled|sessions_timebox|sessions_inactivity|sessions_single' "$here/deploy/supabase/auth-config.template.json"; then
  fail "a Pro setting is in the template"
fi
if grep -n 'supabase login' "$here/deploy/supabase/configure-auth.sh"; then fail "the script uses supabase login"; fi

# 10. Every e-mail the provider can send carries a code, never a link, locally and on the hosted project; a password
# change needs reauthentication on both.
for template in "$here"/supabase/templates/*.html; do
  grep -q '{{ .Token }}' "$template" || fail "$(basename "$template") carries no code"
  if grep -qE 'ConfirmationURL|TokenHash|RedirectTo' "$template"; then fail "$(basename "$template") carries a link"; fi
done
for kind in confirmation magic_link recovery email_change invite reauthentication; do
  grep -q "\"content_path\": \"./supabase/templates/$kind.html\"" "$here/supabase/config.jsonc" || fail "$kind template not in supabase/config.jsonc"
  jq -e --arg k "mailer_templates_${kind}_content" --arg f "$kind.html" '.templates[$k] == $f' \
    "$here/deploy/supabase/auth-config.template.json" > /dev/null || fail "$kind template not in the hosted template"
done
grep -q '"secure_password_change": true' "$here/supabase/config.jsonc" || fail "secure_password_change is not on locally"
jq -e '.core.security_update_password_require_reauthentication == true' "$here/deploy/supabase/auth-config.template.json" > /dev/null \
  || fail "the hosted template does not require reauthentication for a password change"

echo "configure-auth: ok"
