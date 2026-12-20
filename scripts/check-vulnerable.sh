#!/usr/bin/env bash
# Fails on any High or Critical vulnerability in NuGet (direct and transitive) or npm dependencies.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

echo "== NuGet vulnerabilities =="
REPORT=$(dotnet list genesis.slnx package --vulnerable --include-transitive --format json)

FOUND=$(printf '%s' "$REPORT" | node -e "
const r = JSON.parse(require('fs').readFileSync(0, 'utf8'));
const bad = [];
const walk = (pkgs, project) => {
  for (const p of pkgs ?? []) {
    for (const v of p.vulnerabilities ?? []) {
      if (['high', 'critical'].includes(String(v.severity).toLowerCase())) {
        bad.push(project + ': ' + p.id + ' ' + (p.resolvedVersion ?? '') + ' ' + v.severity + ' ' + v.advisoryurl);
      }
    }
  }
};
for (const proj of r.projects ?? []) {
  for (const fw of proj.frameworks ?? []) {
    walk(fw.topLevelPackages, proj.path);
    walk(fw.transitivePackages, proj.path);
  }
}
console.log(bad.join('\n'));
")

if [ -n "$FOUND" ]; then
  echo "$FOUND" >&2
  echo "High or critical NuGet vulnerabilities found" >&2
  exit 1
fi
echo "none"

echo "== npm audit =="
npm --prefix web audit --audit-level=high
