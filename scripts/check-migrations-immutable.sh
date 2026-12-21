#!/usr/bin/env bash
# Fails when a change modifies, renames or deletes a file under src/Genesis.Migrator/Migrations relative to the
# base ref (default origin/main): published migrations are append-only. New files are fine, except inside the SQL
# directory of an already-published migration (Migrations/Sql/<Name>/), which would silently extend that migration
# on fresh databases while existing ones never run the new file.
# One exception: the closed-list registry MigrationSqlFiles.cs may be modified when the change only adds lines
# (git diff --numstat shows 0 deleted lines), because every new migration registers its SQL list there.
# Exit codes: 0 clean, 1 violation, 2 the base ref cannot be resolved (fails closed: nothing was checked).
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

merge_base="$(git merge-base "${base}" HEAD)"
# No pipe and no `|| true` here: a failing git diff stops the script under set -e instead of passing silently.
diff_out="$(git diff --name-status --no-renames "${merge_base}" HEAD -- "$path")"

violations=""
while IFS=$'\t' read -r status file; do
  [ -n "${status:-}" ] || continue
  if [ "$status" = "M" ] && [ "$file" = "$registry" ]; then
    read -r added deleted _ <<< "$(git diff --numstat "${merge_base}" HEAD -- "$registry")"
    if [ "${deleted:-x}" = "0" ]; then
      echo "registry grew by ${added} lines (append-only)" >&2
    else
      violations+="M"$'\t'"${file} (the migration registry is append-only: ${deleted} lines deleted or changed)"$'\n'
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
