#!/usr/bin/env bash
# Fails when a change modifies, renames or deletes a file under src/Genesis.Migrator/Migrations relative to the
# base ref (default origin/main): published migrations are append-only. New files are fine, except inside the SQL
# directory of an already-published migration (Migrations/Sql/<Name>/), which would silently extend that migration
# on fresh databases while existing ones never run the new file.
# One exception: the closed-list registry MigrationSqlFiles.cs may be modified, because every new migration registers
# its SQL list there, but only by appending. The file is read in three parts, split at the summary line of ByPrefix
# ("The closed list for each resource prefix") and at the "};" closing the ByPrefix initializer:
#   1. the published lists (everything before ByPrefix): the base text must be a prefix of the new text, so new
#      lists may follow the last published one, but no published list or constant may change, even by an insertion;
#   2. the ByPrefix initializer: the base entries must be a prefix of the new ones (new entries go at its end);
#   3. the rest of the file must be unchanged.
# The check compares file contents, so it does not depend on how git aligns the diff.
# Exit codes: 0 clean, 1 violation, 2 the base ref cannot be resolved, 3 the base ref and HEAD share no history
# (unrelated histories or a too shallow clone). 2 and 3 fail closed: nothing was checked.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

base="${1:-origin/main}"
path="src/Genesis.Migrator/Migrations"
registry="${path}/MigrationSqlFiles.cs"
sql_root="${path}/Sql"

if ! git rev-parse --verify --quiet "${base}^{commit}" >/dev/null; then
  echo "base ref ${base} cannot be resolved (missing ref or shallow clone): migrations were not checked" >&2
  exit 2
fi

if ! merge_base="$(git merge-base "${base}" HEAD)"; then
  echo "no merge base between ${base} and HEAD (unrelated histories or a too shallow clone): migrations were not checked" >&2
  exit 3
fi
# No pipe and no `|| true` here: a failing git diff stops the script under set -e instead of passing silently.
diff_out="$(git diff --name-status --no-renames "${merge_base}" HEAD -- "$path")"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# Prints part 1, 2 or 3 of a registry text read from stdin (see the header); part 1 without its trailing blank lines.
registry_part() {
  awk -v want="$1" '
    BEGIN { part = 1; blanks = "" }
    part == 1 && /The closed list for each resource prefix/ { part = 2 }
    part == 2 && /^[[:space:]]*};[[:space:]]*$/ { part = 3 }
    part != want { next }
    part == 1 && /^[[:space:]]*$/ { blanks = blanks $0 "\n"; next }
    { printf "%s", blanks; blanks = ""; print }
  '
}

# True (0) when file $1 is a line-wise prefix of file $2.
is_prefix() {
  local lines
  lines="$(wc -l < "$1" | tr -d ' ')"
  head -n "$lines" "$2" | cmp -s - "$1"
}

# Exits 1 and prints the reason when the registry change is not append-only; exits 0 otherwise.
registry_violation() {
  git show "${merge_base}:${registry}" > "$work/old"
  git show "HEAD:${registry}" > "$work/new"
  local f
  for f in old new; do
    if ! grep -q "The closed list for each resource prefix" "$work/$f"; then
      echo "the ByPrefix summary line is missing in the ${f} registry"
      return 1
    fi
    for part in 1 2 3; do registry_part "$part" < "$work/$f" > "$work/$f.$part"; done
    if [ ! -s "$work/$f.3" ]; then
      echo "the closing }; of ByPrefix is missing in the ${f} registry"
      return 1
    fi
  done
  if ! is_prefix "$work/old.1" "$work/new.1"; then
    echo "a published list or constant changed, or a line was inserted inside it"
    return 1
  fi
  if ! is_prefix "$work/old.2" "$work/new.2"; then
    echo "a ByPrefix entry changed, or a new entry was not added at the end"
    return 1
  fi
  if ! cmp -s "$work/old.3" "$work/new.3"; then
    echo "the text after ByPrefix changed"
    return 1
  fi
  return 0
}

violations=""
while IFS=$'\t' read -r status file; do
  [ -n "${status:-}" ] || continue
  if [ "$status" = "M" ] && [ "$file" = "$registry" ]; then
    if reason="$(registry_violation)"; then
      echo "the migration registry only gained new lists or ByPrefix entries (append-only)" >&2
    else
      violations+="M"$'\t'"${file} (the migration registry is append-only: ${reason})"$'\n'
    fi
    continue
  fi
  if [ "$status" != "A" ]; then
    violations+="${status}"$'\t'"${file}"$'\n'
    continue
  fi
  case "$file" in
    "${sql_root}"/*/*)
      dir="$(dirname "$file")"
      if [ -n "$(git ls-tree -d "${merge_base}" -- "$dir")" ]; then
        violations+="A"$'\t'"${file} (added to the published migration directory ${dir})"$'\n'
      fi
      ;;
  esac
done <<< "$diff_out"

if [ -n "$violations" ]; then
  printf '%s' "$violations" >&2
  echo "published migrations must not be modified, deleted or extended: add a new migration instead" >&2
  exit 1
fi
