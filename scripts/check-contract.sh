#!/usr/bin/env bash
# Regenerates the OpenAPI contract and the TypeScript client, then fails when the committed files differ.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

dotnet build src/Genesis.Api -c Release -nologo
npm --prefix web run gen:api

# git status also lists new untracked files, which git diff would not report.
if [ -n "$(git status --porcelain -- contracts web/src/lib/api)" ]; then
  git status --short -- contracts web/src/lib/api >&2
  git diff -- contracts web/src/lib/api >&2
  echo "contract out of sync: commit the regenerated files" >&2
  exit 1
fi
