#!/usr/bin/env bash
# Regenerates the OpenAPI contract and the TypeScript client, then fails when the committed files differ.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

dotnet build src/Genesis.Api -c Release -nologo
npm --prefix web run gen:api

if ! git diff --exit-code -- contracts web/src/lib/api; then
  echo "contract out of sync: commit the regenerated files" >&2
  exit 1
fi
