#!/usr/bin/env bash
# Fails when a change modifies, renames or deletes a file under src/Genesis.Migrator/Migrations relative to the
# base ref (default origin/main): published migrations are append-only, new files are fine.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

base="${1:-origin/main}"
path="src/Genesis.Migrator/Migrations"

changed="$(git diff --name-status --no-renames "${base}...HEAD" -- "$path" | grep -v '^A' || true)"
if [ -n "$changed" ]; then
  printf '%s\n' "$changed" >&2
  echo "published migrations must not be modified or deleted: add a new migration instead" >&2
  exit 1
fi
