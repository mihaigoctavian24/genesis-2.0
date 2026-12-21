#!/usr/bin/env bash
# Applies the Supabase Auth settings of the hosted (staging) project through the Management API, reversibly.
#
# Usage: configure-auth.sh [--env-local <file>] [--backup-dir <dir>] [--without-hook] [--dry-run]
#        configure-auth.sh --check [--without-hook]
#        configure-auth.sh --restore <backup-file>
#
#   (default)        saves the current hosted config (GET) to <backup-dir>, then PATCHes the managed keys
#   --dry-run        GETs the current config and prints what would change, secrets masked; writes nothing
#   --check          asserts the invariants on the hosted config (e-mail confirmation and secure e-mail change on, every
#                    external provider and the phone off, reauthentication for a password change, hook enabled, ...)
#   --restore <f>    PATCHes the managed keys back from a backup file taken by this script
#   --without-hook   leaves the before-user-created hook untouched (use until the API serving it is deployed)
#   --env-local      file holding SUPABASE_ACCESS_TOKEN, SUPABASE_URL, DOMAIN_NAME, RESEND_SMTP_KEY, RESEND_FROM and
#                    GENESIS_AUTH_HOOK_SECRET_STAGING (default: the .env.local of the private repo, next to public/)
#   --backup-dir     where backups go (default ~/.genesis-backups/supabase-auth); must lie outside every repository
#
# The access token and the other secrets are read only from the env file (parsed, never sourced), travel to curl
# through files made under umask 077 and removed on exit, and never appear on a command line or in the output.
# Supabase Pro keys (leaked-password protection, session timebox and inactivity timeout, single session per user) are
# not managed here (D-21). The Supabase CLI login is not used.
#
# Mapping of the local reference (supabase/config.jsonc) to the hosted keys is in auth-config.template.json:
# rate_limit.sign_in_sign_ups -> rate_limit_otp, rate_limit.token_verifications -> rate_limit_verify,
# rate_limit.token_refresh -> rate_limit_token_refresh, rate_limit.email_sent -> rate_limit_email_sent (needs custom SMTP).
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
template="$here/auth-config.template.json"
templates_dir="$root/supabase/templates"
api_base="${SUPABASE_MANAGEMENT_API:-https://api.supabase.com}"

env_local="$root/../.env.local"
backup_dir="$HOME/.genesis-backups/supabase-auth"
mode=apply
restore_file=""
with_hook=true
dry_run=false

die() { echo "configure-auth: $*" >&2; exit "${2:-1}"; }

while [ "$#" -gt 0 ]; do
  case "$1" in
    --env-local) env_local="${2:?--env-local needs a file}"; shift 2 ;;
    --backup-dir) backup_dir="${2:?--backup-dir needs a directory}"; shift 2 ;;
    --check) mode=check; shift ;;
    --restore) mode=restore; restore_file="${2:?--restore needs a backup file}"; shift 2 ;;
    --without-hook) with_hook=false; shift ;;
    --dry-run) dry_run=true; shift ;;
    -h|--help) sed -n '2,23p' "${BASH_SOURCE[0]}"; exit 0 ;;
    *) die "unknown option: $1" 2 ;;
  esac
done

umask 077
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# KEY = value, spaces around = tolerated, optional quotes; the file is parsed, never sourced.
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

token="$(env_get SUPABASE_ACCESS_TOKEN)"
[ -n "$token" ] || die "SUPABASE_ACCESS_TOKEN missing in .env.local" 2
supabase_url="$(env_get SUPABASE_URL)"
ref="${supabase_url#https://}"
ref="${ref%%.*}"
[[ "$ref" =~ ^[a-z0-9]{20}$ ]] || die "SUPABASE_URL in .env.local is not https://<project-ref>.supabase.co" 2

domain="${STAGING_DOMAIN:-$(env_get DOMAIN_NAME)}"
web_url="${STAGING_WEB_URL:-}"
[ -n "$web_url" ] || { [ -n "$domain" ] && web_url="https://$domain"; }
[ -n "$web_url" ] || die "no staging web address: set DOMAIN_NAME in .env.local or STAGING_WEB_URL" 2
web_url="${web_url%/}"
web_host="${web_url#https://}"
www_url="https://www.$web_host"
api_url="${STAGING_API_URL:-https://api.$web_host}"
api_url="${api_url%/}"

# Token and content type go to curl through a config file, so the token is not on any command line.
auth_cfg="$work/curl.cfg"
printf 'header = "Authorization: Bearer %s"\nheader = "Content-Type: application/json"\n' "$token" > "$auth_cfg"
config_url="$api_base/v1/projects/$ref/config/auth"

http_get() { # <output-file>; prints the HTTP status
  curl -sS --config "$auth_cfg" -X GET -o "$1" -w '%{http_code}' "$config_url"
}

http_patch() { # <body-file>; prints the HTTP status, the response goes to $work/patch-response.json
  curl -sS --config "$auth_cfg" -X PATCH --data-binary @"$1" -o "$work/patch-response.json" -w '%{http_code}' "$config_url"
}

fetch_current() { # <output-file>
  local status
  status="$(http_get "$1")" || die "the Management API could not be reached"
  [ "$status" = "200" ] || die "GET $config_url answered $status"
  jq -e 'type == "object"' "$1" > /dev/null || die "the Management API answered something that is not a config object"
}

# Every key this script may send, secrets included.
managed_keys() {
  jq -r '[.urls, .core, .limits, .subjects, .templates, .smtp, .hook] | map(keys[]) | .[]' "$template"
  printf '%s\n' smtp_pass smtp_admin_email hook_before_user_created_secrets
}

check_pro_keys_absent() {
  local k keys
  keys="$(managed_keys)"
  for k in password_hibp_enabled sessions_timebox sessions_inactivity_timeout sessions_single_per_user; do
    if grep -qx "$k" <<<"$keys"; then die "$k is a Pro setting and must not be managed" 3; fi
  done
}

build_body() { # writes $work/body.json
  local smtp_key smtp_from hook_secret
  check_pro_keys_absent
  smtp_key="$(env_get RESEND_SMTP_KEY)"
  smtp_from="$(env_get RESEND_FROM)"
  [ -n "$smtp_key" ] && [ -n "$smtp_from" ] || die "RESEND_SMTP_KEY and RESEND_FROM must be set in .env.local" 2
  hook_secret=""
  if [ "$with_hook" = true ]; then
    hook_secret="$(env_get GENESIS_AUTH_HOOK_SECRET_STAGING)"
    [[ "$hook_secret" == v1,whsec_* ]] || die "GENESIS_AUTH_HOOK_SECRET_STAGING missing in .env.local (or not v1,whsec_...)" 2
  fi

  local with_hook_flag=$with_hook
  # Secrets reach jq through its environment, not through its arguments.
  SMTP_PASS="$smtp_key" SMTP_FROM="$smtp_from" HOOK_SECRET="$hook_secret" jq -c \
    --arg web "$web_url" --arg www "$www_url" --arg api "$api_url" --argjson hook "$with_hook_flag" '
    def fill: if type == "string"
      then gsub("\\{\\{WEB_URL\\}\\}"; $web) | gsub("\\{\\{WWW_URL\\}\\}"; $www) | gsub("\\{\\{API_URL\\}\\}"; $api)
      else . end;
    (.urls + .core + .limits + .subjects + .smtp + (if $hook then .hook else {} end))
    | map_values(fill)
    | . + {smtp_pass: $ENV.SMTP_PASS, smtp_admin_email: $ENV.SMTP_FROM}
    | if $hook then . + {hook_before_user_created_secrets: $ENV.HOOK_SECRET} else . end
  ' "$template" > "$work/body-static.json"

  cp "$work/body-static.json" "$work/body.json"
  local key file
  while IFS=$'\t' read -r key file; do
    [ -f "$templates_dir/$file" ] || die "template file missing: supabase/templates/$file" 3
    jq -c --arg key "$key" --rawfile html "$templates_dir/$file" '. + {($key): $html}' "$work/body.json" > "$work/body.next"
    mv "$work/body.next" "$work/body.json"
  done < <(jq -r '.templates | to_entries[] | [.key, .value] | @tsv' "$template")
}

# Prints the keys whose value would change, secrets and template bodies masked.
show_diff() { # <current> <body>
  jq -r --slurpfile cur "$1" '
    $cur[0] as $c
    | to_entries[]
    | select($c[.key] != .value)
    | .key as $k
    | if ($k | test("^smtp_pass$|secrets$")) then "  \($k): <redacted>"
      elif ($k | test("templates_.*_content")) then "  \($k): \(($c[$k] // "") | length) chars -> \(.value | length) chars"
      else "  \($k): \($c[$k] | tojson) -> \(.value | tojson)" end
  ' "$2"
}

# A saved change reaches the read endpoint after a few seconds, so a failing check is repeated (6 times, 10 s apart;
# CHECK_ATTEMPTS and CHECK_INTERVAL change that) and only the last attempt is reported. Each attempt runs in a subshell,
# so a transient API error (die in fetch_current) fails that attempt only, not the whole check.
do_check() {
  local attempt attempts="${CHECK_ATTEMPTS:-6}" interval="${CHECK_INTERVAL:-10}"
  for ((attempt = 1; attempt <= attempts; attempt++)); do
    if (check_once) > "$work/check.out" 2>&1; then
      cat "$work/check.out"
      return 0
    fi
    [ "$attempt" -lt "$attempts" ] && sleep "$interval"
  done
  cat "$work/check.out"
  return 1
}

check_once() {
  local cur="$work/current.json" failed=0
  fetch_current "$cur"
  assert() { # <description> <jq-expression>; values reach jq as --arg, never inside the program text
    if jq -e --arg web "$web_url" --arg hook "$api_url/api/v1/auth/hooks/before-user-created" "$2" "$cur" > /dev/null; then
      echo "ok    $1"
    else
      echo "FAIL  $1"
      failed=1
    fi
  }
  # The API trusts the e-mail claim of a token (ADR-0017), so every way to an address the provider did not confirm
  # stays shut: confirmation on, both mailboxes confirm a change, and no other sign-in method exists.
  assert "mailer_autoconfirm is false (e-mail confirmation on)" '.mailer_autoconfirm == false'
  assert "mailer_allow_unverified_email_sign_ins is false" '.mailer_allow_unverified_email_sign_ins == false'
  assert "mailer_secure_email_change_enabled is true" '.mailer_secure_email_change_enabled == true'
  assert "external_email_enabled is true" '.external_email_enabled == true'
  assert "external_phone_enabled is false" '.external_phone_enabled == false'
  assert "sms_autoconfirm is false" '.sms_autoconfirm == false'
  assert "external_anonymous_users_enabled is false" '.external_anonymous_users_enabled == false'
  assert "no external provider other than e-mail is enabled" \
    '[to_entries[] | select((.key | test("^external_.*_enabled$")) and .key != "external_email_enabled" and .value == true)] | length == 0'
  assert "saml_enabled is not true" '.saml_enabled != true'
  assert "security_manual_linking_enabled is false" '.security_manual_linking_enabled == false'
  assert "security_update_password_require_reauthentication is true" '.security_update_password_require_reauthentication == true'
  assert "password_min_length is 12" '.password_min_length == 12'
  assert "mfa_totp_enroll_enabled is true" '.mfa_totp_enroll_enabled == true'
  assert "mailer_otp_length is 6" '.mailer_otp_length == 6'
  assert "site_url is $web_url" '.site_url == $web'
  assert "smtp_host is smtp.resend.com" '.smtp_host == "smtp.resend.com"'
  if [ "$with_hook" = true ]; then
    assert "before-user-created hook enabled" '.hook_before_user_created_enabled == true'
    assert "hook URI is $api_url/api/v1/auth/hooks/before-user-created" '.hook_before_user_created_uri == $hook'
  else
    echo "skip  hook assertions (--without-hook)"
  fi
  return "$failed"
}

do_restore() {
  [ -f "$restore_file" ] || die "backup file not found: $restore_file" 2
  jq -e 'type == "object" and has("site_url")' "$restore_file" > /dev/null || die "$restore_file is not a saved auth config" 2
  # Only the keys this script manages. The GET answers secrets hashed (a 64-hex digest, not the value), so a saved secret
  # is never sent back: the SMTP password is left as it is (or switched off with the rest of SMTP, see below), and a hook
  # secret goes back only when the backup holds a real one (v1,whsec_...). When custom SMTP was off, everything about it
  # is sent back as null, which switches custom SMTP off.
  # The API refuses the SMTP keys and rate_limit_email_sent together with other settings in one call when SMTP is
  # off, so they go in a second PATCH. The API also refuses mail templates and subjects unless custom SMTP is part of the
  # same request, so with SMTP off in the backup they are not sent back: the built-in mailer does not use them.
  managed_keys | jq -R . | jq -s . > "$work/managed.json"
  jq -c --slurpfile m "$work/managed.json" '
    def smtp_key: test("^smtp_(host|port|user|pass|admin_email|sender_name)$|^rate_limit_email_sent$");
    . as $b
    | with_entries(select(.key as $k | $m[0] | index($k)))
    | del(.smtp_pass)
    | with_entries(select((.key | test("secrets$")) and ((.value | type) != "string" or (.value | test("^v1,whsec_") | not)) | not))
    | { main: with_entries(select(.key | smtp_key | not)
                             | select(($b.smtp_host != null) or (.key | test("^mailer_(templates|subjects)_") | not))),
        smtp: (with_entries(select(.key | smtp_key))
               | if $b.smtp_host == null
                 then del(.rate_limit_email_sent) | . + {smtp_pass: null}
                 else . end) }
  ' "$restore_file" > "$work/restore-parts.json"
  jq -c .main "$work/restore-parts.json" > "$work/body.json"
  jq -c .smtp "$work/restore-parts.json" > "$work/body-smtp.json"
  local part status applied=""
  for part in body body-smtp; do
    status="$(http_patch "$work/$part.json")" || die "the Management API could not be reached${applied:+; already restored: $applied}"
    if [ "$status" != "200" ]; then
      die "restore PATCH answered $status: $(jq -r '.message // empty' "$work/patch-response.json" 2>/dev/null)${applied:+; already restored: $applied}"
    fi
    applied="${applied:+$applied, }$(jq -r 'keys | join(", ")' "$work/$part.json")"
  done
  echo "restored $(($(jq 'length' "$work/body.json") + $(jq 'length' "$work/body-smtp.json"))) managed keys from $restore_file"
  if jq -e '.smtp_host != null' "$restore_file" > /dev/null; then
    echo "the SMTP password was left as it is: the backup holds only its digest (rerun without --restore to set it)"
  fi
}

do_apply() {
  local cur="$work/current.json"
  fetch_current "$cur"
  build_body
  if [ "$dry_run" = true ]; then
    echo "dry run for project $ref ($web_url, hook $([ "$with_hook" = true ] && echo on || echo untouched)); nothing is written. Changes:"
    show_diff "$cur" "$work/body.json"
    return 0
  fi

  # The backup must not end up in a repository: it holds the provider settings, possibly secrets.
  mkdir -p "$backup_dir"
  local real_backup real_root real_parent
  real_backup="$(cd "$backup_dir" && pwd -P)"
  real_root="$(cd "$root" && pwd -P)"
  real_parent="$(dirname "$real_root")"
  case "$real_backup/" in
    "$real_root"/*) die "the backup directory lies inside the repository ($real_root)" 3 ;;
  esac
  if [ -d "$real_parent/.git" ] || [ -d "$real_parent/.planning" ]; then
    case "$real_backup/" in
      "$real_parent"/*) die "the backup directory lies inside the private repository ($real_parent)" 3 ;;
    esac
  fi
  local backup
  backup="$real_backup/auth-config-$ref-$(date -u +%Y%m%dT%H%M%SZ).json"
  cp "$cur" "$backup"
  chmod 600 "$backup"
  echo "saved the current config to $backup"

  local status
  status="$(http_patch "$work/body.json")" || die "the Management API could not be reached"
  if [ "$status" != "200" ]; then
    die "PATCH answered $status: $(jq -r '.message // empty' "$work/patch-response.json" 2>/dev/null) (undo with --restore $backup)"
  fi
  echo "applied $(jq 'length' "$work/body.json") keys to project $ref; undo with: --restore $backup"
}

case "$mode" in
  check) do_check ;;
  restore) do_restore ;;
  apply) do_apply ;;
esac
