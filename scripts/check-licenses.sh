#!/usr/bin/env bash
# Fails when any NuGet or npm dependency has a licence outside deploy/licenses/allowed.json.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

NUGET_LICENSE_VERSION="4.0.21"
ALLOWED="deploy/licenses/allowed.json"

if [ ! -x .tools/nuget-license ]; then
  dotnet tool install nuget-license --tool-path .tools --version "$NUGET_LICENSE_VERSION"
fi

echo "== NuGet licences =="
.tools/nuget-license -i genesis.slnx -t -a "$ALLOWED" -err

LIST=$(node -e "console.log(JSON.parse(require('fs').readFileSync('$ALLOWED','utf8')).join(';'))")

echo "== npm licences (production) =="
npx --prefix web license-checker-rseidelsohn --start web --production --excludePackages "genesis-web@0.0.0" --onlyAllow "$LIST" --summary

echo "== npm licences (all, including dev) =="
npx --prefix web license-checker-rseidelsohn --start web --excludePackages "genesis-web@0.0.0" --onlyAllow "$LIST" --summary
